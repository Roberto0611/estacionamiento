# Información técnica para el reporte · Estacionamiento IoT

Solo lo que sale del código y de la base. Los datos medidos se consultaron el 1 de diciembre de 2026 a las 12:01 (hora de Monterrey). Repositorio: <https://github.com/Roberto0611/estacionamiento>

## 5c. Microcontrolador

NodeMCU ESP8266 (ESP-12E), lógica de 3.3 V y WiFi de 2.4 GHz, programado en C++ con Arduino IDE.

| NodeMCU | Sketch | Componentes y pines |
|---|---|---|
| A1/A2 y cartel | `sketches/ultrasonicos_a1_a2` | HC-SR04 de A1: TRIG D1, ECHO D2 · HC-SR04 de A2: TRIG D6, ECHO D7 · servo D5 · LEDs D0 y D8 · recibe A3/A4 por cable en D4 |
| A3/A4 | `sketches/ultrasonicos_a3_a4` | HC-SR04: D1/D2 y D6/D7 · LEDs D0 y D8. Es la versión del repo; **falta el código que usa Sebas**, que manda por cable |
| Plumas | `sketches/pluma` | Puente H TB6612FNG: D1, D2, D3, D4 y STBY D0 · botones D6 y D8 · LCD I2C 16×2: SDA D5, SCL D7 |
| Luz | `sketches/luz` | Fotorresistencia A0 · LED RGB de ánodo común D5, D6, D7 · motor de vibración D8 |
| Bomba | `sketches/bomba` | DHT11 D4 · relevador D1 · buzzer D2 |

## 5c. Sensores, actuadores y reglas

| Sensor | Variable | Regla |
|---|---|---|
| HC-SR04 | Distancia (cm) | Menos de 7 cm = ocupado; 255 = sin eco. En A1 y A2 se piden 2 lecturas seguidas |
| Fotorresistencia | Luz (0 a 1024) | Los faros encienden arriba de 1010 y apagan abajo de 990 |
| DHT11 | Temperatura (°C) | Bomba y buzzer se activan desde 24 °C |
| Botones | Pulsación | La pluma sube, espera 5 s y baja |

| Actuador | Qué hace |
|---|---|
| 2 motores (TB6612FNG) | Pluma de entrada y pluma de salida |
| Servomotor | Cartel "Reservado" de A1: 90° con reservación, 0° sin ella |
| LED RGB | Faros; los dos están conectados juntos |
| LEDs de cajón | Apagado con carro, encendido libre |
| Relevador | Bomba de agua (en la base es el Ventilador) |
| Buzzer | Alarma de temperatura |
| LCD 16×2 | Mensajes de acceso |
| Motor de vibración | Vibra 1 s al encender los faros; no se guarda en la base |

## 5c. Estructura de datos

Base de datos MySQL en Aiven, llamada `estacionamiento`: **18 tablas, 2 vistas y 1 rutina**.

### Tablas

| Grupo | Tabla | Campos |
|---|---|---|
| Dispositivos | `Sensor` | id_sensor (PK), tipo_sensor |
| Dispositivos | `Actuador` | id_actuador (PK), tipo_actuador |
| Usuarios | `Usuario` | id_usuario (PK), nombre, apellido, correo (único), contrasena |
| Usuarios | `Telefono_Usuario` | id_usuario y telefono (PK), id_usuario (FK) |
| Estacionamiento | `Tipo_Cajon` | id_tipo_cajon (PK), nombre, tarifa_hora |
| Estacionamiento | `Cajon` | id_cajon (PK), id_tipo_cajon (FK), id_actuador_led (FK), id_actuador_indicador (FK, opcional), id_sensor_ultrasonico (FK) |
| Estacionamiento | `Reservacion` | id_reservacion (PK), id_usuario (FK), id_cajon (FK), fecha_hora, estado |
| Estacionamiento | `Registro_Estacionamiento` | id_registro (PK), id_usuario (FK), id_cajon (FK), hora_entrada, hora_salida, tarifa_aplicada |
| Eventos | `Ventilador` | id_evento (PK), id_actuador (FK), estado, fecha_hora |
| Eventos | `Luminaria` | id_evento (PK), id_actuador (FK), estado, fecha_hora |
| Eventos | `Pluma` | id_evento (PK), id_actuador (FK), estado, fecha_hora |
| Eventos | `Luz_Indicadora` | id_evento (PK), id_actuador (FK), estado, fecha_hora |
| Eventos | `Indicador_Reserva` | id_evento (PK), id_actuador (FK), id_reservacion (FK, opcional), estado, fecha_hora |
| Lecturas | `Temperatura` | id_lectura (PK), id_sensor (FK), id_evento_ventilador (FK, opcional), valor, fecha_hora |
| Lecturas | `Sensor_Luz` | id_lectura (PK), id_sensor (FK), id_evento_luminaria (FK, opcional), valor, fecha_hora |
| Lecturas | `Boton` | id_lectura (PK), id_sensor (FK), id_evento_pluma (FK, opcional), fecha_hora |
| Lecturas | `Ultrasonico` | id_lectura (PK), id_sensor (FK), id_evento_luz_indicadora (FK, opcional), id_evento_indicador (FK, opcional), distancia, fecha_hora |
| Órdenes | `Comando` | id_comando (PK), id_actuador (FK), id_usuario (FK, opcional), accion, estado, fecha_creacion, fecha_ejecucion |

### Estados, vistas y rutina

- `Reservacion.estado`: activa, cumplida o cancelada.
- `Comando.estado`: pendiente, ejecutado, vencido o reemplazado.
- `vista_cajon`: última distancia de cada cajón y si está ocupado.
- `vista_registro`: tiempo y costo de cada registro.
- `sp_add_lectura_luz`: guarda una lectura de luz.

### Cajones y tarifas

| Cajón | Tipo | Tarifa por hora | Ultrasónico (id_sensor) | LED (id_actuador) | Cartel (id_actuador) |
|---|---|---|---|---|---|
| A1 | Reservable | $30 | 7 | 4 | 8 |
| A2 | Estándar | $20 | 6 | 5 | — |
| A3 | Estándar | $20 | 5 | 6 | — |
| A4 | Estándar | $20 | 8 | 7 | — |

### Archivos SQL

| Archivo | Contenido |
|---|---|
| `bd/esquema_estacionamiento.sql` | Esquema original. **No volver a correrlo: empieza con `DROP DATABASE`** |
| `bd/comando.sql` | Tabla `Comando`, agregada después |
| `bd/rutinas.sql` | Rutina del sensor de luz |
| `bd/consultas_dashboard.sql` | Consultas del dashboard, comentadas. Faltan dos columnas agregadas después: el id de la reservación y el modo de los faros |

### JSON de ejemplo

```text
POST /Ultrasonic   {"deviceId": 7, "distance": 12.13}
POST /Luz          {"idSensor": 1, "idEventoLuminaria": null, "valor": 748}
POST /Temperature  {"deviceId": 2, "temp": 24.5, "ventilador": true}
POST /Pluma        {"pluma": 1, "estado": "ARRIBA", "boton": 1, "comando": null}
POST /Servo        {"idActuador": 8, "idReservacion": 14, "estado": "Habilitado"}
POST /Luminaria    {"encendida": true, "comando": 12}
POST /Comando      {"idActuador": 9, "accion": "encender"}
POST /Reservacion  {"idUsuario": 1, "hora": "18:30"}
```

## 5c. Servidor web e interfaz

| Parte | Tecnología |
|---|---|
| API REST | ASP.NET Core en .NET 9 (C#), MySql.Data 8.3.0 y Swagger. 13 controladores, puertos 5195 y 46555 |
| Dashboard | HTML, CSS, JavaScript y SVG, sin framework. Lo sirve la misma API |
| Protocolo | HTTP con JSON y consultas periódicas; no usa WebSockets |
| Control de versiones | Git y GitHub |

- **Pestaña En vivo:** mapa de la maqueta, ocupación, plumas, faros, bomba, reservaciones y resumen del día.
- **Pestaña Historial:** filtro de 7 o 30 días, 4 indicadores y 8 gráficas con su tabla.
- **Pestaña Preguntar:** preguntas en español sobre los datos, con gráfica y tabla.
- **Actualización:** el estado se consulta 0.5 s después de cada respuesta; el historial, cada 60 s.

### Rutas principales

| Ruta | Para qué |
|---|---|
| `GET /Dashboard/estado` | Estado actual de la maqueta |
| `GET /Dashboard/historial` | Resumen por día |
| `POST /Comando`, `GET /Comando/pendiente`, `GET /Comando/{id}` | Crear, entregar y consultar una orden |
| `POST /Reservacion`, `POST /Reservacion/{id}/cancelar`, `POST /Reservacion/{id}/cumplida` | Reservar A1 y terminar la reservación |
| `POST /Agente`, `GET /Agente/estado` | Preguntas sobre los datos con IA local |
| `GET /Reservacion/cartel` | El NodeMCU pregunta cómo debe estar el cartel |
| `POST /Ultrasonic`, `/Luz`, `/Temperature` | Guardar lecturas |
| `POST /Pluma`, `/Luminaria`, `/Servo` | Guardar eventos de los actuadores |

## 5c. Arquitectura

```mermaid
flowchart LR
    S[Sensores] --> N[NodeMCU ESP8266]
    N -->|HTTP y JSON por WiFi| A[API ASP.NET Core]
    A <--> B[(MySQL en Aiven)]
    D[Dashboard web] <-->|HTTP| A
    N -.->|pregunta cada 0.5 s| A
    N --> X[Actuadores]
```

**Control desde el dashboard (plumas y faros):**

1. El dashboard manda la orden y la API la guarda en `Comando`.
2. El NodeMCU la recoge; pregunta cada 0.5 s.
3. Mueve el actuador y confirma.
4. El dashboard muestra el cambio. Si nadie recoge la orden en 10 s, vence.

**Cartel:** no usa `Comando`. Sigue a la reservación activa, así que se acomoda aunque el NodeMCU haya estado apagado.

## 6a. Datos obtenidos

| Dato | Valor |
|---|---|
| Lecturas ultrasónicas | 2,033; de ellas 1,075 (52.9 %) fueron 255 o sin eco |
| Temperatura | 193 lecturas, de 19.4 a 26.7 °C, promedio 23.02 °C, desviación 1.49; 56 en 24 °C o más |
| Bomba | 33 eventos: 15 encendidos y 18 apagados |
| Plumas | 37 ciclos, 5.46 s en promedio (de 5 a 7 s) |
| Origen de las subidas | 32 con botón y 5 sin botón (dashboard) |
| Reservaciones | 13, de ellas 3 canceladas |

| Cajón | Lecturas | Menos de 7 cm | De 7 a 15 cm | En 255 |
|---|---|---|---|---|
| A1 | 563 | 120 | 175 | 221 |
| A2 | 482 | 76 | 7 | 338 |
| A3 | 468 | 82 | 4 | 274 |
| A4 | 520 | 84 | 19 | 242 |

Estas lecturas son de todas las pruebas, desde el 18 de noviembre. Incluyen versiones anteriores de los sketches, con otros umbrales.

### Tiempos de la API (mediciones puntuales durante el desarrollo)

| Operación | Tiempo |
|---|---|
| Guardar una orden | 0.24 s |
| Entregar una orden al NodeMCU | 0.008 s |
| Consultar el estado | ~0.5 s |
| Consultar el estado antes de agrupar consultas | ~4.9 s; al agruparlas en 2 bajó a ~0.4 s |
| Consultar el estado con 6,662 lecturas ultrasónicas, antes de corregir la consulta | 19 a 22 s; después, ~0.8 s (3 s la primera vez) |
| Orden del dashboard a la confirmación, en la prueba de 15 min (faros) | 1.33 s en promedio, 2 s máximo (resolución de 1 s) |

## 6c. Errores encontrados y cómo se resolvieron

| Problema | Solución |
|---|---|
| El NodeMCU dejaba de enviar después del primer POST | Conexión HTTP nueva en cada envío |
| El NodeMCU se detenía esperando a la base | La API responde de inmediato y guarda después |
| Lecturas que brincan en los ultrasónicos | Se piden 2 lecturas seguidas para cambiar de estado |
| Distancia de ocupado distinta en cada parte | Se igualó a 7 cm en la API y en el sketch de A1/A2 |
| Horas mezcladas (UTC y Monterrey) | La API convierte cada tabla antes de comparar |
| Eventos del cartel guardados con el id del ventilador | Se corrigió el id a 8; quedaron 47 filas viejas con el id 1 |
| Dashboard lento (~4.9 s): una consulta por dato, y cada viaje a la base en internet tarda ~250 ms | Varias consultas se agruparon en 2 |
| Órdenes con 2 a 5 s de espera | Los NodeMCU preguntan cada 0.5 s (antes 1 a 2 s), la API confirma sin esperar a la base y el dashboard consulta 0.5 s después de cada respuesta (antes 2 s) |
| El dashboard tardaba hasta ~20 s en actualizarse al crecer la tabla `Ultrasonico` (6,662 lecturas) | Para saber desde cuándo está ocupado un cajón, la consulta buscaba la última lectura libre **otra vez por cada lectura**: el trabajo crecía con el cuadrado de las filas. Ahora esa búsqueda se hace una sola vez por sensor (`LEFT JOIN` con `MAX(fecha_hora)` agrupado) y bajó a ~0.8 s. Además se creó el índice `ix_ultrasonico_sensor_fecha (id_sensor, fecha_hora)` para que no vuelva a crecer |
| WiFi inestable | Tiempos límite y reintentos. En una prueba se perdió 1 de 10 paquetes, con picos de 413 ms |

## 6d. Limitaciones

- `Registro_Estacionamiento` y `Luz_Indicadora` no reciben datos del código. Las entradas, estancias e ingresos son **estimados** con los ultrasónicos.
- La API no pide contraseña, así que cualquiera en la red puede usarla.
- Los movimientos automáticos de los faros no se guardan en `Luminaria`; solo las órdenes del dashboard.
- Si cambia la IP de la computadora, hay que actualizarla en los sketches.
- `Ultrasonico` sigue creciendo. Para que la consulta del estado no se vuelva lenta se creó el índice `ix_ultrasonico_sensor_fecha (id_sensor, fecha_hora)`; con él, el estado tarda 0.64 a 0.78 s.

## 6e. Trabajo futuro

- Llenar `Registro_Estacionamiento` para tener cobros reales.
- Agregar autenticación y subir la API a la nube.
- Guardar toda la base con una sola zona horaria.
- Agregar más cajones reservables.

## 6b y 8. Inteligencia artificial

### En el sistema (6b)

Interfaz en lenguaje natural con un modelo local: **Qwen2.5-Coder 7B en Ollama**, en una laptop con RTX 4060 de 8 GB. No usa servicios de IA en internet. Gemini fue solo una práctica y se quitó.

1. La persona escribe una pregunta en español.
2. El modelo elige una de 12 consultas ya hechas, el cajón y el periodo. Responde en JSON con formato obligatorio.
3. La API corre esa consulta; el resumen y la gráfica salen de SQL y código.

El modelo **no escribe SQL, no ve los datos y no controla la maqueta**. No es texto a SQL: clasifica la intención de la pregunta.

| Prueba | Resultado |
|---|---|
| Elegir consulta, preguntas usadas para ajustar las instrucciones | 16 de 17 |
| Elegir consulta, preguntas nuevas | 17 de 20 |
| Tiempo por pregunta con el modelo cargado | 0.55 s en promedio, 0.62 s máximo |
| Primera carga del modelo | 108 s |
| Escribir SQL libre (se descartó) | Solo 1 de 6 se acercaba a ser correcta; se revisaron leyéndolas, sin ejecutarlas |

Las preguntas las escribió Claude y fueron pocas. Esas cifras son de antes de los últimos ajustes a las instrucciones; después, los 3 fallos se resolvieron al repetirlos, pero no se volvió a medir con preguntas nuevas. Conviene que el equipo lo haga con las suyas.

### Declaración (8)

- **Declaración de uso:** corresponde la **opción B**. Se usó Claude para programar, depurar y documentar, además de reunir esta información. El equipo debe describir qué revisó y validó.
