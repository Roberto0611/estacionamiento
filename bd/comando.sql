-- Tabla Comando: las órdenes que el dashboard le manda a la maqueta (dashboard/PLAN.md, sección 7.3).
-- Solo agrega una tabla; no cambia ni borra nada de lo que ya existe. Se corre una vez.
--
-- Pluma, Luminaria e Indicador_Reserva guardan lo que PASÓ. Comando guarda lo que se PIDIÓ.

USE estacionamiento;

CREATE TABLE IF NOT EXISTS Comando (
 id_comando      INT AUTO_INCREMENT PRIMARY KEY,
 id_actuador     INT         NOT NULL,           -- Ordena: a qué aparato va (2 y 3 = plumas)
 id_usuario      INT,                            -- Pide: quién lo pidió (NULL mientras no haya inicio de sesión)
 accion          VARCHAR(20) NOT NULL,           -- Pluma: 'levantar', 'bajar'
 estado          ENUM('pendiente', 'ejecutado', 'vencido', 'reemplazado') NOT NULL DEFAULT 'pendiente',
 fecha_creacion  DATETIME    NOT NULL DEFAULT (UTC_TIMESTAMP()),  -- hora UTC
 fecha_ejecucion DATETIME,                       -- hora UTC en que la maqueta confirmó (NULL si no ha confirmado)
 FOREIGN KEY (id_actuador) REFERENCES Actuador(id_actuador),
 FOREIGN KEY (id_usuario)  REFERENCES Usuario(id_usuario)
);

-- Para comprobar que quedó (debe mostrar 7 columnas):
DESCRIBE Comando;
