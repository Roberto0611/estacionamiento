using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;

namespace NodeMCUAPI.Controllers
{
    // Órdenes del dashboard a la maqueta (tabla Comando, dashboard/PLAN.md sección 7.3).
    //   POST /Comando                                       el dashboard pide algo
    //   GET  /Comando/pendiente?actuadores=2&actuadores=3   el NodeMCU pregunta si hay algo para él
    //   GET  /Comando/{id}                                  el dashboard pregunta cómo va su orden
    // La confirmación llega con el evento del aparato (POST /Pluma con "comando").
    //
    // ponytail: la última orden de cada aparato vive en memoria, para contestarle al NodeMCU en milisegundos
    // (la base tarda ~250 ms). Si la API se reinicia se olvidan las pendientes, que de todos modos vencen en 10 s.
    // Con más de una copia de la API corriendo, habría que leerlas de la tabla.
    [Route("[controller]")]
    public class ComandoController : Controller
    {
        public record Pedido(int idActuador, string accion);

        class Orden
        {
            public int Id, Actuador;
            public string Accion = "", Estado = "pendiente";
            readonly DateTime creada = DateTime.UtcNow;
            public double Segundos => (DateTime.UtcNow - creada).TotalSeconds;
        }

        const int VENCE_S = 10;        // si en este tiempo el NodeMCU no la recoge, ya no se entrega
        const int CONFIRMA_S = 15;     // si la recogió, tiempo total para que confirme
        static readonly Dictionary<int, string[]> ACCIONES = new() { [2] = new[] { "levantar" }, [3] = new[] { "levantar" } };
        static readonly Dictionary<int, Orden> ultimas = new();   // por actuador
        static readonly object candado = new();

        readonly string cs;
        readonly ILogger<ComandoController> log;
        public ComandoController(IConfiguration config, ILogger<ComandoController> log)
        {
            cs = config.GetConnectionString("Estacionamiento")!;
            this.log = log;
        }

        [HttpPost]
        public IActionResult Post([FromBody] Pedido p)
        {
            if (p?.accion == null || !ACCIONES.TryGetValue(p.idActuador, out var validas) || !validas.Contains(p.accion))
                return BadRequest("Se espera { idActuador: 2|3, accion: \"levantar\" }");

            int id;
            try
            {
                using var con = new MySqlConnection(cs);
                con.Open();
                using var cmd = new MySqlCommand(@"
                    UPDATE Comando SET estado = IF(fecha_creacion < UTC_TIMESTAMP() - INTERVAL 10 SECOND, 'vencido', 'reemplazado')
                      WHERE id_actuador = @a AND estado = 'pendiente';
                    INSERT INTO Comando (id_actuador, accion) VALUES (@a, @x);", con);
                cmd.Parameters.AddWithValue("@a", p.idActuador);
                cmd.Parameters.AddWithValue("@x", p.accion);
                cmd.ExecuteNonQuery();
                id = (int)cmd.LastInsertedId;
            }
            catch (MySqlException ex)
            {
                log.LogError(ex, "No se guardó el comando");
                return StatusCode(503, ex.Number == 1146 ? "Falta crear la tabla Comando (bd/comando.sql)." : "No se pudo guardar la orden.");
            }

            lock (candado)
                if (!ultimas.TryGetValue(p.idActuador, out var otra) || otra.Id < id)
                    ultimas[p.idActuador] = new Orden { Id = id, Actuador = p.idActuador, Accion = p.accion };

            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(CONFIRMA_S + 1));
                try
                {
                    using var con = new MySqlConnection(cs);
                    con.Open();
                    using var cmd = new MySqlCommand("UPDATE Comando SET estado = 'vencido' WHERE id_comando = @c AND estado = 'pendiente'", con);
                    cmd.Parameters.AddWithValue("@c", id);
                    cmd.ExecuteNonQuery();
                }
                catch (Exception ex) { log.LogError(ex, "No se marcó como vencido el comando {Id}", id); }
            });
            return Ok(new { idComando = id });
        }

        // Texto plano "idComando idActuador accion", o 204 si no hay nada. Cada orden se entrega una sola vez:
        // si la respuesta se pierde en el WiFi, la orden vence y nunca se ejecuta dos veces.
        [HttpGet("pendiente")]
        public IActionResult Pendiente([FromQuery] int[] actuadores)
        {
            lock (candado)
                foreach (var a in actuadores)
                    if (ultimas.TryGetValue(a, out var o) && o.Estado == "pendiente" && o.Segundos < VENCE_S)
                    {
                        o.Estado = "entregado";
                        return Content($"{o.Id} {o.Actuador} {o.Accion}", "text/plain");
                    }
            return NoContent();
        }

        [HttpGet("{id:int}")]
        public IActionResult Get(int id)
        {
            Response.Headers.CacheControl = "no-store";
            lock (candado)
            {
                var o = ultimas.Values.FirstOrDefault(x => x.Id == id);
                if (o == null) return NotFound();   // la reemplazó una más nueva o se reinició la API
                var estado = o.Estado == "pendiente" && o.Segundos >= VENCE_S ? "vencido"
                           : o.Estado == "entregado" && o.Segundos >= CONFIRMA_S ? "sin_confirmar" : o.Estado;
                return Ok(new { estado });
            }
        }

        // La llama PlumaController cuando ya guardó el evento
        internal static void Confirmar(int id)
        {
            lock (candado)
                foreach (var o in ultimas.Values)
                    if (o.Id == id) o.Estado = "ejecutado";
        }
    }
}
