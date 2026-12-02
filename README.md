# Estacionamiento IoT

Maqueta de estacionamiento con 4 cajones (A1–A4), dos plumas (entrada y salida), dos faros, caseta y un cartel de "Reservado" en A1.
Los NodeMCU mandan sus lecturas a una API en ASP.NET; la API las guarda en MySQL (Aiven) y sirve el dashboard.

| Carpeta | Qué hay |
|---|---|
| `api/` | API en .NET 9. Recibe los datos de los NodeMCU y sirve el dashboard en `http://localhost:5195` |
| `dashboard/` | Dashboard (`diseno/dashboard-v3.html`), plan del proyecto (`PLAN.md`) y referencias de la maqueta |
| `bd/` | Esquema de la base `estacionamiento` y rutinas. **No vuelvas a correr el esquema: empieza con `DROP DATABASE`** |
| `sketches/` | Código de cada NodeMCU |

## Levantar la API

1. Copia `api/NodeMCUAPI/appsettings.Local.ejemplo.json` como `appsettings.Local.json` y pon la contraseña de la base.
2. En `api/NodeMCUAPI` corre `dotnet run --launch-profile http`.
3. Abre `http://localhost:5195`.

La API escucha en los puertos 5195 y 46555.

## Preguntar (IA local, opcional)

La pestaña "Preguntar" usa un modelo local. El resto del dashboard funciona sin él.

1. Instala [Ollama](https://ollama.com) en la computadora de la API.
2. Corre `ollama pull qwen2.5-coder:7b` (4.7 GB).
3. Abre la pestaña "Preguntar": la primera carga tarda unos 2 minutos. Las preguntas sugeridas no usan IA.

## Sketches

| Sketch | Qué hace | Manda a |
|---|---|---|
| `luz` | Fotorresistencia y faros (LED RGB). En automático se prenden arriba de 1010 y se apagan abajo de 990; el dashboard puede forzarlos | `POST /Luz`, `POST /Luminaria`, `GET /Comando/pendiente`, `GET /Comando/modo` |
| `luz_sin_db` | Igual que `luz`, pero sin guardar nada | — |
| `pluma` | Botones, plumas y LCD. Cada medio segundo pregunta si el dashboard pidió levantar una | `POST /Pluma`, `GET /Comando/pendiente` |
| `ultrasonicos_a1_a2` | Ultrasónicos de A1 (sensor 7) y A2 (sensor 6) y cartel de A1 según la reservación. Reenvía A3 y A4 si llegan por cable del NodeMCU 2 | `POST /Ultrasonic`, `POST /Servo`, `GET /Reservacion/cartel`, `POST /Reservacion/{id}/cumplida` |
| `ultrasonicos_a3_a4` | Ultrasónicos de A3 (sensor 5) y A4 (sensor 8) | `POST /Ultrasonic` |
| `bomba` | Sensor de temperatura DHT11 (sensor 2), bomba de agua (en la base es el Ventilador) y buzzer. Se prenden de 24 °C para arriba | `POST /Temperature` |

- Todos se conectan a la red `Tec-IoT`.
- La URL de la API es la IP de la PC donde corre. Revísala con `ipconfig` (la IPv4), porque la red del Tec la puede cambiar.

## Agregar el código de un compañero

1. Copia sus controladores a `api/NodeMCUAPI/Controllers/` y sus modelos a `api/NodeMCUAPI/Model/`.
2. Cambia el nombre de su conexión por `GetConnectionString("Estacionamiento")`.
3. Mete sus sketches en `sketches/`. La carpeta se tiene que llamar igual que el `.ino`.
