#include <Wire.h>
#include <LiquidCrystal_I2C.h>
#include <ESP8266WiFi.h>
#include <WiFiClient.h>
#include <WiFiClientSecure.h>
#include <ESP8266HTTPClient.h>
#include <ArduinoJson.h>
#include "secretos.h"

// ---------- Wi-Fi y Gemini ----------
// Reemplaza estos valores por los tuyos.
// La red debe ser compatible con Wi-Fi de 2.4 GHz.
const char* ssid = "Tec-IoT";
const char* password = "spotless.magnetic.bridge";
const char* apiKey = GEMINI_API_KEY;   // está en secretos.h (no se sube al repo)
const char* modelo = "gemini-3.8-flash";

// ---------- API del estacionamiento (dashboard) ----------
// IP de la PC donde corre la API (ipconfig). La red del Tec la puede cambiar al reconectarse.
const char* URL_PLUMA = "http://10.22.191.37:5195/Pluma";

// ---------- Pantalla LCD ----------
LiquidCrystal_I2C pantalla(0x27, 16, 2);

// ---------- Motor 1 y botón 1 (pluma de entrada) ----------
const int AIN1 = D1;
const int AIN2 = D2;
const int BOTON_1 = D6;

// ---------- Motor 2 y botón 2 (pluma de salida) ----------
const int BIN1 = D3;
const int BIN2 = D4;
const int BOTON_2 = D8;

// ---------- TB6612FNG ----------
const int STBY = D0;

// Muestra el mensaje normal de la pantalla
void mostrarEstacionamiento() {
  pantalla.clear();
  pantalla.setCursor(0, 0);
  pantalla.print("Estacionamiento");
}

// Detiene el motor 1
void detenerMotor1() {
  digitalWrite(AIN1, LOW);
  digitalWrite(AIN2, LOW);
}

// Detiene el motor 2
void detenerMotor2() {
  digitalWrite(BIN1, LOW);
  digitalWrite(BIN2, LOW);
}

// Conecta o reconecta el NodeMCU al Wi-Fi
bool conectarWiFi(unsigned long tiempoMaximo = 15000) {
  if (WiFi.status() == WL_CONNECTED) {
    return true;
  }

  Serial.println("Conectando a Wi-Fi...");
  WiFi.mode(WIFI_STA);
  WiFi.begin(ssid, password);

  unsigned long inicio = millis();

  while (WiFi.status() != WL_CONNECTED &&
         millis() - inicio < tiempoMaximo) {
    delay(500);
    Serial.print(".");
  }

  if (WiFi.status() == WL_CONNECTED) {
    Serial.println("\nWi-Fi conectado");
    Serial.print("IP del NodeMCU: ");
    Serial.println(WiFi.localIP());
    return true;
  }

  Serial.println("\nNo se pudo conectar al Wi-Fi");
  return false;
}

// Avisa a la API que la pluma se movió, para que el dashboard la muestre al momento.
// pluma: 1 o 2 · estado: "ARRIBA" o "ABAJO" · boton: 1 o 2 si lo pidió un botón, 0 si no.
// La API responde en milisegundos; si no contesta en 1.5 s, se sigue adelante sin frenar la pluma.
void avisarPluma(int pluma, const char* estado, int boton) {
  if (WiFi.status() != WL_CONNECTED) {
    Serial.println("Sin Wi-Fi: no se guardó el evento de la pluma");
    return;
  }

  WiFiClient cliente;     // conexión nueva en cada aviso (reusarla falla en el ESP8266)
  HTTPClient http;
  http.setReuse(false);
  http.setTimeout(1500);
  if (!http.begin(cliente, URL_PLUMA)) {
    Serial.println("No se pudo preparar la conexión a la API");
    return;
  }
  http.addHeader("Content-Type", "application/json");

  String cuerpo = String("{\"pluma\":") + pluma + ",\"estado\":\"" + estado + "\",\"boton\":" +
                  (boton > 0 ? String(boton) : String("null")) + "}";
  int codigo = http.POST(cuerpo);
  Serial.print("API pluma ");
  Serial.print(cuerpo);
  Serial.print(" -> ");
  Serial.print(codigo);
  if (codigo < 0) {
    Serial.print(" (");
    Serial.print(http.errorToString(codigo));
    Serial.print(")");
  }
  Serial.println();
  http.end();
}

// Mueve el motor 1 y actualiza la pantalla
void activarMotor1() {
  Serial.println("Boton 1: activando motor 1");

  digitalWrite(AIN1, HIGH);
  digitalWrite(AIN2, LOW);
  delay(100);
  detenerMotor1();
  avisarPluma(1, "ARRIBA", 1);    // la pluma de entrada ya subió

  pantalla.clear();
  pantalla.setCursor(0, 0);
  pantalla.print("Bienvenido");
  delay(5000);

  mostrarEstacionamiento();

  digitalWrite(AIN1, LOW);
  digitalWrite(AIN2, HIGH);
  delay(100);
  detenerMotor1();
  avisarPluma(1, "ABAJO", 0);     // y ya bajó
}

// Mueve el motor 2
void activarMotor2() {
  Serial.println("Boton 2: activando motor 2");

  digitalWrite(BIN1, HIGH);
  digitalWrite(BIN2, LOW);
  delay(100);
  detenerMotor2();
  avisarPluma(2, "ARRIBA", 2);    // la pluma de salida ya subió

  delay(5000);

  digitalWrite(BIN1, LOW);
  digitalWrite(BIN2, HIGH);
  delay(100);
  detenerMotor2();
  avisarPluma(2, "ABAJO", 0);     // y ya bajó
}

// Muestra hasta 32 caracteres de la respuesta de Gemini en el LCD
void mostrarRespuestaLCD(const String& texto) {
  pantalla.clear();

  pantalla.setCursor(0, 0);
  pantalla.print(texto.substring(0, 16));

  if (texto.length() > 16) {
    pantalla.setCursor(0, 1);
    pantalla.print(texto.substring(16, 32));
  }

  delay(5000);
  mostrarEstacionamiento();
}

// Consulta Gemini con el evento del botón
String consultarGemini(const String& evento) {
  if (!conectarWiFi()) {
    Serial.println("No se consulto Gemini: no hay Wi-Fi.");
    return "";
  }

  WiFiClientSecure cliente;
  cliente.setInsecure();  // Para pruebas; no verifica el certificado HTTPS

  HTTPClient https;
  https.setTimeout(20000);

  String url = "https://generativelanguage.googleapis.com/v1beta/models/";
  url += modelo;
  url += ":generateContent";

  if (!https.begin(cliente, url)) {
    Serial.println("Error al iniciar la conexion HTTPS");
    return "";
  }

  https.addHeader("Content-Type", "application/json");
  https.addHeader("x-goog-api-key", apiKey);

  String pregunta =
    "Sistema de estacionamiento inteligente. ";
  pregunta += evento;
  pregunta +=
    " Explica brevemente que indica esta accion. "
    "Aclara que, sin sensores de ocupacion, no se puede confirmar "
    "si un cajon esta ocupado.";

  JsonDocument solicitud;
  solicitud["contents"][0]["parts"][0]["text"] = pregunta;
  solicitud["generationConfig"]["maxOutputTokens"] = 100;

  String cuerpo;
  serializeJson(solicitud, cuerpo);

  Serial.println("\nConsultando Gemini...");
  int codigoHTTP = https.POST(cuerpo);

  Serial.print("Codigo HTTP: ");
  Serial.println(codigoHTTP);

  String textoRespuesta = "";

  if (codigoHTTP == 200) {
    String respuesta = https.getString();
    JsonDocument resultado;

    DeserializationError error = deserializeJson(resultado, respuesta);

    if (!error &&
        resultado["candidates"][0]["content"]["parts"][0]["text"]
          .is<const char*>()) {
      textoRespuesta =
        resultado["candidates"][0]["content"]["parts"][0]["text"]
          .as<String>();

      Serial.println("\n=== RESPUESTA DE GEMINI ===");
      Serial.println(textoRespuesta);
    } else {
      Serial.println("No se pudo leer la respuesta JSON de Gemini");
      Serial.println(respuesta);
    }
  } else {
    Serial.println("Error en la solicitud a Gemini:");
    Serial.println(https.getString());
  }

  https.end();
  return textoRespuesta;
}

void setup() {
  Serial.begin(115200);

  pinMode(STBY, OUTPUT);
  digitalWrite(STBY, LOW);

  pinMode(AIN1, OUTPUT);
  pinMode(AIN2, OUTPUT);
  pinMode(BIN1, OUTPUT);
  pinMode(BIN2, OUTPUT);

  // Boton 1: conectado entre D6 y GND
  pinMode(BOTON_1, INPUT_PULLUP);

  // Boton 2: conectado entre D8 y 3V3, como en tu codigo
  pinMode(BOTON_2, INPUT);

  detenerMotor1();
  detenerMotor2();

  // SDA = D5 y SCL = D7
  Wire.begin(D5, D7);
  pantalla.init();
  pantalla.backlight();
  mostrarEstacionamiento();

  digitalWrite(STBY, HIGH);

  conectarWiFi();
}

void loop() {
  // Boton 1: se activa cuando lee LOW
  if (digitalRead(BOTON_1) == LOW) {
    delay(40);

    if (digitalRead(BOTON_1) == LOW) {
      activarMotor1();

      String respuesta = consultarGemini(
        "Se presiono el boton 1 y se activo el motor 1. "
        "La pantalla mostro Bienvenido."
      );

      if (respuesta.length() > 0) {
        mostrarRespuestaLCD(respuesta);
      }

      // Espera a que suelten el boton
      while (digitalRead(BOTON_1) == LOW) {
        delay(10);
      }
    }
  }

  // Boton 2: se activa cuando lee HIGH
  if (digitalRead(BOTON_2) == HIGH) {
    delay(40);

    if (digitalRead(BOTON_2) == HIGH) {
      activarMotor2();

      String respuesta = consultarGemini(
        "Se presiono el boton 2 y se activo el motor 2."
      );

      if (respuesta.length() > 0) {
        mostrarRespuestaLCD(respuesta);
      }

      // Espera a que suelten el boton
      while (digitalRead(BOTON_2) == HIGH) {
        delay(10);
      }
    }
  }
}
