using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;

namespace NodeMCUAPI.Controllers
{
    // POST /Pluma  body: { "pluma": 1, "estado": "ARRIBA", "boton": 1 }
    //   pluma: 1 o 2 (Actuador "Pluma 1" / "Pluma 2"); estado: ARRIBA o ABAJO;
    //   comando (opcional): id de la orden del dashboard que se cumplió; se marca como ejecutada.
    //   boton: 1 o 2 si el movimiento lo pidió un botón (se guarda en Boton ligado al evento), o null.
    // Responde de inmediato y guarda después, para no frenar al NodeMCU (la base está en internet).
    [Route("[controller]")]
    public class PlumaController : Controller
    {
        public record EventoPluma(int pluma, string estado, int? boton, int? comando = null);

        readonly string cs;
        readonly ILogger<PlumaController> log;
        public PlumaController(IConfiguration config, ILogger<PlumaController> log)
        {
            cs = config.GetConnectionString("Estacionamiento")!;
            this.log = log;
        }

        [HttpPost]
        public IActionResult Post([FromBody] EventoPluma e)
        {
            var estado = e?.estado?.Trim().ToUpperInvariant();
            if (e == null || e.pluma is < 1 or > 2 || estado is not ("ARRIBA" or "ABAJO") || e.boton is < 1 or > 2)
                return BadRequest("Se espera { pluma: 1|2, estado: ARRIBA|ABAJO, boton: 1|2|null }");

            // Estas tablas guardan hora de Monterrey (igual que los datos que ya tenían)
            var ahora = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, DashboardController.Zona);
            _ = Task.Run(() =>
            {
                try
                {
                    using var con = new MySqlConnection(cs);
                    con.Open();
                    // Todo o nada: el evento, el botón y la confirmación de la orden se guardan juntos
                    using var tx = con.BeginTransaction();
                    using (var cmd = new MySqlCommand(@"INSERT INTO Pluma (id_actuador, estado, fecha_hora)
                                                        SELECT id_actuador, @e, @f FROM Actuador WHERE tipo_actuador = @a", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@e", estado);
                        cmd.Parameters.AddWithValue("@f", ahora);
                        cmd.Parameters.AddWithValue("@a", $"Pluma {e.pluma}");
                        if (cmd.ExecuteNonQuery() == 0) { log.LogWarning("No existe el actuador \"Pluma {N}\"", e.pluma); return; }
                    }
                    if (e.boton != null)
                    {
                        using var cmd = new MySqlCommand(@"INSERT INTO Boton (id_sensor, id_evento_pluma, fecha_hora)
                                                           SELECT id_sensor, LAST_INSERT_ID(), @f FROM Sensor WHERE tipo_sensor = @s", con, tx);
                        cmd.Parameters.AddWithValue("@f", ahora);
                        cmd.Parameters.AddWithValue("@s", $"Boton {e.boton}");
                        cmd.ExecuteNonQuery();
                    }
                    if (e.comando != null)
                    {
                        using var cmd = new MySqlCommand(@"UPDATE Comando c JOIN Actuador a ON a.id_actuador = c.id_actuador
                                                           SET c.estado = 'ejecutado', c.fecha_ejecucion = UTC_TIMESTAMP()
                                                           WHERE c.id_comando = @c AND a.tipo_actuador = @a", con, tx);
                        cmd.Parameters.AddWithValue("@c", e.comando);
                        cmd.Parameters.AddWithValue("@a", $"Pluma {e.pluma}");
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                    if (e.comando != null) ComandoController.Confirmar(e.comando.Value);
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "No se guardó el evento de la pluma {Pluma} ({Estado})", e.pluma, estado);
                }
            });
            return Accepted();
        }
    }
}
