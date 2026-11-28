# Dashboard · Estacionamiento Inteligente

Plan del proyecto. Todavía no hay código: este documento define **qué** vamos a construir, **cómo se va a sentir usarlo** y **en qué orden**. Las decisiones técnicas vienen después del diseño.

> Lo más importante del proyecto es el **diseño y la experiencia de uso**. Por eso el diseño va primero y se valida con un prototipo antes de conectar la base de datos y el hardware.

---

## 1. Objetivo

Una aplicación web para **ver y controlar** la maqueta del estacionamiento en tiempo real:

- **Ver:** qué cajones están libres, ocupados o reservados; el estado de las plumas y los faros; los números del día (ingresos, tiempo promedio, entradas).
- **Actuar:** levantar y bajar las plumas, encender o apagar los faros, y crear o cancelar reservaciones, desde la misma pantalla.

**Los dos momentos clave de la demo:**
1. **Ver:** alguien pone un carrito en un cajón de la maqueta y, en menos de ~3 segundos, ese cajón cambia en la pantalla, sube el contador y aparece "Auto entró · A2" en la actividad.
2. **Actuar:** el operador da clic en la pluma de entrada en la pantalla y la pluma de la maqueta se levanta; la pantalla confirma cuando la maqueta realmente respondió.

---

## 2. Lo que ya existe

| Pieza | Dónde | Estado |
|---|---|---|
| Base de datos `estacionamiento` (MySQL en Aiven) | [recursos/esquema_estacionamiento.sql](recursos/esquema_estacionamiento.sql) | Creada |
| Routine `sp_add_lectura_luz` + registro del sensor de luz | [../estacionamiento.sql](../estacionamiento.sql) | Creada |
| API ASP.NET Core (.NET 9) con `POST /Luz` | [../NodeMCUAPI_Windows/NodeMCUAPI/NodeMCUAPI](../NodeMCUAPI_Windows/NodeMCUAPI/NodeMCUAPI) | Funciona; se levanta con el comando `estacionamiento` |
| Sketch de faro: fotorresistencia + LED RGB + guardado en la db | [../sketch_sensor_luz/sketch_nov10a](../sketch_sensor_luz/sketch_nov10a) | Funciona; es la base de los faros |
| Sketch con Gemini (práctica IA) | [../sketch_sensor_luz/luz_ia](../sketch_sensor_luz/luz_ia) | Funciona; no es parte del dashboard |
| Referencia visual del dashboard | [referencias/dashboard_referencia.webp](referencias/dashboard_referencia.webp) | — |
| Vista superior de la maqueta | [referencias/maqueta_vista_superior.png](referencias/maqueta_vista_superior.png) | — |

---

## 3. La maqueta en el dashboard

El mapa del dashboard es **la maqueta tal cual**: misma orientación, mismos elementos, mismas posiciones. La referencia tiene 16 cajones en dos filas; nosotros tenemos **4 cajones en una fila**, así que el mapa se rediseña desde la vista superior de la maqueta, no se recorta de la referencia.

### 3.1 Elementos de la maqueta

![Maqueta](referencias/maqueta_vista_superior.png)

| Elemento | Qué es | En la base | Estado |
|---|---|---|---|
| 8 círculos en la parte superior (4 columnas de 2) | **Sensores ultrasónicos**: uno por cajón (cada sensor tiene dos "ojos") | `Sensor` tipo `'Ultrasonico'` → `Ultrasonico` | ✅ Confirmado |
| Las 4 columnas de círculos | **Los 4 cajones** | `Cajon` | ✅ Confirmado |
| 2 hexágonos a los lados | **Faros**: LED RGB que se enciende de noche según una fotorresistencia | `Actuador` tipo `'Luminaria'` → `Luminaria`; lecturas en `Sensor_Luz` | ✅ Confirmado |
| Barra negro con amarillo, abajo a la derecha | **Pluma de entrada** | `Actuador` tipo `'Pluma'` → `Pluma` | ✅ Confirmado |
| Barra negro con amarillo, izquierda | **Pluma de salida** | `Actuador` tipo `'Pluma'` → `Pluma` | ✅ Confirmado |
| Bloque azul central | **Caseta del guardia** | — (solo se dibuja) | ✅ Confirmado |
| 4 puntos rojos en la pared de arriba | **Luz indicadora** de cada cajón: indica si hay carro o no | `Actuador` tipo `'LED'` → `Luz_Indicadora` | ✅ Confirmado |
| Pieza gris pegada a la pared izquierda, junto al primer cajón | **Cartel "Reservado"** que baja cuando el cajón está reservado | `Actuador` tipo `'Indicador_Reserva'` → `Indicador_Reserva` | ✅ Confirmado: solo hay uno, en A1 |
| Cable rojo | Cableado de los ultrasónicos a la caseta (no se dibuja) | — | — |

Los autos **entran por la derecha** (pluma de abajo) y **salen por la izquierda**.

**Solo A1 tiene cartel "Reservado"**, y por eso **solo A1 se puede reservar**. Una reservación sin cartel físico no impide que otro carro se estacione ahí, así que A2–A4 son de uso libre. Coincide con el modelo de la base, donde el cartel de un cajón es opcional (`Cajon.id_actuador_indicador` es NULL en A2–A4).

### 3.2 Boceto del mapa (vista superior, misma orientación que la maqueta)

```
┌──────────────────────────────────────────────────────────────────┐
│  •            •            •            •      ← luz indicadora  │
│ ┌──────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐              │
│ │    A1    │ │    A2    │ │    A3    │ │    A4    │              │
│ │ ⏱ 14:30  │ │ 🚗 1h 12m│ │  ✓ Libre │ │  ✓ Libre │              │
│ └──────────┘ └──────────┘ └──────────┘ └──────────┘              │
│ ▼ cartel "Reservado" de A1                                       │
│                                                                  │
│ ⬡ faro   ━━━━━━━━━━━━━━┳━━━━━━━━━━┓                     faro ⬡   │
│          pluma salida  ┃ caseta   ┃                              │
│                        ┃ guardia  ┣━━━━━━━━━━━━━━━━━━            │
│   ↓ salen              ┃          ┃ pluma entrada     ↑ entran   │
└────────────────────────┻━━━━━━━━━━┻──────────────────────────────┘
```

- Proporciones aproximadas; el mapa final se traza encima de la vista superior de la maqueta para que coincida.
- Nombres de cajón: **A1–A4** de izquierda a derecha, igual que `id_cajon` 1–4.
- Con solo 4 cajones, cada uno puede ser **grande**: estado, tiempo estacionado, tipo de cajón y tarifa.
- Las plumas se dibujan **arriba o abajo**, los faros **encendidos o apagados** con un halo de luz, la luz indicadora de cada cajón con su color y el cartel de A1 **arriba o abajo**. Todo lo que se puede controlar se puede tocar en el mapa.

---

## 4. Diseño y experiencia de uso

### 4.1 Quién lo usa y para qué

| Persona | Situación | Lo que necesita |
|---|---|---|
| **Guardia / operador** | Está en la caseta con la pantalla abierta todo el día | Saber de un vistazo si hay lugar y si algo falla; levantar una pluma o apartar un cajón con 1–2 clics |
| **Evaluador en la demo** | Mira la pantalla mientras alguien mueve carritos en la maqueta | Ver que la maqueta y la pantalla están sincronizadas, en ambos sentidos |
| **Administrador** | Revisa el día al cierre | Ingresos, ocupación y horas pico |

### 4.2 Principios de diseño

1. **El mapa es el protagonista.** Ocupa la mayor parte de la pantalla y es también el control: se toca la pluma para moverla, se toca un cajón para reservarlo.
2. **Se entiende de un vistazo**, a 2 metros del monitor: números grandes y pocos colores con significado fijo.
3. **Nunca solo color.** Cada estado lleva color, ícono y texto.
4. **Honesto con el tiempo real.** Siempre visible "Actualizado hace 3 s". Si los datos dejan de llegar, se nota.
5. **Una acción no está hecha hasta que la maqueta la confirma.** La pantalla muestra "enviando…" hasta que el hardware responde; nunca finge que la pluma subió.
6. **Fiel a la maqueta.** Lo que se ve en la mesa es lo que se ve en la pantalla, en la misma posición.

### 4.3 Estados de un cajón

| Estado | Color | Ícono | Texto | Origen del dato |
|---|---|---|---|---|
| Libre | Verde | ✓ | "Libre" | `vista_cajon.ocupado = 0` |
| Ocupado | Azul | Auto | Tiempo estacionado ("1 h 12 min") | `vista_cajon.ocupado = 1` + registro abierto |
| Reservado (solo A1) | Ámbar | Reloj | "Reservado · 14:30" | `Reservacion.estado = 'activa'` |
| Sin señal | Gris | ⚠ | "Sin señal" | Última lectura de su ultrasónico hace más de N segundos |

"Fuera de servicio" de la referencia no existe en la base; se reemplaza por **sin señal**, que sí se puede calcular y avisa si un sensor se desconectó.

### 4.4 Acciones desde el dashboard

| Elemento | Acciones | Cómo se activa |
|---|---|---|
| Pluma de entrada | Levantar · Bajar | Clic en la pluma del mapa o botón en la barra de acciones |
| Pluma de salida | Levantar · Bajar | Igual |
| Faros (cada uno o ambos) | **Automático** (fotorresistencia) · Forzar encendido · Forzar apagado | Clic en el faro → selector de 3 opciones |
| A1 libre | Reservar (para quién y a qué hora); **baja el cartel "Reservado"** de la maqueta | Clic en el cajón → panel lateral |
| A1 reservado | Cancelar reservación (sube el cartel) · Ver detalle | Clic en el cajón → panel lateral |
| A2–A4 libres | Ver detalle (tipo y tarifa). Sin botón de reservar, con la nota "Reservaciones solo en A1" | Clic en el cajón → panel lateral |
| Cajón ocupado | Ver detalle (desde cuándo, cuánto lleva cobrado) | Clic en el cajón → panel lateral |

**Ciclo de vida de una acción** (lo que ve el operador):

```
 [Levantar pluma] ──clic──▶  Enviando…  ──▶  Esperando a la maqueta  ──▶  ✓ Pluma arriba
                                                     │
                                                     └── ~10 s sin respuesta ──▶  ⚠ La maqueta no respondió · Reintentar
```

- El elemento del mapa muestra el estado intermedio (por ejemplo, la pluma parpadea mientras espera).
- **Sin diálogos de "¿Estás seguro?"** para acciones que se pueden deshacer con otro clic (pluma, faros). Solo **cancelar una reservación** pide confirmación, porque afecta a otra persona.
- Cada acción aparece en la actividad reciente con quién la hizo: "Pluma de entrada levantada · Operador · 13:42".
- Los faros en modo forzado muestran una etiqueta visible ("Manual") y un botón para volver a automático, para que no se queden olvidados encendidos de día.

**Qué es automático y qué es manual:**

| Comportamiento | Quién lo decide | ¿Funciona sin internet? |
|---|---|---|
| Luz indicadora cambia cuando llega o se va un carro | El NodeMCU, con su ultrasónico | Sí |
| Faros se encienden de noche | El NodeMCU, con la fotorresistencia | Sí |
| Cartel de A1 sube cuando llega el carro que reservó | El NodeMCU, con el ultrasónico de A1 | Sí |
| Levantar/bajar plumas, forzar faros, bajar el cartel al reservar | El operador, desde el dashboard | No |

Lo automático vive en el NodeMCU para que la maqueta siga funcionando aunque se caiga el WiFi o la API. El dashboard solo **muestra** lo automático y **manda** lo manual.

### 4.5 Arquitectura de información

**MVP: una sola pantalla, el Panel principal**, con el mapa interactivo y el panel lateral de detalle.

Después del MVP, solo si da tiempo:
- **Reservaciones:** lista completa, filtros, historial.
- **Estadísticas:** ocupación por hora, ingresos por día, uso por cajón.
- **Ambiente:** historial de la fotorresistencia y de los faros.
- **Configuración:** tarifas por tipo de cajón, umbral de ocupado, tiempo de "sin señal".

### 4.6 Layout del Panel principal (escritorio, 1440 × 900)

```
┌────────┬──────────────────────────────────────────────────────────────────┐
│        │ Estacionamiento Inteligente            ● En línea · 13:42 · 24°C │
│  Logo  ├────────────┬────────────┬────────────┬────────────┐             │
│        │ 2 / 4      │ $1,560     │ 1 h 24 min │ 1          │             │
│ Panel  │ ocupados   │ ingresos   │ promedio   │ reservado  │             │
│ Reserv.├────────────┴────────────┴────────────┴────────────┼─────────────┤
│ Estad. │                                                   │ Controles   │
│ Config │            MAPA INTERACTIVO DE LA MAQUETA         │ plumas ▲▼   │
│        │                  (sección 3.2)                    │ faros  A/On │
│        │                                                   ├─────────────┤
│        │                                                   │ Actividad   │
│        │                                                   │ reciente    │
│        ├───────────────────────────────────────────────────┴─────────────┤
│        │ Entradas de vehículos hoy (por hora)                            │
└────────┴─────────────────────────────────────────────────────────────────┘
        Al dar clic en un cajón se abre un panel lateral a la derecha con su detalle y acciones.
```

Cambios respecto a la referencia:
- **"Ocupación 75 %" se quita**: con 4 cajones repite lo mismo que "2 / 4". En su lugar van las **reservaciones activas**.
- **"Consumo 12.4 W" se quita**: la base no lo mide.
- El panel "Luminarias" se vuelve **"Controles"**: plumas y faros con su estado y sus botones, siempre a la mano. Las mismas acciones están en el mapa; este panel es el atajo y sirve también en celular.

**Responsive:**
- **Tablet:** el menú lateral pasa a barra superior; "Controles" y "Actividad" bajan debajo del mapa.
- **Celular:** los controles van primero (es lo que se quiere hacer desde el celular), luego el mapa a todo lo ancho, luego tarjetas y actividad.

### 4.7 Estados de pantalla

| Situación | Qué se ve |
|---|---|
| Cargando por primera vez | Esqueletos (skeletons) con la forma de las tarjetas y del mapa |
| La API no responde | Banner arriba: "Sin conexión con el servidor · reintentando". Se quedan los últimos datos, atenuados, y **los controles se desactivan** |
| Un sensor dejó de mandar datos | Solo ese cajón pasa a "sin señal"; el resto sigue normal |
| Una acción no recibió respuesta | El elemento vuelve a su estado real y aparece "La maqueta no respondió · Reintentar" |
| Día sin movimiento | Gráfica con "Aún no hay entradas hoy" |
| Ingresos sin registros | "$0" con "Sin salidas registradas hoy" |

### 4.8 Sistema visual (propuesta inicial, sale de la referencia)

**Tema:** oscuro, como la referencia.

| Token | Uso | Valor propuesto |
|---|---|---|
| `--fondo` | Fondo de la app | `#0B0E12` |
| `--superficie` | Tarjetas | `#13171C` |
| `--borde` | Bordes sutiles | `#222831` |
| `--texto` | Texto principal | `#E9EDF1` |
| `--texto-2` | Texto secundario | `#8B95A1` |
| `--libre` | Cajón libre / acento de marca | `#84CC16` (verde lima) |
| `--ocupado` | Cajón ocupado | `#3B82F6` (azul) |
| `--reservado` | Cajón reservado | `#F59E0B` (ámbar) |
| `--sin-senal` | Sin señal | `#6B7280` (gris) |
| `--alerta` | Errores | `#EF4444` (rojo) |

- **Tipografía:** Inter, con números tabulares para que los contadores no "bailen".
- **Íconos:** Lucide.
- **Animación:** 200–300 ms en cambios de estado; la pluma gira como en la maqueta; respetar `prefers-reduced-motion`.
- **Contraste:** mínimo AA (4.5:1).
- **Botones de control:** grandes (mínimo 44 px de alto) para usarse en tablet o celular.

---

## 5. Qué muestra cada pieza y de dónde sale el dato

| Pieza del dashboard | Dato | Tablas / vistas |
|---|---|---|
| Cajones ocupados (2 / 4) | Cajones con `ocupado = 1` | `vista_cajon` |
| Estado de cada cajón | Libre / ocupado / reservado / sin señal | `vista_cajon`, `Reservacion`, `Ultrasonico.fecha_hora` |
| Tiempo estacionado | Ahora − `hora_entrada` del registro abierto | `Registro_Estacionamiento` (`hora_salida IS NULL`) |
| Tipo y tarifa del cajón | Nombre y tarifa por hora | `Cajon` → `Tipo_Cajon` |
| Ingresos del día | Suma de `costo` de las salidas de hoy | `vista_registro` |
| Tiempo promedio | Promedio de `tiempo_minutos` de hoy | `vista_registro` |
| Reservaciones activas | Conteo de `estado = 'activa'` | `Reservacion` |
| Estado de cada pluma | Último evento | `Pluma` |
| Estado de cada faro | Último evento | `Luminaria` |
| Luz indicadora de cada cajón | Último evento | `Luz_Indicadora` |
| Cartel "Reservado" de A1 | Último evento (visible / oculto) | `Indicador_Reserva` |
| Acción en curso ("Enviando…", "No respondió") | Último comando del actuador | `Comando` (nueva, sección 7.3) |
| Nivel de luz ambiente | Última lectura (0–1024 → %) | `Sensor_Luz` |
| Temperatura del encabezado | Última lectura (si hay sensor) | `Temperatura` |
| Actividad reciente | Entradas, salidas, plumas, faros y reservaciones, por hora | `Registro_Estacionamiento`, `Pluma`, `Luminaria`, `Reservacion` |
| Entradas por hora | Conteo de `hora_entrada` de hoy por hora | `Registro_Estacionamiento` |
| "En línea · hace X s" | Lectura más reciente de cualquier sensor | `Ultrasonico`, `Sensor_Luz`, `Temperatura` |

---

## 6. Huecos y riesgos en los datos (resolver antes de construir)

1. **Nada escribe en `Registro_Estacionamiento`.** Ingresos, tiempo promedio, tiempo por cajón y la gráfica de entradas dependen de esa tabla. Hace falta una regla: cuando el ultrasónico de un cajón pasa de libre a ocupado se abre un registro; cuando pasa a libre se cierra con `hora_salida`. Vive en la API o en una routine. **Sin esto, la mitad de las tarjetas quedan en cero.**
2. **`id_usuario` es obligatorio en el registro**, pero el sensor no sabe quién llegó. Propuesta: un usuario genérico "Visitante" para quien llega sin reservación; si el cajón estaba reservado, se usa el usuario de la reservación.
3. **No hay dónde guardar las órdenes del dashboard.** Las tablas `Pluma` y `Luminaria` registran lo que *pasó*, no lo que se *pidió*. ✅ Aprobado agregar una tabla `Comando`; su diseño está en la sección 7.3. Hay que actualizar el diagrama entidad-relación.
4. **Modo de los faros.** Para "Automático / Forzado" el faro necesita saber en qué modo está. Se resuelve con la tabla `Comando` (sección 7.3, regla 5).
5. **Zona horaria.** `NOW()` en Aiven da hora UTC (6 horas adelante de México). Hay que elegir una sola convención para toda la base, o "hoy" y "hace 3 s" saldrán mal.
6. **Tipo del sensor de luz:** el esquema dice `'Luz'`, pero lo registramos como `'Fotorresistencia'`. Conviene unificarlo.
7. **Umbral de ocupado:** la vista usa 10 cm. Hay que medirlo en la maqueta con un carrito.
8. **Quién puede actuar.** Cualquiera en la red Tec-IoT que abra el dashboard podría levantar las plumas. Para la demo puede bastar; si no, un inicio de sesión simple con la tabla `Usuario`.

---

## 7. Arquitectura técnica (propuesta, se confirma al terminar el diseño)

### 7.1 Ver (sensores → pantalla)

```
NodeMCU ──POST lecturas──▶  API ASP.NET  ──▶  MySQL
                               ▲
Dashboard ──GET cada ~2 s──────┘
```

### 7.2 Actuar (pantalla → maqueta)

```
Dashboard ──POST "levantar pluma"──▶  API  ──▶  tabla de comandos (pendiente)
                                                     │
NodeMCU ──GET "¿hay comandos?" cada ~1 s ────────────┘
   │
   └─ mueve la pluma ──POST evento a Pluma──▶ API ──▶ comando = ejecutado
                                                     │
Dashboard ve el evento en su siguiente consulta ◀────┘  → "✓ Pluma arriba"
```

- **Recomendado: el NodeMCU pregunta por comandos** cada ~1 segundo. Funciona aunque la red no deje que la PC le hable directo al NodeMCU, guarda historial y la confirmación sale sola (el evento en `Pluma` / `Luminaria`). Tiempo total: ~1–3 s.
- **Alternativa:** el NodeMCU tiene su propio servidor web y la API le habla directo. No necesita tabla nueva, pero la API debe conocer la IP de cada NodeMCU y la red debe permitir esa conexión.

### 7.3 Diseño de la tabla `Comando` (planeación, sin SQL todavía)

Guarda cada orden que el dashboard le manda a un actuador, desde que se pide hasta que la maqueta la cumple o se vence.

**Campos**

| Campo | Para qué sirve |
|---|---|
| `id_comando` | Identificador |
| `id_actuador` | A qué aparato va (pluma, faro, cartel). Relación con `Actuador` |
| `id_usuario` | Quién lo pidió, para la actividad reciente ("· Operador"). Relación con `Usuario` |
| `accion` | Qué se pide (ver tabla de abajo) |
| `estado` | `pendiente` → `ejecutado`, `vencido` o `reemplazado` |
| `fecha_creacion` | Cuándo se pidió |
| `fecha_ejecucion` | Cuándo la maqueta confirmó (vacío mientras no confirme) |

**Acciones válidas por tipo de actuador**

| Actuador | Acciones |
|---|---|
| Pluma | `levantar`, `bajar` |
| Faro (Luminaria) | `automatico`, `encender`, `apagar` |
| Cartel (Indicador_Reserva) | `mostrar`, `ocultar` |

**Reglas** (lo que hay que "planear bien")

1. **Un solo comando pendiente por actuador.** Si el operador da 3 clics seguidos en la pluma, solo cuenta el último; los anteriores quedan `reemplazado`. Así la pluma no sube, baja y vuelve a subir.
2. **Los comandos se vencen.** Si en ~10 s nadie lo recoge, pasa a `vencido` y el dashboard muestra "La maqueta no respondió". El NodeMCU **nunca** ejecuta un comando vencido: si se desconecta un minuto, al volver no debe levantar la pluma sola.
3. **La confirmación es una sola operación.** Cuando el NodeMCU cumple la orden, en un solo paso: registra el evento en la tabla del aparato (`Pluma`, `Luminaria` o `Indicador_Reserva`) y marca el comando como `ejecutado`. Si se hiciera en dos pasos, podría quedar uno sin el otro.
4. **El NodeMCU solo recoge sus propios comandos.** Cada NodeMCU sabe qué `id_actuador` controla y pregunta solo por esos.
5. **El modo del faro es su último comando ejecutado.** `automatico` = obedece a la fotorresistencia; `encender`/`apagar` = forzado. No hace falta otra columna. Al reiniciar, el NodeMCU pregunta cuál es su modo actual.
6. **Reservar y cancelar crean comandos solos.** Al crear una reservación de A1, la API crea el comando `mostrar` para el cartel; al cancelarla, `ocultar`. El operador no tiene que hacerlo a mano.
7. **Lo automático no pasa por aquí.** Cuando el carro llega y el NodeMCU sube el cartel o cambia la luz indicadora, solo registra el evento; no crea comando.

**Ciclo de vida**

```
            ┌──── nuevo comando del mismo actuador ───▶ reemplazado
pendiente ──┼──── el NodeMCU lo cumple ───────────────▶ ejecutado
            └──── pasan ~10 s sin respuesta ──────────▶ vencido
```

### 7.4 Decisiones generales

- **El dashboard nunca se conecta directo a MySQL.** Todo pasa por la API; la contraseña no puede llegar al navegador.
- **Recomendación:** que la misma API sirva el dashboard (HTML/CSS/JS en `wwwroot`). Un solo servidor, un solo comando (`estacionamiento`), sin CORS. Mapa en **SVG** trazado sobre la vista superior de la maqueta; gráficas con **Chart.js**.
- **Alternativa:** React + Vite como frontend separado, si el equipo ya lo domina.
- **Tiempo real con consultas periódicas** (polling), no WebSockets: suficiente y mucho más simple.
- **Pendiente de seguridad:** la cadena de conexión con contraseña está escrita en los controllers. Moverla a `appsettings` o user-secrets antes de compartir el repositorio.

---

## 8. Roadmap

Cada fase termina con algo que se puede ver o probar. No se pasa a la siguiente sin cerrar la anterior.

### Fase 0 · Planeación — *en curso*
**Meta:** saber exactamente qué se construye.
- [x] Identificar los elementos de la maqueta
- [x] Decidir que el dashboard también actúa
- [x] Aprobar la tabla `Comando` y planear sus reglas (7.3)
- [x] Confirmar que solo A1 tiene cartel → solo A1 es reservable
- [ ] Responder la sección 9 (se puede hacer durante la Fase 1)
- **Terminado cuando:** no queda ninguna pieza de la maqueta sin identificar.

### Fase 1 · Diseño y experiencia de uso — *la más importante*
**Meta:** que el dashboard se sienta bien antes de escribir la parte real.
1. ✅ **Mapa:** trazar la maqueta en limpio, con los 4 cajones, plumas, faros y caseta en su lugar. → [diseno/mapa.html](diseno/mapa.html) (interactivo, con datos simulados y botón "Simular")
   - Exploración visual: 3 propuestas (A base, B vidrio, C negro) para comparar en [diseno/index.html](diseno/index.html). Comparten la lógica en `diseno/nucleo.js` y el estilo del mapa en `diseno/mapa-base.css`. Siguiente: elegir lo mejor de cada una y unirlo.
   - **v3.0 definitiva en construcción:** [diseno/dashboard-v3.html](diseno/dashboard-v3.html), parte de Vidrio 2.0. Cambios: ocupado en azul (se probó rojo y se descartó); maqueta menos redonda (líneas de cajón pintadas, esquinas rectas) y autos vectoriales detallados con colores reales distintos por cajón.
   - Base de la v3: **B2 · Vidrio 2.0** ([diseno/propuesta-vidrio-2.html](diseno/propuesta-vidrio-2.html)): maqueta con cajones como mosaicos de vidrio, resumen de hoy y pestaña Historial con gráficas (datos simulados; la tabla de cada gráfica dice de qué tabla de la base saldría).
2. ✅ **Wireframes:** se saltaron; se fue directo a propuestas navegables (A, B, C, B2) y se eligió la mejor.
3. ✅ **Mockup** con todos los estados → **diseño final aprobado: [diseno/dashboard-v3.html](diseno/dashboard-v3.html)** (vidrio, ocupado en azul, maqueta con autos detallados, resumen "Hoy" y pestaña Historial).
4. ✅ **Prototipo navegable con datos simulados:** la misma v3, con el botón "Simular".
5. **Prueba con 2–3 personas:** "¿Cuántos lugares hay libres? Levanta la pluma de entrada. Reserva el A1." Se ajusta lo que confunda.
- **Terminado cuando:** alguien que nunca vio el proyecto contesta y hace esas tareas sin ayuda.

### Fase 2 · Datos
**Meta:** que la base tenga todo lo que el diseño necesita.
- Regla de entrada/salida en `Registro_Estacionamiento` y usuario "Visitante" (6.1, 6.2)
- Tabla `Comando` con sus reglas (7.3) y actualizar el diagrama entidad-relación
- Una sola zona horaria (6.5)
- Datos iniciales: tipos de cajón con tarifa, 4 cajones, 4 ultrasónicos, 4 luces indicadoras, 1 cartel, 2 plumas, 2 faros
- **Terminado cuando:** con datos de prueba, una consulta da todo lo que pide la tabla de la sección 5.

### Fase 3 · API
**Meta:** que el dashboard y los NodeMCU tengan con quién hablar.
- Endpoints de lectura: resumen, cajones, actividad, entradas por hora, controles
- Endpoints de acción: plumas, faros, reservaciones
- Endpoint para que el NodeMCU recoja sus comandos y confirme
- **Terminado cuando:** todo se puede probar desde Swagger.

### Fase 4 · Dashboard real
**Meta:** el prototipo de la Fase 1, ahora con datos reales.
- Cambiar los datos simulados por la API
- Estados de carga, error y sin señal
- Responsive
- **Terminado cuando:** cambiar un dato en la base se refleja en la pantalla en menos de 3 s, y una acción crea su comando.

### Fase 5 · Integración con la maqueta
**Meta:** que la maqueta y la pantalla hablen en ambos sentidos.
- Ultrasónicos mandando distancias (1 por cajón)
- Plumas recibiendo comandos y confirmando
- Faros: el sketch actual + modo automático / forzado
- Calibrar el umbral de ocupado y medir latencias
- **Terminado cuando:** los dos momentos clave de la sección 1 funcionan 10 veces seguidas.

### Fase 6 · Demo
- Guion: qué se mueve en la maqueta y qué se toca en la pantalla, en qué orden
- **Plan B:** el modo simulación del prototipo, por si falla el WiFi ese día
- Ensayo completo

---

## 9. Preguntas abiertas

1. ¿Hay un botón físico para la pluma (tabla `Boton`)? ¿Y un ventilador / sensor de temperatura en la maqueta?
2. ¿Los dos faros usan la misma fotorresistencia o cada uno tiene la suya?
3. ¿Cuántos NodeMCU hay y qué controla cada uno? (define qué comandos recoge cada uno, regla 4 de 7.3)
4. ¿Hay tipos de cajón distintos (normal, discapacitados, eléctrico)?
5. ¿Hace falta inicio de sesión para actuar, o basta para la demo sin él? (6.8)
6. ¿En qué se presenta? (monitor, proyector, laptop)
7. ¿Nos quedamos con el nombre "ParkSync"?
8. ¿HTML/JS servido por la misma API, o React? (7.4)

**Ya respondidas:** pluma de entrada = derecha (abajo), salida = izquierda · los puntos rojos son luces indicadoras · la pieza gris es el cartel "Reservado" · se aprueba la tabla `Comando` · solo A1 tiene cartel y es el único reservable.

---

## 10. Recursos

**Del proyecto**
- Referencia visual: [referencias/dashboard_referencia.webp](referencias/dashboard_referencia.webp)
- Maqueta (vista superior): [referencias/maqueta_vista_superior.png](referencias/maqueta_vista_superior.png)
- Esquema de la base: [recursos/esquema_estacionamiento.sql](recursos/esquema_estacionamiento.sql)
- Routine del sensor de luz: [../estacionamiento.sql](../estacionamiento.sql)
- API: [../NodeMCUAPI_Windows/NodeMCUAPI/NodeMCUAPI](../NodeMCUAPI_Windows/NodeMCUAPI/NodeMCUAPI) (se levanta con `estacionamiento` en PowerShell; Swagger en `http://localhost:5195/swagger`)
- Sketches: [../sketch_sensor_luz](../sketch_sensor_luz)

**Herramientas propuestas**
- Tipografía: Inter — https://fonts.google.com/specimen/Inter
- Íconos: Lucide — https://lucide.dev
- Gráficas: Chart.js — https://www.chartjs.org
- Contraste: WebAIM Contrast Checker — https://webaim.org/resources/contrastchecker/
