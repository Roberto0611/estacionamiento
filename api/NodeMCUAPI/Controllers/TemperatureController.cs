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
    public class TemperatureController : ControllerBase
    {
        private readonly string connectionString;

        public TemperatureController(IConfiguration configuration)
        {
            connectionString = configuration.GetConnectionString("Estacionamiento")
                ?? throw new InvalidOperationException("No se encontró 'Estacionamiento' en appsettings.json");
        }

        [HttpGet]
        public IEnumerable<TemperatureDto> Get()
        {
            IList<TemperatureDto> lista = new List<TemperatureDto>();
            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                string query = "SELECT id_lectura, id_sensor, id_evento_ventilador, valor, fecha_hora FROM Temperatura";
                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                using (MySqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        lista.Add(new TemperatureDto
                        {
                            LogId = Convert.ToInt32(reader["id_lectura"]),
                            DeviceId = Convert.ToInt32(reader["id_sensor"]),
                            IdEventoVentilador = reader["id_evento_ventilador"] == DBNull.Value ? null : Convert.ToInt32(reader["id_evento_ventilador"]),
                            Temp = Convert.ToSingle(reader["valor"]),
                            LogDate = Convert.ToDateTime(reader["fecha_hora"])
                        });
                    }
                }
            }
            return lista;
        }

        [HttpPost]
        public IActionResult Post([FromBody] TemperatureDto data)
        {
            if (data == null) return BadRequest();
            using (MySqlConnection conexion = new MySqlConnection(connectionString))
            {
                conexion.Open();
                int? idEvento = data.IdEventoVentilador;

                // Si el NodeMCU manda el estado del ventilador, se registra un evento solo cuando cambia
                if (data.Ventilador.HasValue)
                {
                    string estadoNuevo = data.Ventilador.Value ? "ENCENDIDO" : "APAGADO";

                    string? estadoAnterior;
                    using (MySqlCommand cmd = new MySqlCommand("SELECT estado FROM Ventilador ORDER BY id_evento DESC LIMIT 1", conexion))
                    {
                        estadoAnterior = cmd.ExecuteScalar() as string;
                    }

                    if (!string.Equals(estadoAnterior, estadoNuevo, StringComparison.OrdinalIgnoreCase))
                    {
                        object? idActuador;
                        using (MySqlCommand cmd = new MySqlCommand("SELECT id_actuador FROM Actuador WHERE tipo_actuador LIKE '%entilador%' LIMIT 1", conexion))
                        {
                            idActuador = cmd.ExecuteScalar();
                        }
                        if (idActuador == null)
                            return BadRequest(new { mensaje = "No existe un actuador tipo Ventilador en la tabla Actuador" });

                        using (MySqlCommand cmd = new MySqlCommand("INSERT INTO Ventilador (id_actuador, estado, fecha_hora) VALUES (@id_actuador, @estado, @fecha_hora)", conexion))
                        {
                            cmd.Parameters.AddWithValue("@id_actuador", idActuador);
                            cmd.Parameters.AddWithValue("@estado", estadoNuevo);
                            cmd.Parameters.AddWithValue("@fecha_hora", DateTime.Now);
                            cmd.ExecuteNonQuery();
                            idEvento = (int)cmd.LastInsertedId;
                        }
                    }
                }

                string query = "INSERT INTO Temperatura (id_sensor, id_evento_ventilador, valor, fecha_hora) VALUES (@id_sensor, @id_evento_ventilador, @valor, @fecha_hora)";
                using (MySqlCommand cmd = new MySqlCommand(query, conexion))
                {
                    cmd.Parameters.AddWithValue("@id_sensor", data.DeviceId);
                    cmd.Parameters.AddWithValue("@id_evento_ventilador", (object?)idEvento ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@valor", data.Temp);
                    cmd.Parameters.AddWithValue("@fecha_hora", DateTime.Now);
                    cmd.ExecuteNonQuery();
                }
            }
            return Ok(new { mensaje = "Temperatura guardada en la BD del equipo" });
        }
    }
}