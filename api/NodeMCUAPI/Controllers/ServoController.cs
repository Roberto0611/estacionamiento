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
    public class ServoController : ControllerBase
    {
        private readonly string connectionString;

        public ServoController(IConfiguration configuration)
        {
            connectionString = configuration.GetConnectionString("Estacionamiento") 
                ?? throw new InvalidOperationException("No se encontró 'Estacionamiento' en appsettings.json");
        }

        // GET: Consultar lecturas del servo/indicador de reserva
        [HttpGet]
        public IEnumerable<ServoDto> Get()
        {
            IList<ServoDto> ListaServo = new List<ServoDto>();

            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                // Consulta directa a la tabla Indicador_Reserva
                string query = "SELECT id_evento, id_actuador, id_reservacion, estado, fecha_hora FROM Indicador_Reserva ORDER BY fecha_hora DESC";
                
                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                {
                    using (MySqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            ServoDto item = new ServoDto
                            {
                                LogId = Convert.ToInt32(reader["id_evento"]),
                                IdActuador = Convert.ToInt32(reader["id_actuador"]),
                                IdReservacion = reader["id_reservacion"] != DBNull.Value ? Convert.ToInt32(reader["id_reservacion"]) : 0,
                                Estado = reader["estado"].ToString() ?? "",
                                LogDate = Convert.ToDateTime(reader["fecha_hora"])
                            };
                            ListaServo.Add(item);
                        }
                    }
                }
            }
            return ListaServo;
        }

        // POST: Insertar movimiento del servo enviado por el NodeMCU
        [HttpPost]
        public IActionResult Post([FromBody] ServoDto data)
        {
            if (data == null) return BadRequest();

            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                // Inserción directa en Indicador_Reserva
                string query = "INSERT INTO Indicador_Reserva (id_actuador, id_reservacion, estado, fecha_hora) VALUES (@id_actuador, @id_reservacion, @estado, @fecha_hora)";

                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                {
                    cmd.Parameters.AddWithValue("@id_actuador", data.IdActuador);
                    
                    // Si el NodeMCU no sabe el id_reservacion y manda 0, insertamos NULL en la base de datos
                    if(data.IdReservacion == 0)
                        cmd.Parameters.AddWithValue("@id_reservacion", DBNull.Value);
                    else
                        cmd.Parameters.AddWithValue("@id_reservacion", data.IdReservacion);

                    cmd.Parameters.AddWithValue("@estado", data.Estado);
                    cmd.Parameters.AddWithValue("@fecha_hora", DateTime.Now);

                    cmd.ExecuteNonQuery();
                }
            }
            return Ok(new { mensaje = "Movimiento de servo guardado en la BD" });
        }
    }
}