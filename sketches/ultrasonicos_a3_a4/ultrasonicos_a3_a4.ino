#include <ESP8266WiFi.h>
#include <ESP8266HTTPClient.h>
#include <WiFiClient.h>
extern "C" {
  #include "user_interface.h"
}

// 1. Red del Tec (la misma de los demás NodeMCU)
const char* ssid = "Tec-IoT";
const char* password = "spotless.magnetic.bridge";

// 2. IP de la PC donde corre la API: revísala con ipconfig (IPv4), la red del Tec la puede cambiar
const String serverUrl = "http://10.22.191.37:5195";

// 3. Definición de Pines del Hardware
// Ultrasónico 3 (deviceId = 7)
const int TRIG_PIN_1 = D1; // GPIO 5
const int ECHO_PIN_1 = D2; // GPIO 4

// Ultrasónico 4 (deviceId = 8)
const int TRIG_PIN_2 = D6; // GPIO 12
const int ECHO_PIN_2 = D7; // GPIO 13

// LEDs indicadores (solo hardware local, no se envían a la API)
const int LED_PIN_1 = D0;  // GPIO 16 (LED del Sensor 7)
const int LED_PIN_2 = D8;  // GPIO 15 (LED del Sensor 8)

void setup() {
  Serial.begin(115200);
  delay(1000);

  // Desbloquea canales 1 al 13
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

  // Limpia credenciales previas y fuerza modo estación sin ahorro de energía
  WiFi.persistent(false);
  WiFi.disconnect(true);
  delay(200);
  WiFi.mode(WIFI_STA);
  WiFi.setSleepMode(WIFI_NONE_SLEEP);

  WiFi.begin(ssid, password);
  Serial.print("\n[NodeMCU 2] Conectando al Mobile hotspot");

  int intentos = 0;
  while (WiFi.status() != WL_CONNECTED && intentos < 30) {
    delay(500);
    Serial.print(".");
    intentos++;
  }

  if (WiFi.status() == WL_CONNECTED) {
    Serial.println("\n¡Conexión Wi-Fi Establecida!");
    Serial.print("IP del NodeMCU 2: ");
    Serial.println(WiFi.localIP());
  } else {
    Serial.print("\nNo conectó. Código de estado WiFi: ");
    Serial.println(WiFi.status());
  }
}

void loop() {
  if (WiFi.status() == WL_CONNECTED) {
    // --- LECTURA SENSOR ID 7 ---
    float distancia1 = medirDistancia(TRIG_PIN_1, ECHO_PIN_1);
    delay(60); // Pausa corta para evitar interferencia acústica

    // --- LECTURA SENSOR ID 8 ---
    float distancia2 = medirDistancia(TRIG_PIN_2, ECHO_PIN_2);

    // 1. Procesar Ultrasónico ID 7 y LED 1
    if (distancia1 > 0 && distancia1 <= 400.0) {
      Serial.print("Sensor 3 (ID 7): ");
      Serial.print(distancia1);
      Serial.println(" cm");

      if (distancia1 <= 15.0) {
        digitalWrite(LED_PIN_1, HIGH);
      } else {
        digitalWrite(LED_PIN_1, LOW);
      }

      enviarUltrasonic(5, distancia1);
    } else {
      Serial.println("Advertencia: Sensor ID 7 fuera de rango.");
    }

    // 2. Procesar Ultrasónico ID 8 y LED 2
    if (distancia2 > 0 && distancia2 <= 400.0) {
      Serial.print("Sensor 4 (ID 8): ");
      Serial.print(distancia2);
      Serial.println(" cm");

      if (distancia2 <= 15.0) {
        digitalWrite(LED_PIN_2, HIGH);
      } else {
        digitalWrite(LED_PIN_2, LOW);
      }

      enviarUltrasonic(8, distancia2);
    } else {
      Serial.println("Advertencia: Sensor ID 8 fuera de rango.");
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