// Versión CON guardado en la base de datos (POST a la API /Luz).
// La versión que solo prende el LED está en ../luz_sin_db

#include <ESP8266WiFi.h>
#include <WiFiClient.h>
#include <ESP8266HTTPClient.h>
#include <Ticker.h>   // viene con la placa ESP8266, no hay que instalar nada

const int PIN_LDR = A0;
const int PIN_R = D5;
const int PIN_G = D6;
const int PIN_B = D7;

// Motor de vibración: se activa cada vez que se encienden los faros (por la fotorresistencia o por el dashboard)
const int PIN_VIBRADOR = D8;
const int VIBRAR_MS = 1000;   // cuánto vibra; 0 = vibra todo el tiempo que los faros estén encendidos
Ticker apagarVibrador;

// Si tu LED es de ánodo común (pata larga al riel +), cambia a true
const bool ANODO_COMUN = true;

// Valor ALTO = luz, valor BA JO = oscuro
// Se prende cuando el valor baja de UMBRAL_ENCENDER
// Se apaga cuando sube de UMBRAL_APAGAR
const int UMBRAL_ENCENDER = 1010;
const int UMBRAL_APAGAR = 990;

// Color cuando está oscuro (true = encendido). Los tres = blanco
const bool COLOR_R = true;
const bool COLOR_G = true;
const bool COLOR_B = true;

// --- Conexión a la API ---
const char* ssid = "Tec-IoT";
const char* password = "spotless.magnetic.bridge";
// IP de la PC donde corre la API (ipconfig). La red del Tec la puede cambiar al reconectarse.
#define URL_API "http://10.22.191.37:5195"
const char* URL_LUZ = URL_API "/Luz";
const char* URL_COMANDO = URL_API "/Comando/pendiente?actuadores=9";   // 9 = ID_ACTUADOR
const char* URL_MODO = URL_API "/Comando/modo";
const char* URL_CONFIRMAR = URL_API "/Luminaria";

const int ID_ACTUADOR = 9;                  // Faros en la tabla Actuador (los dos van juntos); con este id recogen sus órdenes
const int ID_SENSOR = 1;                    // El id_sensor que te dio el INSERT en la tabla Sensor
const unsigned long INTERVALO_ENVIO = 2000;  // Cada cuánto se guarda una lectura (ms); además se manda al instante si el LED cambia

// Modo de los faros: 'a' = automático (fotorresistencia), 'e' = encendidos, 'p' = apagados.
// Lo cambia el dashboard; al prender se le pregunta a la API en cuál se había quedado.
char modo = 'a';
bool modoListo = false;         // ya se sabe el modo (por la API o por una orden)
int porConfirmar = 0;           // id de la orden que ya se aplicó y falta avisar, 0 si no hay
bool ledAuto = false;           // lo que diría la fotorresistencia
bool ledEncendido = false;
unsigned long ultimoEnvio = 0;
const unsigned long INTERVALO_COMANDO = 500;   // cada cuánto se pregunta si hay órdenes del dashboard (ms)
unsigned long ultimaPregunta = 0;
unsigned long ultimaConfirmacion = 0;
unsigned long ultimoIntentoModo = 0;

void escribir(int pin, bool encendido) {
  if (ANODO_COMUN) encendido = !encendido;
  digitalWrite(pin, encendido ? HIGH : LOW);
}

void actualizarVibrador(bool encendido) {
  digitalWrite(PIN_VIBRADOR, encendido ? HIGH : LOW);
  apagarVibrador.detach();
  // El temporizador lo apaga a tiempo aunque el NodeMCU esté ocupado con el Wi-Fi
  if (encendido && VIBRAR_MS > 0) apagarVibrador.once_ms(VIBRAR_MS, []() { digitalWrite(PIN_VIBRADOR, LOW); });
}

void ponerColor(bool r, bool g, bool b) {
  escribir(PIN_R, r);
  escribir(PIN_G, g);
  escribir(PIN_B, b);
}

// Cambia el modo según la acción que manda la API; false si no la reconoce
bool aplicarModo(const char* accion) {
  if (strcmp(accion, "automatico") == 0) modo = 'a';
  else if (strcmp(accion, "encender") == 0) modo = 'e';
  else if (strcmp(accion, "apagar") == 0) modo = 'p';
  else return false;
  modoListo = true;
  Serial.print("Modo de los faros: ");
  Serial.println(accion);
  return true;
}

// Al prender: pregunta en qué modo se quedaron los faros. Se reintenta hasta que conteste.
void preguntarModo() {
  if (WiFi.status() != WL_CONNECTED) return;
  WiFiClient wClient;
  HTTPClient httpClient;
  httpClient.setReuse(false);
  httpClient.setTimeout(1500);
  if (!httpClient.begin(wClient, URL_MODO)) return;
  if (httpClient.GET() == 200) aplicarModo(httpClient.getString().c_str());
  httpClient.end();
}

// Pregunta si el dashboard mandó una orden. La API contesta "idComando idActuador accion", o 204 si no hay nada.
void revisarComandos() {
  if (WiFi.status() != WL_CONNECTED) return;
  WiFiClient wClient;
  HTTPClient httpClient;
  httpClient.setReuse(false);
  httpClient.setTimeout(700);
  if (!httpClient.begin(wClient, URL_COMANDO)) return;
  String respuesta = httpClient.GET() == 200 ? httpClient.getString() : String();
  httpClient.end();

  int comando = 0, actuador = 0;
  char accion[21] = "";
  if (sscanf(respuesta.c_str(), "%d %d %20s", &comando, &actuador, accion) == 3 &&
      actuador == ID_ACTUADOR && aplicarModo(accion)) {
    porConfirmar = comando;
    ultimaConfirmacion = millis() - INTERVALO_ENVIO;   // se confirma en esta misma vuelta, en cuanto cambia el LED
  }
}

// Avisa que ya se aplicó la orden del dashboard. Si no llega, se reintenta.
void confirmarOrden() {
  if (WiFi.status() != WL_CONNECTED) return;
  WiFiClient wClient;
  HTTPClient httpClient;
  httpClient.setReuse(false);
  httpClient.setTimeout(1500);
  if (!httpClient.begin(wClient, URL_CONFIRMAR)) return;
  httpClient.addHeader("Content-Type", "application/json");
  String cuerpo = String("{\"encendida\":") + (ledEncendido ? "true" : "false") + ",\"comando\":" + porConfirmar + "}";
  int codigo = httpClient.POST(cuerpo);
  Serial.print("Confirmar ");
  Serial.print(cuerpo);
  Serial.print(" -> ");
  Serial.println(codigo);
  if (codigo > 0) porConfirmar = 0;
  httpClient.end();
}

void enviarLectura(int valor) {
  if (WiFi.status() != WL_CONNECTED) {
    Serial.println("Sin WiFi, no se envió la lectura");
    return;
  }

  String postData = "{\"idSensor\":" + String(ID_SENSOR) +
                    ",\"idEventoLuminaria\":null,\"valor\":" + String(valor) + "}";
  Serial.print("POST ");
  Serial.println(postData);

  // Conexión nueva en cada envío: reusar el mismo cliente entre envíos hace que, después del
  // primero, los siguientes fallen sin avisar en el ESP8266.
  WiFiClient wClient;
  HTTPClient httpClient;
  httpClient.setReuse(false);
  // Si la API no contesta en 1.5 s, se sigue adelante: el LED nunca se queda esperando más que eso
  httpClient.setTimeout(1500);
  if (!httpClient.begin(wClient, URL_LUZ)) {
    Serial.println("No se pudo preparar la conexión a la API");
    return;
  }
  httpClient.addHeader("Content-Type", "application/json");
  int httpCode = httpClient.POST(postData);
  Serial.print("Response Code: ");
  Serial.print(httpCode);
  if (httpCode < 0) {               // negativo = no llegó a la API; dice por qué
    Serial.print(" (");
    Serial.print(httpClient.errorToString(httpCode));
    Serial.print(")");
  }
  Serial.println();
  httpClient.end();
}

void setup() {
  Serial.begin(115200);
  Serial.println();
  Serial.println("Fotorresistencia + LED RGB");

  pinMode(PIN_VIBRADOR, OUTPUT);
  digitalWrite(PIN_VIBRADOR, LOW);
  pinMode(PIN_R, OUTPUT);
  pinMode(PIN_G, OUTPUT);
  pinMode(PIN_B, OUTPUT);
  ponerColor(false, false, false);

  WiFi.mode(WIFI_STA);
  WiFi.setAutoReconnect(true);   // si la red del Tec lo desconecta, vuelve a entrar solo
  WiFi.begin(ssid, password);
  Serial.print("Conectando a \"");
  Serial.print(ssid);
  Serial.print("\"");
  while (WiFi.status() != WL_CONNECTED) {
    delay(500);
    Serial.print(".");
  }
  Serial.print("\nConectado! IP: ");
  Serial.println(WiFi.localIP());
}

void loop() {
  // Primero las órdenes, para que el LED cambie en esta misma vuelta
  if (millis() - ultimaPregunta >= INTERVALO_COMANDO) {
    revisarComandos();
    ultimaPregunta = millis();
  }

  int valor = analogRead(PIN_LDR);

  bool antes = ledEncendido;
  if (!ledAuto && valor > UMBRAL_ENCENDER) {
    ledAuto = true;
  } else if (ledAuto && valor < UMBRAL_APAGAR) {
    ledAuto = false;
  }
  ledEncendido = modo == 'a' ? ledAuto : modo == 'e';
  if (ledEncendido != antes) actualizarVibrador(ledEncendido);

  if (ledEncendido) {
    ponerColor(COLOR_R, COLOR_G, COLOR_B);
  } else {
    ponerColor(false, false, false);
  }

  // Va después de cambiar el LED y antes de enviar la lectura: así solo se confirma lo que ya se aplicó
  if (porConfirmar > 0 && millis() - ultimaConfirmacion >= INTERVALO_ENVIO) {
    ultimaConfirmacion = millis();
    confirmarOrden();
  }

  Serial.print("Luz: ");
  Serial.print(valor);
  Serial.print("   LED: ");
  Serial.println(ledEncendido ? "ENCENDIDO" : "apagado");

  // El LED se revisa cada 200 ms; se guarda una lectura cada INTERVALO_ENVIO o en cuanto el LED cambia,
  // para que el dashboard muestre el cambio del faro sin esperar
  if (ledEncendido != antes || millis() - ultimoEnvio >= INTERVALO_ENVIO) {
    ultimoEnvio = millis();
    enviarLectura(valor);
  }

  if (!modoListo && millis() - ultimoIntentoModo >= 5000) {
    ultimoIntentoModo = millis();
    preguntarModo();
  }

  delay(200);
}
