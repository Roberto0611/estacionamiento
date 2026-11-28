using Microsoft.AspNetCore.Mvc;
using NodeMCUAPI.Model;
using MySql.Data.MySqlClient;
using System.Data;

namespace NodeMCUAPI.Controllers
{
    [Route("[controller]")]
    public class LuzController : Controller
    {
        readonly string cs;
        readonly ILogger<LuzController> log;
        public LuzController(IConfiguration config, ILogger<LuzController> log)
        {
            cs = config.GetConnectionString("Estacionamiento")!;
            this.log = log;
        }

        // POST /Luz  body: { "idSensor": 1, "idEventoLuminaria": null, "valor": 512 }
        // Responde de inmediato y guarda después: la base está en internet (Aiven) y tarda,
        // y el NodeMCU no puede quedarse esperando porque deja de controlar el LED.
        [HttpPost]
        public IActionResult Post([FromBody] LecturaLuz lectura)
        {
            if (lectura == null) return BadRequest();
            _ = Task.Run(() =>
            {
                try
                {
                    using var conexion = new MySqlConnection(cs);
                    conexion.Open();
                    using var cmd = new MySqlCommand("sp_add_lectura_luz", conexion);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@p_id_sensor", lectura.idSensor);
                    cmd.Parameters.AddWithValue("@p_id_evento_luminaria", (object?)lectura.idEventoLuminaria ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@p_valor", lectura.valor);
                    cmd.ExecuteNonQuery();
                }
                catch (Exception e)
                {
                    // ponytail: si la base falla, la lectura se pierde (solo queda en el log); agregar reintentos si llega a importar
                    log.LogError(e, "No se guardó la lectura de luz {Valor} del sensor {Sensor}", lectura.valor, lectura.idSensor);
                }
            });
            return Accepted();
        }
    }
}
