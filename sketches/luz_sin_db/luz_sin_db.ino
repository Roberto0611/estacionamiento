// Versión SIN guardado en la base de datos: solo fotorresistencia + LED RGB.
// La versión que guarda en la db está en ../sketch_nov10a

const int PIN_LDR = A0;
const int PIN_R = D5;
const int PIN_G = D6;
const int PIN_B = D7;

// Si tu LED es de ánodo común (pata larga al riel +), cambia a true
const bool ANODO_COMUN = true;

// Valor ALTO = luz, valor BAJO = oscuro
// Se prende cuando el valor baja de UMBRAL_ENCENDER
// Se apaga cuando sube de UMBRAL_APAGAR
const int UMBRAL_ENCENDER = 1010;
const int UMBRAL_APAGAR = 990;

// Color cuando está oscuro (true = encendido). Los tres = blanco
const bool COLOR_R = true;
const bool COLOR_G = true;
const bool COLOR_B = true;

bool ledEncendido = false;

void escribir(int pin, bool encendido) {
  if (ANODO_COMUN) encendido = !encendido;
  digitalWrite(pin, encendido ? HIGH : LOW);
}

void ponerColor(bool r, bool g, bool b) {
  escribir(PIN_R, r);
  escribir(PIN_G, g);
  escribir(PIN_B, b);
}

void setup() {
  Serial.begin(115200);
  Serial.println();
  Serial.println("Fotorresistencia + LED RGB");

  pinMode(PIN_R, OUTPUT);
  pinMode(PIN_G, OUTPUT);
  pinMode(PIN_B, OUTPUT);
  ponerColor(false, false, false);
}

void loop() {
  int valor = analogRead(PIN_LDR);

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

  delay(200);
}
