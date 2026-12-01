using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using System.Data;
using Microsoft.Extensions.Configuration;
using NodeMCUAPI.Model;

namespace NodeMCUAPI.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class UltrasonicController : ControllerBase
    {
        private readonly string connectionString;
        private readonly ILogger<UltrasonicController> log;

       public UltrasonicController(IConfiguration configuration, ILogger<UltrasonicController> log)
{
    this.log = log;
    connectionString = configuration.GetConnectionString("Estacionamiento") 
        ?? throw new InvalidOperationException("No se encontró 'Estacionamiento' en appsettings.json");
        }

        // GET: Consultar lecturas de la base de datos del compañero
        [HttpGet]
        public IEnumerable<UltrasonicDto> Get()
        {
            IList<UltrasonicDto> ListaUltrasonico = new List<UltrasonicDto>();

            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                // Consulta directa a la tabla Ultrasonico de la nueva BD
                string query = "SELECT id_lectura, id_sensor, distancia, fecha_hora FROM Ultrasonico";
                
                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                {
                    using (MySqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            UltrasonicDto item = new UltrasonicDto
                            {
                                LogId = Convert.ToInt32(reader["id_lectura"]),
                                DeviceId = Convert.ToInt32(reader["id_sensor"]),
                                Distance = Convert.ToSingle(reader["distancia"]),
                                LogDate = Convert.ToDateTime(reader["fecha_hora"])
                            };
                            ListaUltrasonico.Add(item);
                        }
                    }
                }
            }
            return ListaUltrasonico;
        }

        // POST: Insertar lectura enviada por el NodeMCU
        [HttpPost]
        public IActionResult Post([FromBody] UltrasonicDto data)
        {
            if (data == null) return BadRequest();

            // Responde de inmediato y guarda después: la base está en internet y el NodeMCU no debe quedarse esperando
            var ahora = DateTime.Now;
            _ = Task.Run(() =>
            {
                try
                {
                    using var conexion = new MySqlConnection(connectionString);
                    conexion.Open();
                    using var cmd = new MySqlCommand("INSERT INTO Ultrasonico (id_sensor, distancia, fecha_hora) VALUES (@id_sensor, @distancia, @fecha_hora)", conexion);
                    cmd.Parameters.AddWithValue("@id_sensor", data.DeviceId);
                    cmd.Parameters.AddWithValue("@distancia", data.Distance);
                    cmd.Parameters.AddWithValue("@fecha_hora", ahora);
                    cmd.ExecuteNonQuery();
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "No se guardó la lectura {Distancia} del ultrasónico {Sensor}", data.Distance, data.DeviceId);
                }
            });
            return Accepted();
        }
    }
}