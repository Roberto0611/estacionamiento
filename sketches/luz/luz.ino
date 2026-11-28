// Versión CON guardado en la base de datos (POST a la API /Luz).
// La versión que solo prende el LED está en ../luz_sin_db

#include <ESP8266WiFi.h>
#include <WiFiClient.h>
#include <ESP8266HTTPClient.h>

const int PIN_LDR = A0;
const int PIN_R = D5;
const int PIN_G = D6;
const int PIN_B = D7;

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
String URL = "http://10.22.191.37:5195/Luz";

const int ID_SENSOR = 1;                    // El id_sensor que te dio el INSERT en la tabla Sensor
const unsigned long INTERVALO_ENVIO = 2000;  // Cada cuánto se guarda una lectura (ms); además se manda al instante si el LED cambia

bool ledEncendido = false;
unsigned long ultimoEnvio = 0;

void escribir(int pin, bool encendido) {
  if (ANODO_COMUN) encendido = !encendido;
  digitalWrite(pin, encendido ? HIGH : LOW);
}

void ponerColor(bool r, bool g, bool b) {
  escribir(PIN_R, r);
  escribir(PIN_G, g);
  escribir(PIN_B, b);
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
  if (!httpClient.begin(wClient, URL)) {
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
  int valor = analogRead(PIN_LDR);

  bool antes = ledEncendido;
  if (!ledEncendido && valor > UMBRAL_ENCENDER) {
    ledEncendido = true;
  } else if (ledEncendido && valor < UMBRAL_APAGAR) {
    ledEncendido = false;
  }

  if (ledEncendido) {
    ponerColor(COLOR_R, COLOR_G, COLOR_B);
  } else {
    ponerColor(false, false, false);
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

  delay(200);
}
