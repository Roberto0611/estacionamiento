-- Consultas que usa el dashboard (api/NodeMCUAPI/Controllers/DashboardController.cs).
-- Todas son de solo lectura. Se pueden correr tal cual en MySQL Workbench.
-- En la API, los valores fijos van como parámetros:
--   @u  = 15          umbral de ocupado en cm (igual que el LED del cajón en el sketch)
--   @pe = 'Pluma 1'   pluma de entrada
--   @ps = 'Pluma 2'   pluma de salida
--   @d  = inicio del rango del historial (hoy menos N días)

USE estacionamiento;


-- =====================================================================
-- GET /Dashboard/estado  (pestaña "En vivo", se consulta cada 2 s)
-- Son solo 2 consultas, porque la base está en internet y cada una tarda ~250 ms.
-- =====================================================================

-- 1) Estado de cada cajón: última distancia, desde cuándo está ocupado,
--    estado del cartel "Reservado" y reservación activa.
SELECT c.id_cajon, t.nombre AS tipo, t.tarifa_hora,
  -- última distancia medida por el ultrasónico del cajón
  (SELECT u.distancia FROM Ultrasonico u
     WHERE u.id_sensor = c.id_sensor_ultrasonico ORDER BY u.id_lectura DESC LIMIT 1) AS distancia,
  -- cuándo llegó esa lectura (si tiene más de 1 min, el dashboard muestra "Sin señal")
  (SELECT u.fecha_hora FROM Ultrasonico u
     WHERE u.id_sensor = c.id_sensor_ultrasonico ORDER BY u.id_lectura DESC LIMIT 1) AS ultima_lectura,
  -- desde cuándo está ocupado: la primera lectura "ocupado" después de la última lectura "libre"
  (SELECT MIN(u.fecha_hora) FROM Ultrasonico u
     WHERE u.id_sensor = c.id_sensor_ultrasonico AND u.distancia < 15
       AND u.fecha_hora > COALESCE((SELECT MAX(u2.fecha_hora) FROM Ultrasonico u2
                                    WHERE u2.id_sensor = c.id_sensor_ultrasonico AND u2.distancia >= 15),
                                   '1000-01-01')) AS ocupado_desde,
  -- último estado del cartel "Reservado" (solo A1 tiene)
  (SELECT i.estado FROM Indicador_Reserva i
     WHERE i.id_actuador = c.id_actuador_indicador ORDER BY i.id_evento DESC LIMIT 1) AS cartel_estado,
  (SELECT i.fecha_hora FROM Indicador_Reserva i
     WHERE i.id_actuador = c.id_actuador_indicador ORDER BY i.id_evento DESC LIMIT 1) AS cartel_fecha,
  -- reservación activa del cajón: a nombre de quién y a qué hora
  (SELECT CONCAT(us.nombre, ' ', us.apellido) FROM Reservacion r
     JOIN Usuario us ON us.id_usuario = r.id_usuario
     WHERE r.id_cajon = c.id_cajon AND r.estado = 'activa' ORDER BY r.fecha_hora DESC LIMIT 1) AS reserva_nombre,
  (SELECT r.fecha_hora FROM Reservacion r
     WHERE r.id_cajon = c.id_cajon AND r.estado = 'activa' ORDER BY r.fecha_hora DESC LIMIT 1) AS reserva_hora
FROM Cajon c
JOIN Tipo_Cajon t ON t.id_tipo_cajon = c.id_tipo_cajon
ORDER BY c.id_cajon;

-- 2) Lo último de cada aparato, en una sola consulta: plumas, ventilador (bomba),
--    temperatura y sensor de luz. La columna "k" dice de qué aparato es cada fila.
(SELECT 'entrada' AS k, e.estado AS estado, NULL AS valor, e.fecha_hora AS fecha
   FROM Pluma e JOIN Actuador a ON a.id_actuador = e.id_actuador
   WHERE a.tipo_actuador = 'Pluma 1' ORDER BY e.id_evento DESC LIMIT 1)
UNION ALL
(SELECT 'salida', e.estado, NULL, e.fecha_hora
   FROM Pluma e JOIN Actuador a ON a.id_actuador = e.id_actuador
   WHERE a.tipo_actuador = 'Pluma 2' ORDER BY e.id_evento DESC LIMIT 1)
UNION ALL
(SELECT 'ventilador', estado, NULL, fecha_hora FROM Ventilador ORDER BY id_evento DESC LIMIT 1)
UNION ALL
(SELECT 'temperatura', NULL, valor, fecha_hora FROM Temperatura ORDER BY id_lectura DESC LIMIT 1)
UNION ALL
(SELECT 'luz', NULL, valor, fecha_hora FROM Sensor_Luz ORDER BY id_lectura DESC LIMIT 1);

-- Con esos datos la API decide:
--   ocupado      = distancia < 15 cm
--   sin señal    = última lectura con más de 1 min (cajones) o 2 min (bomba)
--   faros        = se prenden si la luz pasa de 1010 y se apagan si baja de 990 (misma regla que el sketch)
--   bomba        = encendida si el último estado del Ventilador es "encendido"


-- =====================================================================
-- GET /Dashboard/historial?dias=60  (pestaña "Historial" y el panel "Hoy", cada 60 s)
-- La API trae las lecturas y arma el resumen por día y por hora (hora de Monterrey).
-- =====================================================================

-- 3) Cajones con su sensor, cartel, tipo y tarifa
SELECT c.id_cajon, c.id_sensor_ultrasonico, c.id_actuador_indicador, t.nombre, t.tarifa_hora
FROM Cajon c JOIN Tipo_Cajon t ON t.id_tipo_cajon = c.id_tipo_cajon
ORDER BY c.id_cajon;

-- 4) Lecturas de los ultrasónicos del periodo.
--    Mientras Registro_Estacionamiento esté vacía, de aquí salen entradas, estancias, ingresos,
--    horas pico y uso por cajón: una racha de lecturas "ocupado" es una estancia
--    (si entre dos lecturas pasan más de 30 min, la estancia se da por terminada).
--    Ingreso de una estancia = minutos / 60 × tarifa_hora del cajón.
SELECT id_sensor, distancia, fecha_hora
FROM Ultrasonico
WHERE fecha_hora >= NOW() - INTERVAL 61 DAY
ORDER BY fecha_hora, id_lectura;

-- 5) Lecturas del sensor de luz (gráfica "Sensor de luz", promedio por hora, valor crudo 0–1024)
SELECT valor, fecha_hora FROM Sensor_Luz WHERE fecha_hora >= NOW() - INTERVAL 60 DAY;

-- 6) Lecturas de temperatura (gráfica "Temperatura", promedio por hora)
SELECT valor, fecha_hora FROM Temperatura WHERE fecha_hora >= NOW() - INTERVAL 60 DAY;

-- 7) Reservaciones del periodo (gráfica "Reservaciones": hechas y canceladas por día)
SELECT estado, fecha_hora FROM Reservacion WHERE fecha_hora >= NOW() - INTERVAL 60 DAY;


-- =====================================================================
-- Nota sobre la hora
-- Ultrasonico, Indicador_Reserva, Pluma, Boton, Reservacion, Temperatura y Ventilador
-- guardan hora de Monterrey; Sensor_Luz guarda UTC (NOW() de Aiven).
-- La API convierte cada tabla a la misma hora antes de comparar (lista TABLAS_HORA_LOCAL).
-- =====================================================================
