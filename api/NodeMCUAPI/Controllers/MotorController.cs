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
    public class MotorController : ControllerBase
    {
        private readonly string connectionString;

        public MotorController(IConfiguration configuration)
        {
            connectionString = configuration.GetConnectionString("Estacionamiento")
                ?? throw new InvalidOperationException(
                    "No se encontró 'Estacionamiento' en la configuración.");
        }

        // GET /Motor: consulta los eventos guardados en Pluma.
        [HttpGet]
        public IEnumerable<MotorDto> Get()
        {
            var listaMotores = new List<MotorDto>();

            using var conexion = new MySqlConnection(connectionString);
            conexion.Open();

            const string query = @"
                SELECT id_evento, id_actuador, estado, fecha_hora
                FROM Pluma
                ORDER BY id_evento DESC";

            using var cmd = new MySqlCommand(query, conexion);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                listaMotores.Add(new MotorDto
                {
                    IdEvento = Convert.ToInt32(reader["id_evento"]),
                    IdActuador = Convert.ToInt32(reader["id_actuador"]),
                    Estado = Convert.ToString(reader["estado"]) ?? "",
                    FechaHora = Convert.ToDateTime(reader["fecha_hora"])
                });
            }

            return listaMotores;
        }

        // POST /Motor: registra un evento enviado por el NodeMCU.
        [HttpPost]
        public IActionResult Post([FromBody] MotorDto data)
        {
            if (data == null || data.IdActuador <= 0)
                return BadRequest("Envía un idActuador válido.");

            string estado = data.Estado?.Trim() ?? "";

            if (estado.Length == 0 || estado.Length > 20)
                return BadRequest("Estado debe tener entre 1 y 20 caracteres.");

            using var conexion = new MySqlConnection(connectionString);
            conexion.Open();

            const string query = @"
                INSERT INTO Pluma (id_actuador, estado, fecha_hora)
                VALUES (@id_actuador, @estado, @fecha_hora)";

            using var cmd = new MySqlCommand(query, conexion);
            cmd.Parameters.AddWithValue("@id_actuador", data.IdActuador);
            cmd.Parameters.AddWithValue("@estado", estado);
            cmd.Parameters.AddWithValue("@fecha_hora", DateTime.Now);

            try
            {
                cmd.ExecuteNonQuery();
            }
            catch (MySqlException ex) when (ex.Number == 1452)
            {
                return BadRequest("El idActuador no existe en la tabla Actuador.");
            }

            return Ok(new { idEvento = cmd.LastInsertedId });
        }
    }
}