using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using NodeMCUAPI.Model;

namespace NodeMCUAPI.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class BotonController : ControllerBase
    {
        private readonly string connectionString;

        public BotonController(IConfiguration configuration)
        {
            connectionString = configuration.GetConnectionString("Estacionamiento")
                ?? throw new InvalidOperationException(
                    "No se encontró 'Estacionamiento' en la configuración.");
        }

        // GET /Boton: consultar las lecturas registradas.
        [HttpGet]
        public IEnumerable<BotonDto> Get()
        {
            var listaBotones = new List<BotonDto>();

            using var conexion = new MySqlConnection(connectionString);
            conexion.Open();

            const string query = @"
                SELECT id_lectura, id_sensor, id_evento_pluma, fecha_hora
                FROM Boton
                ORDER BY id_lectura DESC";

            using var cmd = new MySqlCommand(query, conexion);
            using var reader = cmd.ExecuteReader();

            int columnaEvento = reader.GetOrdinal("id_evento_pluma");

            while (reader.Read())
            {
                listaBotones.Add(new BotonDto
                {
                    IdLectura = Convert.ToInt32(reader["id_lectura"]),
                    IdSensor = Convert.ToInt32(reader["id_sensor"]),
                    IdEventoPluma = reader.IsDBNull(columnaEvento)
                        ? null
                        : reader.GetInt32(columnaEvento),
                    FechaHora = Convert.ToDateTime(reader["fecha_hora"])
                });
            }

            return listaBotones;
        }

        // POST /Boton: guardar una pulsación del NodeMCU.
        [HttpPost]
        public IActionResult Post([FromBody] BotonDto data)
        {
            if (data == null || data.IdSensor <= 0)
                return BadRequest("Envía un idSensor válido.");

            if (data.IdEventoPluma.HasValue && data.IdEventoPluma.Value <= 0)
                return BadRequest("idEventoPluma debe ser positivo o null.");

            using var conexion = new MySqlConnection(connectionString);
            conexion.Open();

            const string query = @"
                INSERT INTO Boton (id_sensor, id_evento_pluma, fecha_hora)
                VALUES (@id_sensor, @id_evento_pluma, @fecha_hora)";

            using var cmd = new MySqlCommand(query, conexion);
            cmd.Parameters.AddWithValue("@id_sensor", data.IdSensor);
            cmd.Parameters.Add("@id_evento_pluma", MySqlDbType.Int32).Value =
                (object?)data.IdEventoPluma ?? DBNull.Value;
            cmd.Parameters.AddWithValue("@fecha_hora", DateTime.Now);

            try
            {
                cmd.ExecuteNonQuery();
            }
            catch (MySqlException ex) when (ex.Number == 1452)
            {
                return BadRequest(
                    "Revisa que idSensor exista en Sensor y que idEventoPluma, si se envía, exista en Pluma.");
            }

            return Ok(new { idLectura = cmd.LastInsertedId });
        }
    }
}