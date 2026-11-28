using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using Microsoft.Extensions.Configuration;
using NodeMCUAPI.Model;

namespace NodeMCUAPI.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class VentiladorController : ControllerBase
    {
        private readonly string connectionString;

        public VentiladorController(IConfiguration configuration)
        {
            connectionString = configuration.GetConnectionString("Estacionamiento")
                ?? throw new InvalidOperationException("No se encontró 'Estacionamiento' en appsettings.json");
        }

        [HttpGet]
        public IEnumerable<VentiladorDto> Get()
        {
            IList<VentiladorDto> lista = new List<VentiladorDto>();
            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                string query = "SELECT id_evento, id_actuador, estado, fecha_hora FROM Ventilador";
                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                using (MySqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        lista.Add(new VentiladorDto
                        {
                            IdEvento = Convert.ToInt32(reader["id_evento"]),
                            IdActuador = Convert.ToInt32(reader["id_actuador"]),
                            Estado = reader["estado"].ToString() ?? "",
                            FechaHora = Convert.ToDateTime(reader["fecha_hora"])
                        });
                    }
                }
            }
            return lista;
        }

        [HttpPost]
        public IActionResult Post([FromBody] VentiladorDto data)
        {
            if (data == null) return BadRequest();
            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                string query = "INSERT INTO Ventilador (id_actuador, estado, fecha_hora) VALUES (@id_actuador, @estado, @fecha_hora)";
                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                {
                    cmd.Parameters.AddWithValue("@id_actuador", data.IdActuador);
                    cmd.Parameters.AddWithValue("@estado", data.Estado);
                    cmd.Parameters.AddWithValue("@fecha_hora", DateTime.Now);
                    cmd.ExecuteNonQuery();
                }
            }
            return Ok(new { mensaje = "Evento de ventilador guardado en la BD del equipo" });
        }
    }
}