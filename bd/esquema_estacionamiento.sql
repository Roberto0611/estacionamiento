-- RETO Estacionamiento - Base de datos (MySQL)
-- Copia de referencia del esquema que ya está creado en el servidor. No volver a ejecutar:
-- el DROP DATABASE de abajo borraría todos los datos.

DROP DATABASE IF EXISTS estacionamiento;
CREATE DATABASE estacionamiento;
USE estacionamiento;


-- ===================== Dispositivos =====================


CREATE TABLE Sensor (
 id_sensor   INT AUTO_INCREMENT PRIMARY KEY,
 tipo_sensor VARCHAR(30) NOT NULL   -- 'Temperatura', 'Luz', 'Boton', 'Ultrasonico'
);


CREATE TABLE Actuador (
 id_actuador   INT AUTO_INCREMENT PRIMARY KEY,
 tipo_actuador VARCHAR(30) NOT NULL -- 'Ventilador', 'Luminaria', 'Pluma', 'LED', 'Indicador_Reserva'
);


-- ===================== Usuarios =====================


CREATE TABLE Usuario (
 id_usuario INT AUTO_INCREMENT PRIMARY KEY,
 nombre     VARCHAR(50)  NOT NULL,
 apellido   VARCHAR(50)  NOT NULL,
 correo     VARCHAR(100) NOT NULL UNIQUE,
 contrasena VARCHAR(255) NOT NULL
);


-- Atributo multivaluado "telefono"
CREATE TABLE Telefono_Usuario (
 id_usuario INT         NOT NULL,
 telefono   VARCHAR(15) NOT NULL,
 PRIMARY KEY (id_usuario, telefono),
 FOREIGN KEY (id_usuario) REFERENCES Usuario(id_usuario)
);


-- ===================== Estacionamiento =====================


CREATE TABLE Tipo_Cajon (
 id_tipo_cajon INT AUTO_INCREMENT PRIMARY KEY,
 nombre        VARCHAR(30)  NOT NULL,
 tarifa_hora   DECIMAL(8,2) NOT NULL
);


CREATE TABLE Cajon (
 id_cajon              INT AUTO_INCREMENT PRIMARY KEY,
 id_tipo_cajon         INT NOT NULL,          -- Pertenece
 id_actuador_led       INT NOT NULL UNIQUE,   -- Indica
 id_actuador_indicador INT UNIQUE,            -- Señaliza (opcional)
 id_sensor_ultrasonico INT NOT NULL UNIQUE,   -- Monitorea
 FOREIGN KEY (id_tipo_cajon)         REFERENCES Tipo_Cajon(id_tipo_cajon),
 FOREIGN KEY (id_actuador_led)       REFERENCES Actuador(id_actuador),
 FOREIGN KEY (id_actuador_indicador) REFERENCES Actuador(id_actuador),
 FOREIGN KEY (id_sensor_ultrasonico) REFERENCES Sensor(id_sensor)
);


CREATE TABLE Reservacion (
 id_reservacion INT AUTO_INCREMENT PRIMARY KEY,
 id_usuario     INT         NOT NULL,           -- Hace
 id_cajon       INT         NOT NULL,           -- Aparta
 fecha_hora     DATETIME    NOT NULL,
 estado         VARCHAR(20) NOT NULL DEFAULT 'activa',  -- 'activa', 'cumplida', 'cancelada'
 FOREIGN KEY (id_usuario) REFERENCES Usuario(id_usuario),
 FOREIGN KEY (id_cajon)   REFERENCES Cajon(id_cajon)
);


CREATE TABLE Registro_Estacionamiento (
 id_registro     INT AUTO_INCREMENT PRIMARY KEY,
 id_usuario      INT          NOT NULL,         -- Realiza
 id_cajon        INT          NOT NULL,         -- Ocurre en
 hora_entrada    DATETIME     NOT NULL,
 hora_salida     DATETIME,                      -- NULL mientras siga estacionado
 tarifa_aplicada DECIMAL(8,2) NOT NULL,
 FOREIGN KEY (id_usuario) REFERENCES Usuario(id_usuario),
 FOREIGN KEY (id_cajon)   REFERENCES Cajon(id_cajon)
);


-- ===================== Eventos de actuadores =====================


CREATE TABLE Ventilador (
 id_evento   INT AUTO_INCREMENT PRIMARY KEY,
 id_actuador INT         NOT NULL,              -- Controla
 estado      VARCHAR(20) NOT NULL,              -- 'encendido', 'apagado'
 fecha_hora  DATETIME    NOT NULL,
 FOREIGN KEY (id_actuador) REFERENCES Actuador(id_actuador)
);


CREATE TABLE Luminaria (
 id_evento   INT AUTO_INCREMENT PRIMARY KEY,
 id_actuador INT         NOT NULL,              -- Controla
 estado      VARCHAR(20) NOT NULL,              -- 'encendida', 'apagada'
 fecha_hora  DATETIME    NOT NULL,
 FOREIGN KEY (id_actuador) REFERENCES Actuador(id_actuador)
);


CREATE TABLE Pluma (
 id_evento   INT AUTO_INCREMENT PRIMARY KEY,
 id_actuador INT         NOT NULL,              -- Controla
 estado      VARCHAR(20) NOT NULL,              -- 'arriba', 'abajo'
 fecha_hora  DATETIME    NOT NULL,
 FOREIGN KEY (id_actuador) REFERENCES Actuador(id_actuador)
);


CREATE TABLE Luz_Indicadora (
 id_evento   INT AUTO_INCREMENT PRIMARY KEY,
 id_actuador INT         NOT NULL,              -- Controla
 estado      VARCHAR(20) NOT NULL,              -- 'libre', 'ocupado', 'reservado'
 fecha_hora  DATETIME    NOT NULL,
 FOREIGN KEY (id_actuador) REFERENCES Actuador(id_actuador)
);


CREATE TABLE Indicador_Reserva (
 id_evento      INT AUTO_INCREMENT PRIMARY KEY,
 id_actuador    INT         NOT NULL,           -- Controla
 id_reservacion INT,                            -- Coloca (opcional)
 estado         VARCHAR(20) NOT NULL,           -- 'visible', 'oculto'
 fecha_hora     DATETIME    NOT NULL,
 FOREIGN KEY (id_actuador)    REFERENCES Actuador(id_actuador),
 FOREIGN KEY (id_reservacion) REFERENCES Reservacion(id_reservacion)
);


-- ===================== Lecturas de sensores =====================


CREATE TABLE Temperatura (
 id_lectura           INT AUTO_INCREMENT PRIMARY KEY,
 id_sensor            INT          NOT NULL,    -- Registra
 id_evento_ventilador INT,                      -- Actúa (opcional)
 valor                DECIMAL(5,2) NOT NULL,
 fecha_hora           DATETIME     NOT NULL,
 FOREIGN KEY (id_sensor)            REFERENCES Sensor(id_sensor),
 FOREIGN KEY (id_evento_ventilador) REFERENCES Ventilador(id_evento)
);


CREATE TABLE Sensor_Luz (
 id_lectura          INT AUTO_INCREMENT PRIMARY KEY,
 id_sensor           INT          NOT NULL,     -- Registra
 id_evento_luminaria INT,                       -- Enciende (opcional)
 valor               DECIMAL(7,2) NOT NULL,
 fecha_hora          DATETIME     NOT NULL,
 FOREIGN KEY (id_sensor)           REFERENCES Sensor(id_sensor),
 FOREIGN KEY (id_evento_luminaria) REFERENCES Luminaria(id_evento)
);


CREATE TABLE Boton (
 id_lectura      INT AUTO_INCREMENT PRIMARY KEY,
 id_sensor       INT      NOT NULL,             -- Registra
 id_evento_pluma INT,                           -- Levanta (opcional)
 fecha_hora      DATETIME NOT NULL,
 FOREIGN KEY (id_sensor)       REFERENCES Sensor(id_sensor),
 FOREIGN KEY (id_evento_pluma) REFERENCES Pluma(id_evento)
);


CREATE TABLE Ultrasonico (
 id_lectura               INT AUTO_INCREMENT PRIMARY KEY,
 id_sensor                INT          NOT NULL, -- Registra
 id_evento_luz_indicadora INT,                   -- Cambia (opcional)
 id_evento_indicador      INT,                   -- Retira (opcional)
 distancia                DECIMAL(6,2) NOT NULL,
 fecha_hora               DATETIME     NOT NULL,
 FOREIGN KEY (id_sensor)                REFERENCES Sensor(id_sensor),
 FOREIGN KEY (id_evento_luz_indicadora) REFERENCES Luz_Indicadora(id_evento),
 FOREIGN KEY (id_evento_indicador)      REFERENCES Indicador_Reserva(id_evento)
);


-- ===================== Vistas (atributos derivados) =====================


-- ocupado: según la última lectura del ultrasónico del cajón (umbral de ejemplo: 10 cm)
CREATE VIEW vista_cajon AS
SELECT c.id_cajon,
      u.distancia AS ultima_distancia,
      (u.distancia < 10) AS ocupado
FROM Cajon c
LEFT JOIN Ultrasonico u
 ON u.id_lectura = (SELECT MAX(id_lectura)
                    FROM Ultrasonico
                    WHERE id_sensor = c.id_sensor_ultrasonico);


-- tiempo y costo: costo = tiempo (en horas) × tarifa_aplicada
CREATE VIEW vista_registro AS
SELECT id_registro,
      id_usuario,
      id_cajon,
      hora_entrada,
      hora_salida,
      TIMESTAMPDIFF(MINUTE, hora_entrada, hora_salida) AS tiempo_minutos,
      ROUND(TIMESTAMPDIFF(MINUTE, hora_entrada, hora_salida) / 60 * tarifa_aplicada, 2) AS costo
FROM Registro_Estacionamiento;
