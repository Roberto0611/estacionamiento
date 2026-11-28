USE estacionamiento;

-- 1) Registrar la fotorresistencia (una sola vez) y anotar el id que devuelve
INSERT INTO Sensor (tipo_sensor) VALUES ('Fotorresistencia');
SELECT LAST_INSERT_ID() AS id_sensor;

-- 2) Routine para guardar una lectura
DROP PROCEDURE IF EXISTS sp_add_lectura_luz;

DELIMITER $$
CREATE PROCEDURE sp_add_lectura_luz(
    IN p_id_sensor INT,
    IN p_id_evento_luminaria INT,
    IN p_valor DECIMAL(7,2)
)
BEGIN
    INSERT INTO Sensor_Luz (id_sensor, id_evento_luminaria, valor, fecha_hora)
    VALUES (p_id_sensor, p_id_evento_luminaria, p_valor, NOW());
END $$
DELIMITER ;

-- Prueba (usa el id del paso 1; NULL si la lectura no va ligada a un evento)
-- CALL sp_add_lectura_luz(1, NULL, 512.00);
-- SELECT * FROM Sensor_Luz ORDER BY id_lectura DESC LIMIT 5;
