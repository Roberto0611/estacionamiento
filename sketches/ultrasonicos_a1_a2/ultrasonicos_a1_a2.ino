#include <ESP8266WiFi.h>
#include <ESP8266HTTPClient.h>
#include <WiFiClient.h>
#include <Servo.h>
extern "C" {
  #include "user_interface.h"
}

// 1. Red del Tec (la misma de los demás NodeMCU)
const char* ssid = "Tec-IoT";
const char* password = "spotless.magnetic.bridge";

// 2. IP de la PC donde corre la API: revísala con ipconfig (IPv4), la red del Tec la puede cambiar
const String serverUrl = "http://10.22.191.37:5195";

// 3. Definición de Pines del Hardware
// Ultrasónico 1 (deviceId = 1)
const int TRIG_PIN_1 = D1; // GPIO 5
const int ECHO_PIN_1 = D2; // GPIO 4

// Ultrasónico 2 (deviceId = 2)
const int TRIG_PIN_2 = D6; // GPIO 12
const int ECHO_PIN_2 = D7; // GPIO 13

// Servomotor
const int SERVO_PIN = D5;  // GPIO 14

// LEDs indicadores (solo hardware local, no se envían a la API)
const int LED_PIN_1 = D0;  // GPIO 16 (LED del Sensor 1)
const int LED_PIN_2 = D8;  // GPIO 15 (LED del Sensor 2)

// Variables Globales
Servo miServo;
int posActual = 0;
String estadoServo = "Deshabilitado";

void setup() {
  Serial.begin(115200);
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
  miServo.write(0);
  delay(1000);

  // Limpia credenciales previas y fuerza modo estación sin ahorro de energía
  WiFi.persistent(false);
  WiFi.disconnect(true);
  delay(200);
  WiFi.mode(WIFI_STA);
  WiFi.setSleepMode(WIFI_NONE_SLEEP);

  WiFi.begin(ssid, password);
  Serial.print("\nConectando al Mobile hotspot");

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
    Serial.print("\nNo conectó. Código de estado WiFi: ");
    Serial.println(WiFi.status());
  }
}

void loop() {
  if (WiFi.status() == WL_CONNECTED) {
    // --- LECTURA SENSOR 1 ---
    float distancia1 = medirDistancia(TRIG_PIN_1, ECHO_PIN_1);
    delay(60); // Pausa corta para evitar interferencia acústica entre sensores

    // --- LECTURA SENSOR 2 ---
    float distancia2 = medirDistancia(TRIG_PIN_2, ECHO_PIN_2);

    // 1. Procesar Ultrasónico 1 (controla el servo y el LED 1)
    if (distancia1 > 0 && distancia1 <= 400.0) {
      Serial.print("Sensor 1 (ID 1): ");
      Serial.print(distancia1);
      Serial.println(" cm");

      if (distancia1 <= 15.0) {
        digitalWrite(LED_PIN_1, HIGH); // Enciende LED 1 (ocupado / detectado)
        if (posActual != 90) {
          miServo.write(90);
          posActual = 90;
          estadoServo = "Habilitado";
          delay(1000);
        }
      } else {
        digitalWrite(LED_PIN_1, LOW);  // Apaga LED 1 (libre)
        if (posActual != 0) {
          miServo.write(0);
          posActual = 0;
          estadoServo = "Deshabilitado";
          delay(1000);
        }
      }

      enviarUltrasonic(7, distancia1);
      enviarServo(estadoServo);
    } else {
      Serial.println("Advertencia: Sensor 1 fuera de rango.");
    }

    // 2. Procesar Ultrasónico 2 (controla el LED 2, independiente del servo)
    if (distancia2 > 0 && distancia2 <= 400.0) {
      Serial.print("Sensor 2 (ID 2): ");
      Serial.print(distancia2);
      Serial.println(" cm");

      if (distancia2 <= 15.0) {
        digitalWrite(LED_PIN_2, HIGH); // Enciende LED 2 (ocupado)
      } else {
        digitalWrite(LED_PIN_2, LOW);  // Apaga LED 2 (libre)
      }

      enviarUltrasonic(6, distancia2);
    } else {
      Serial.println("Advertencia: Sensor 2 fuera de rango.");
    }

  } else {
    Serial.println("Error: Conexión Wi-Fi perdida. Reintentando...");
    WiFi.reconnect();
  }

  delay(3000);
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

// Envío mapeado a UltrasonicDto (DeviceId, Distance)
void enviarUltrasonic(int deviceId, float distancia) {
  WiFiClient client;
  HTTPClient http;

  String endpoint = serverUrl + "/Ultrasonic";
  http.begin(client, endpoint);
  http.addHeader("Content-Type", "application/json");

  String jsonBody = "{\"deviceId\": " + String(deviceId) + ", \"distance\": " + String(distancia, 2) + "}";

  int httpCode = http.POST(jsonBody);
  if (httpCode > 0) {
    Serial.printf("[HTTP POST Ultrasonic ID %d] Código respuesta: %d\n", deviceId, httpCode);
  } else {
    Serial.printf("[HTTP POST Ultrasonic ID %d] Error enviando: %s\n", deviceId, http.errorToString(httpCode).c_str());
  }
  http.end();
}

// Envío mapeado a ServoDto (IdActuador, IdReservacion, Estado)
void enviarServo(String estado) {
  WiFiClient client;
  HTTPClient http;

  String endpoint = serverUrl + "/Servo";
  http.begin(client, endpoint);
  http.addHeader("Content-Type", "application/json");

  String jsonBody = "{\"idActuador\": 8, \"idReservacion\": 0, \"estado\": \"" + estado + "\"}";

  int httpCode = http.POST(jsonBody);
  if (httpCode > 0) {
    Serial.printf("[HTTP POST Servo] Código respuesta: %d\n", httpCode);
  } else {
    Serial.printf("[HTTP POST Servo] Error enviando: %s\n", http.errorToString(httpCode).c_str());
  }
  http.end();
}