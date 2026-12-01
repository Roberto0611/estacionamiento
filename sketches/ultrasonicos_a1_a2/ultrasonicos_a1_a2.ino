// NodeMCU 1: ultrasónicos de A1 y A2, sus LEDs y el cartel "Reservado" de A1.
// También reenvía los sensores de A3 y A4 que llegan por cable desde el NodeMCU 2.

#include <ESP8266WiFi.h>
#include <ESP8266HTTPClient.h>
#include <WiFiClient.h>
#include <Servo.h>
#include <SoftwareSerial.h>
extern "C" {
  #include "user_interface.h"
}

// Comunicación con NodeMCU 2 (RX = D4, TX = no usado)
SoftwareSerial enlaceNode2(D4, -1);

// 1. Hotspot de la PC donde corre la API, en 2.4 GHz (este NodeMCU no entra a Tec-IoT)
const char* ssid = "ROC-LAPTOP 0727";
const char* password = "3K1/180n";

// 2. La PC vista desde su propio hotspot de Windows
const String serverUrl = "http://192.168.137.1:5195";
  
// 3. Definición de Pines del Hardware
// Ultrasónico de A1 (id_sensor = 7)
const int TRIG_PIN_1 = D1; // GPIO 5
const int ECHO_PIN_1 = D2; // GPIO 4

// Ultrasónico de A2 (id_sensor = 6)
const int TRIG_PIN_2 = D6; // GPIO 12
const int ECHO_PIN_2 = D7; // GPIO 13

// Servomotor del cartel
const int SERVO_PIN = D5;  // GPIO 14

// LEDs indicadores locales
const int LED_PIN_1 = D0;  // GPIO 16 (A1)
const int LED_PIN_2 = D8;  // GPIO 15 (A2)

// Menos de 7 cm = hay carro (apaga el LED). La API usa el mismo valor: DashboardController.UMBRAL_CM
const float UMBRAL_CM = 7.0;
// Valor enviado cuando no llega eco o está fuera de alcance
const float DISTANCIA_MAX_CM = 255.0;

// Ángulos del servo (si gira hacia el lado equivocado, solo invierte estos dos valores)
const int ANGULO_NORMAL = 0;      // sin reservación ("Deshabilitado")
const int ANGULO_RESERVADO = 90;  // con reservación ("Habilitado")

// Cada cuánto se hace cada cosa (ms)
const unsigned long CADA_MEDIR = 500;      // medir y actualizar LEDs
const unsigned long CADA_ENVIAR = 3000;    // guardar lecturas (y al instante si cambia libre/ocupado)
const unsigned long CADA_CARTEL = 500;     // preguntar cómo debe estar el cartel
const unsigned long CADA_REINTENTO = 3000; // volver a mandar lo que no llegó

// ---------- Un cajón ----------
struct Cajon {
  int idSensor, trig, echo, led;
  float distancia;
  bool carro;       // ya confirmado con dos lecturas seguidas
  int repetidas;    // lecturas seguidas que dicen lo contrario de "carro"
  unsigned long enviado;
};
Cajon a1 = { 7, TRIG_PIN_1, ECHO_PIN_1, LED_PIN_1, DISTANCIA_MAX_CM, false, 0, 0 };
Cajon a2 = { 6, TRIG_PIN_2, ECHO_PIN_2, LED_PIN_2, DISTANCIA_MAX_CM, false, 0, 0 };

// ---------- Cartel ----------
Servo miServo;
int posActual = ANGULO_NORMAL;
int reserva = 0;             // reservación activa según la API (0 = no hay)
int cumplida = 0;            // reservación que ya se cumplió aquí (llegó el carro)
bool libreDesdeReserva = false;  // se vio A1 libre después de reservar: así, un carro que ya estaba no cuenta como llegada
int porCumplir = 0;          // falta avisarle a la API que se cumplió esta reservación
int reservaCartel = 0;       // reservación por la que se movió el cartel (se guarda con el evento)
bool porAvisarCartel = true; // falta guardar la posición del cartel (al prender se manda una vez)

unsigned long ultimaMedicion = 0, ultimoCartel = 0, ultimoReintento = 0;

// Tipo adelantado: Arduino genera los prototipos antes de conocer la estructura
void medir(struct Cajon &c);

void setup() {
  Serial.begin(115200);
  enlaceNode2.begin(9600);
  enlaceNode2.setTimeout(50);   // si llega una línea cortada, no se queda esperando
  delay(1000);

  // Desbloquea canales 1 al 13 (necesario cuando el Hotspot hereda el canal 13)
  wifi_country_t pais = {
    .cc = "MX",
    .schan = 1,
    .nchan = 13,
    .policy = WIFI_COUNTRY_POLICY_MANUAL
  };
  wifi_set_country(&pais);

  // Configuración de pines de ambos sensores
  pinMode(TRIG_PIN_1, OUTPUT);
  pinMode(ECHO_PIN_1, INPUT);
  pinMode(TRIG_PIN_2, OUTPUT);
  pinMode(ECHO_PIN_2, INPUT);

  // Configuración de pines de los LEDs (inician apagados)
  pinMode(LED_PIN_1, OUTPUT);
  pinMode(LED_PIN_2, OUTPUT);
  digitalWrite(LED_PIN_1, LOW);
  digitalWrite(LED_PIN_2, LOW);

  // Inicialización segura del Servo
  miServo.attach(SERVO_PIN);
  miServo.write(ANGULO_NORMAL);
  delay(1000);

  // Limpia credenciales previas y fuerza modo estación sin ahorro de energía
  WiFi.persistent(false);
  WiFi.disconnect(true);
  delay(200);
  WiFi.mode(WIFI_STA);
  WiFi.setSleepMode(WIFI_NONE_SLEEP);
  WiFi.setAutoReconnect(true);

  WiFi.begin(ssid, password);
  Serial.print("\nConectando a Wi-Fi");

  int intentos = 0;
  while (WiFi.status() != WL_CONNECTED && intentos < 30) {
    delay(500);
    Serial.print(".");
    intentos++;
  }

  if (WiFi.status() == WL_CONNECTED) {
    Serial.println("\n¡Conexión Wi-Fi Establecida!");
    Serial.print("IP del NodeMCU: ");
    Serial.println(WiFi.localIP());
  } else {
    Serial.print("\nNo conectó (se sigue intentando solo). Código de estado WiFi: ");
    Serial.println(WiFi.status());
  }
}

void loop() {
  procesarDatosNode2();

  if (millis() - ultimaMedicion >= CADA_MEDIR) {
    ultimaMedicion = millis();
    medir(a1);
    delay(60); // Pausa corta para evitar interferencia acústica entre sensores
    medir(a2);
    acomodarCartel();   // no depende del Wi-Fi
    enviarSiToca(a1);
    enviarSiToca(a2);
  }

  if (millis() - ultimoCartel >= CADA_CARTEL) {
    preguntarCartel();
    acomodarCartel();
    ultimoCartel = millis();
  }

  if (millis() - ultimoReintento >= CADA_REINTENTO) {
    ultimoReintento = millis();
    if (porCumplir > 0 && avisarCumplida(porCumplir)) porCumplir = 0;
    if (porAvisarCartel && enviarServo()) porAvisarCartel = false;
  }

  delay(10);
}

// ---------- Cajones ----------
// Mide un cajón, prende o apaga su LED y decide si hay carro.
// Hacen falta dos lecturas seguidas para cambiar, porque el sensor a veces brinca.
void medir(struct Cajon &c) {
  float d = medirDistancia(c.trig, c.echo);
  c.distancia = d < 0 ? DISTANCIA_MAX_CM : d;

  if ((c.distancia < UMBRAL_CM) != c.carro) {
    if (++c.repetidas >= 2) {
      c.carro = !c.carro;
      c.repetidas = 0;
      c.enviado = millis() - CADA_ENVIAR;   // se guarda de inmediato
    }
  } else {
    c.repetidas = 0;
  }
  digitalWrite(c.led, c.carro ? LOW : HIGH);
}

void enviarSiToca(struct Cajon &c) {
  if (c.repetidas > 0 || millis() - c.enviado < CADA_ENVIAR) return;   // a medio cambio: se espera a la siguiente lectura
  c.enviado = millis();
  Serial.printf("Sensor ID %d: %.2f cm\n", c.idSensor, c.distancia);
  enviarUltrasonic(c.idSensor, c.distancia);
}

// Función genérica para medir cualquier HC-SR04
float medirDistancia(int trigPin, int echoPin) {
  digitalWrite(trigPin, LOW);
  delayMicroseconds(2);
  digitalWrite(trigPin, HIGH);
  delayMicroseconds(10);
  digitalWrite(trigPin, LOW);

  long duracion = pulseIn(echoPin, HIGH, 30000);
  if (duracion == 0) return -1;

  return (duracion * 0.0343) / 2.0;
}

// Lee las distancias que llegan por cable desde el NodeMCU 2 (formato "ID:distancia")
void procesarDatosNode2() {
  while (enlaceNode2.available()) {
    String linea = enlaceNode2.readStringUntil('\n');
    linea.trim();

    int separador = linea.indexOf(':');
    if (separador > 0) {
      int idRecibido = linea.substring(0, separador).toInt();
      float distRecibida = linea.substring(separador + 1).toFloat();

      if (idRecibido > 0 && distRecibida >= 0) {
        Serial.printf("[Desde Node 2] Sensor ID %d: %.2f cm\n", idRecibido, distRecibida);
        enviarUltrasonic(idRecibido, distRecibida);
      }
    }
  }
}

// ---------- Cartel ----------
// Pone el cartel como debe estar según la reservación y el carro de A1
void acomodarCartel() {
  bool vigente = reserva > 0 && reserva != cumplida;

  if (vigente && !a1.carro && a1.repetidas == 0) libreDesdeReserva = true;
  if (vigente && a1.carro && libreDesdeReserva) {   // llegó el carro: la reservación se cumplió
    Serial.printf("[Cartel] Llegó el carro de la reservación %d\n", reserva);
    cumplida = porCumplir = reserva;
    ultimoReintento = millis() - CADA_REINTENTO;    // se avisa de inmediato
    vigente = false;
  }

  if (vigente && posActual != ANGULO_RESERVADO) {
    // Candado: no se mueve si hay un carro en el cajón
    if (!a1.carro) moverCartel(ANGULO_RESERVADO);
  } else if (!vigente && posActual != ANGULO_NORMAL) {
    moverCartel(ANGULO_NORMAL);
  }
}

void moverCartel(int angulo) {
  miServo.write(angulo);
  posActual = angulo;
  if (angulo == ANGULO_RESERVADO) reservaCartel = reserva;
  porAvisarCartel = true;
  ultimoReintento = millis() - CADA_REINTENTO;
  Serial.println(angulo == ANGULO_RESERVADO ? "[Cartel] Reservado" : "[Cartel] Normal");
}

// Pregunta si hay reservación activa, y de paso dice cómo está el cartel.
// La API contesta el id de la reservación, 0 si no hay, o 204 si todavía no sabe (se deja como está).
void preguntarCartel() {
  if (WiFi.status() != WL_CONNECTED) return;
  WiFiClient client;
  HTTPClient http;
  http.setReuse(false);
  http.setTimeout(700);
  int puesto = posActual == ANGULO_RESERVADO ? reserva : 0;
  if (!http.begin(client, serverUrl + "/Reservacion/cartel?puesto=" + puesto)) return;

  if (http.GET() == 200) {
    String respuesta = http.getString();
    respuesta.trim();
    if (respuesta.length() > 0 && isDigit(respuesta[0])) {
      int nueva = respuesta.toInt();
      if (nueva != reserva) libreDesdeReserva = false;
      reserva = nueva;
    }
  }
  http.end();
}

// ---------- Envíos a la API ----------
// Devuelve true si la API contestó (aunque sea con error): solo se reintenta lo que no llegó o no se pudo guardar
bool publicar(const String& ruta, const String& cuerpo) {
  if (WiFi.status() != WL_CONNECTED) return false;
  WiFiClient client;       // conexión nueva en cada envío (reusarla falla en el ESP8266)
  HTTPClient http;
  http.setReuse(false);
  http.setTimeout(1500);
  if (!http.begin(client, serverUrl + ruta)) return false;
  http.addHeader("Content-Type", "application/json");
  int codigo = http.POST(cuerpo);
  Serial.printf("POST %s %s -> %d", ruta.c_str(), cuerpo.c_str(), codigo);
  if (codigo < 0) Serial.printf(" (%s)", http.errorToString(codigo).c_str());
  Serial.println();
  http.end();
  return codigo > 0 && codigo != 503;
}

void enviarUltrasonic(int deviceId, float distancia) {
  publicar("/Ultrasonic", "{\"deviceId\": " + String(deviceId) + ", \"distance\": " + String(distancia, 2) + "}");
}

// 8 = Indicador_Reserva en la tabla Actuador
bool enviarServo() {
  return publicar("/Servo", "{\"idActuador\": 8, \"idReservacion\": " + String(reservaCartel) + ", \"estado\": \"" +
                  (posActual == ANGULO_RESERVADO ? "Habilitado" : "Deshabilitado") + "\"}");
}

bool avisarCumplida(int id) {
  return publicar("/Reservacion/" + String(id) + "/cumplida", "{}");
}
