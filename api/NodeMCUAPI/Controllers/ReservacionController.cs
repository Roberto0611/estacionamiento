using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;

namespace NodeMCUAPI.Controllers
{
    // Reservaciones de A1 (el único cajón con cartel).
    //   GET  /Reservacion/usuarios        lista para el formulario del dashboard
    //   POST /Reservacion                 { idUsuario, hora: "HH:mm" }
    //   POST /Reservacion/{id}/cancelar   la cancela el dashboard
    //   POST /Reservacion/{id}/cumplida   avisa el NodeMCU: llegó el carro
    //   GET  /Reservacion/cartel?puesto=N el NodeMCU pregunta cómo debe estar el cartel y dice cómo lo tiene
    //   GET  /Reservacion/cartel/estado   el dashboard pregunta cómo lo tiene
    //
    // El cartel no usa Comando: su posición se deduce de Reservacion (abajo = hay una activa). Así nunca se queda
    // al revés: si el NodeMCU estaba apagado al reservar, lo acomoda en cuanto vuelve a preguntar.
    [Route("[controller]")]
    public class ReservacionController : Controller
    {
        public record Pedido(int idUsuario, string hora);

        const int CAJON = 1;   // A1
        const string SQL_ACTIVA = "SELECT id_reservacion FROM Reservacion WHERE id_cajon = @c AND estado = 'activa' ORDER BY fecha_hora DESC LIMIT 1";

        // ponytail: la reservación activa se guarda en memoria para contestarle al NodeMCU en milisegundos.
        // Se relee de la base cada 5 s, por si alguien cambia la tabla a mano.
        static readonly object candado = new();
        static int? activa;                    // null = todavía no se ha leído; 0 = no hay
        static int version;                    // evita que una lectura vieja pise un cambio más nuevo
        static DateTime leida = DateTime.MinValue;
        static bool leyendo;
        static int? puesto;                    // lo último que reportó el NodeMCU: id por el que tiene el cartel abajo, 0 = arriba
        static DateTime visto = DateTime.MinValue;

        readonly string cs;
        readonly ILogger<ReservacionController> log;
        public ReservacionController(IConfiguration config, ILogger<ReservacionController> log)
        {
            cs = config.GetConnectionString("Estacionamiento")!;
            this.log = log;
        }

        static DateTime Ahora() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, DashboardController.Zona);
        static void Fijar(int id) { lock (candado) { activa = id; version++; leida = DateTime.UtcNow; } }

        MySqlConnection Abrir() { var con = new MySqlConnection(cs); con.Open(); return con; }
        static int LeerActiva(MySqlConnection con, MySqlTransaction? tx = null)
        {
            using var cmd = new MySqlCommand(SQL_ACTIVA, con, tx);
            cmd.Parameters.AddWithValue("@c", CAJON);
            return Convert.ToInt32(cmd.ExecuteScalar() ?? 0);
        }

        [HttpGet("usuarios")]
        public IActionResult Usuarios()
        {
            using var con = Abrir();
            using var cmd = new MySqlCommand("SELECT id_usuario, CONCAT(nombre, ' ', apellido) FROM Usuario ORDER BY nombre, apellido", con);
            using var r = cmd.ExecuteReader();
            var lista = new List<object>();
            while (r.Read()) lista.Add(new { id = r.GetInt32(0), nombre = r.GetString(1) });
            return Ok(lista);
        }

        [HttpPost]
        public IActionResult Post([FromBody] Pedido p)
        {
            if (p == null || p.idUsuario <= 0 || !TimeSpan.TryParseExact(p.hora, @"hh\:mm", CultureInfo.InvariantCulture, out var hora))
                return BadRequest("Se espera { idUsuario, hora: \"HH:mm\" }");

            var ahora = Ahora();
            var llegada = ahora.Date + hora;
            if (llegada < ahora.AddMinutes(-1)) llegada = llegada.AddDays(1);   // una hora que ya pasó es de mañana

            try
            {
                using var con = Abrir();
                using var tx = con.BeginTransaction();
                // Bloquea el cajón: dos reservaciones al mismo tiempo se atienden una por una
                using (var cmd = new MySqlCommand("SELECT id_actuador_indicador FROM Cajon WHERE id_cajon = @c FOR UPDATE", con, tx))
                {
                    cmd.Parameters.AddWithValue("@c", CAJON);
                    if (cmd.ExecuteScalar() is null or DBNull) return Conflict("A1 no tiene cartel registrado en la base.");
                }
                if (LeerActiva(con, tx) > 0) return Conflict("A1 ya está reservado.");
                using (var cmd = new MySqlCommand(@"SELECT u.distancia < @u AND u.fecha_hora > @desde FROM Ultrasonico u
                                                    JOIN Cajon c ON c.id_sensor_ultrasonico = u.id_sensor
                                                    WHERE c.id_cajon = @c ORDER BY u.id_lectura DESC LIMIT 1", con, tx))
                {
                    cmd.Parameters.AddWithValue("@u", DashboardController.UMBRAL_CM);
                    cmd.Parameters.AddWithValue("@desde", ahora.AddMinutes(-1));
                    cmd.Parameters.AddWithValue("@c", CAJON);
                    if (Convert.ToInt32(cmd.ExecuteScalar() ?? 0) == 1) return Conflict("A1 está ocupado.");
                }
                int id;
                using (var cmd = new MySqlCommand("INSERT INTO Reservacion (id_usuario, id_cajon, fecha_hora, estado) VALUES (@us, @c, @f, 'activa')", con, tx))
                {
                    cmd.Parameters.AddWithValue("@us", p.idUsuario);
                    cmd.Parameters.AddWithValue("@c", CAJON);
                    cmd.Parameters.AddWithValue("@f", llegada);
                    cmd.ExecuteNonQuery();
                    id = (int)cmd.LastInsertedId;
                }
                tx.Commit();
                Fijar(id);
                return Ok(new { idReservacion = id });
            }
            catch (MySqlException ex) when (ex.Number == 1452) { return BadRequest("Ese usuario no existe."); }
            catch (MySqlException ex)
            {
                log.LogError(ex, "No se guardó la reservación");
                return StatusCode(503, "No se pudo guardar la reservación.");
            }
        }

        [HttpPost("{id:int}/cancelar")]
        public IActionResult Cancelar(int id) => Terminar(id, "cancelada");

        [HttpPost("{id:int}/cumplida")]
        public IActionResult Cumplida(int id) => Terminar(id, "cumplida");

        // Se puede repetir sin problema: si ya no estaba activa, no cambia nada
        IActionResult Terminar(int id, string estado)
        {
            try
            {
                using var con = Abrir();
                using (var cmd = new MySqlCommand("UPDATE Reservacion SET estado = @e WHERE id_reservacion = @id AND id_cajon = @c AND estado = 'activa'", con))
                {
                    cmd.Parameters.AddWithValue("@e", estado);
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.Parameters.AddWithValue("@c", CAJON);
                    cmd.ExecuteNonQuery();
                }
                Fijar(LeerActiva(con));
                return Ok();
            }
            catch (MySqlException ex)
            {
                log.LogError(ex, "No se marcó como {Estado} la reservación {Id}", estado, id);
                return StatusCode(503, "No se pudo guardar el cambio.");
            }
        }

        // Texto plano: id de la reservación activa (cartel abajo) o 0 (cartel arriba).
        // 204 = todavía no se sabe; el NodeMCU deja el cartel como está.
        [HttpGet("cartel")]
        public IActionResult Cartel([FromQuery(Name = "puesto")] int? reportado)
        {
            lock (candado)
            {
                if (reportado != null) { puesto = reportado; visto = DateTime.UtcNow; }
                if (!leyendo && (DateTime.UtcNow - leida).TotalSeconds > 5)
                {
                    leyendo = true;
                    int v = version;
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            using var con = Abrir();
                            int id = LeerActiva(con);
                            lock (candado) if (v == version) activa = id;
                        }
                        catch (Exception ex) { log.LogError(ex, "No se pudo leer la reservación activa"); }
                        finally { lock (candado) { leyendo = false; leida = DateTime.UtcNow; } }
                    });
                }
                return activa is int a ? Content(a.ToString(), "text/plain") : NoContent();
            }
        }

        [HttpGet("cartel/estado")]
        public IActionResult EstadoCartel()
        {
            Response.Headers.CacheControl = "no-store";
            lock (candado)
                return Ok(new { puesto, conectado = (DateTime.UtcNow - visto).TotalSeconds < 5 });
        }
    }
}
