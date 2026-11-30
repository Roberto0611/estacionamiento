using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;

namespace NodeMCUAPI.Controllers
{
    // POST /Luminaria  body: { "encendida": true, "comando": 12 }
    // El NodeMCU de los faros confirma que ya aplicó una orden del dashboard.
    // Guarda el evento de los dos faros (están conectados juntos) y marca la orden como ejecutada, todo o nada.
    [Route("[controller]")]
    public class LuminariaController : Controller
    {
        public record Evento(bool encendida, int comando);

        readonly string cs;
        readonly ILogger<LuminariaController> log;
        public LuminariaController(IConfiguration config, ILogger<LuminariaController> log)
        {
            cs = config.GetConnectionString("Estacionamiento")!;
            this.log = log;
        }

        [HttpPost]
        public IActionResult Post([FromBody] Evento e)
        {
            if (e == null || e.comando <= 0) return BadRequest("Se espera { encendida: true|false, comando: id }");

            var ahora = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, DashboardController.Zona);   // hora de Monterrey, como Pluma
            ComandoController.Confirmar(e.comando);
            _ = Task.Run(() =>
            {
                try
                {
                    using var con = new MySqlConnection(cs);
                    con.Open();
                    using var tx = con.BeginTransaction();
                    int filas;
                    // Si el NodeMCU repite la confirmación (no le llegó la respuesta), la segunda vez no cambia nada
                    using (var cmd = new MySqlCommand(@"UPDATE Comando SET estado = 'ejecutado', fecha_ejecucion = UTC_TIMESTAMP()
                                                        WHERE id_comando = @c AND id_actuador = @a AND estado <> 'ejecutado'", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@c", e.comando);
                        cmd.Parameters.AddWithValue("@a", ComandoController.FAROS);
                        filas = cmd.ExecuteNonQuery();
                    }
                    if (filas > 0)
                    {
                        using var cmd = new MySqlCommand(@"INSERT INTO Luminaria (id_actuador, estado, fecha_hora)
                                                           SELECT id_actuador, @e, @f FROM Actuador WHERE id_actuador IN (@a, @b)", con, tx);
                        cmd.Parameters.AddWithValue("@e", e.encendida ? "encendida" : "apagada");
                        cmd.Parameters.AddWithValue("@f", ahora);
                        cmd.Parameters.AddWithValue("@a", ComandoController.FAROS);
                        cmd.Parameters.AddWithValue("@b", ComandoController.FARO_DERECHO);
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "No se guardó la confirmación de los faros (comando {Comando})", e.comando);
                }
            });
            return Accepted();
        }
    }
}
