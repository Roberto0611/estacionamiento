#include <DHT.h>
#include <DHT_U.h>
#include <ESP8266WiFi.h>
#include <WiFiClient.h>
#include <ESP8266HTTPClient.h>

#define DHTPIN     D4
#define DHTTYPE    DHT11
#define RELAY_PIN  D1    // Ventilador (relevador)
#define BUZZER_PIN D2    // Buzzer (alarma)

DHT dht(DHTPIN, DHTTYPE);

const float TEMP_UMBRAL = 24.0;
float t = 0;

// Además de mandar cuando cambia la temperatura, manda cada 30 s aunque no cambie:
// así el dashboard sabe que el NodeMCU sigue vivo (si pasan 2 min sin datos, muestra "Sin señal")
const unsigned long INTERVALO_ENVIO = 30000;
unsigned long ultimoEnvio = 0;

const char* ssid = "Tec-IoT";
const char* password = "spotless.magnetic.bridge";

// IP de la PC donde corre la API: revísala con ipconfig (IPv4), la red del Tec la puede cambiar
String URL = "http://10.22.191.37:5195/Temperature";

void setup() {
  Serial.begin(9600);
  dht.begin();
  pinMode(RELAY_PIN, INPUT);      // Ventilador apagado al iniciar
  pinMode(BUZZER_PIN, OUTPUT);
  noTone(BUZZER_PIN);             // Buzzer callado al iniciar

  WiFi.mode(WIFI_STA);
  WiFi.begin(ssid, password);
  Serial.print("Conectando a WiFi");

  // Espera maximo 10 segundos; si no hay WiFi, el circuito sigue funcionando igual
  unsigned long inicio = millis();
  while (WiFi.status() != WL_CONNECTED && millis() - inicio < 10000) {
    delay(500);
    Serial.print(".");
  }

  if (WiFi.status() == WL_CONNECTED) {
    Serial.print("\nConectado! IP: ");
    Serial.println(WiFi.localIP());
  } else {
    Serial.println("\nSin WiFi: el ventilador y la alarma funcionan, pero no se guardan datos");
  }
  Serial.println("=== Sistema de Ventilacion con Alarma ===");
}

void logIntento(float t, bool calor) {
  if (WiFi.status() == WL_CONNECTED) {
    String postData = "{\"logId\":0, \"logDate\":\"2024-03-23\", \"deviceId\":2,\"temp\":" + String(t) +
                      ",\"ventilador\":" + String(calor ? "true" : "false") + "}";
    // Conexión nueva en cada envío: reusar el mismo cliente hace que en el ESP8266 fallen los envíos después del primero
    WiFiClient wClient;
    HTTPClient httpClient;
    httpClient.setReuse(false);
    httpClient.begin(wClient, URL);
    httpClient.setTimeout(2000);  // Si la API esta apagada, no se queda trabado
    httpClient.addHeader("Content-Type", "application/json");
    int httpCode = httpClient.POST(postData);
    Serial.print("Response Code: ");
    Serial.println(httpCode);
    httpClient.end();
  } else {
    Serial.println("Sin WiFi, no se guardo en la base");
  }
}

void loop() {
  float temp = dht.readTemperature();

  if (isnan(temp)) {
    Serial.println("Error: No se detecta el sensor DHT11. Revisa D4.");
    noTone(BUZZER_PIN);
    delay(2000);
    return;
  }

  bool calor = (temp >= TEMP_UMBRAL);

  // VENTILADOR
  if (calor) {
    pinMode(RELAY_PIN, OUTPUT);
    digitalWrite(RELAY_PIN, LOW);    // Enciende
  } else {
    pinMode(RELAY_PIN, INPUT);       // Apaga
  }

  // SENSOR: guarda en la base si la temperatura cambió o si ya pasaron 30 s
  if (temp != t || millis() - ultimoEnvio >= INTERVALO_ENVIO) {
    t = temp;
    ultimoEnvio = millis();
    Serial.print("\nTemperatura: ");
    Serial.print(t);
    Serial.println(calor ? " C  -> VENTILADOR ENCENDIDO + ALARMA" : " C  -> VENTILADOR APAGADO");
    logIntento(t, calor);
  }

  // BUZZER: pitidos de alarma durante 2 segundos si hay calor
  for (int i = 0; i < 5; i++) {
    if (calor) tone(BUZZER_PIN, 2000);   // Suena
    delay(200);
    noTone(BUZZER_PIN);                   // Pausa
    delay(200);
  }
}