using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;

namespace NodeMCUAPI.Controllers
{
    // Datos para el dashboard (solo lectura). No cambia nada en la base.
    [Route("[controller]")]
    public class DashboardController : Controller
    {
        // Menos de esto = hay carro
        internal const double UMBRAL_CM = 7;   // igual que UMBRAL_CM en sketches/ultrasonicos_a1_a2
        // Qué pluma es cuál (Actuador.tipo_actuador). Cambiar aquí si el equipo dice lo contrario.
        const string PLUMA_ENTRADA = "Pluma 1";
        const string PLUMA_SALIDA = "Pluma 2";
        // Si entre dos lecturas de un carro estacionado pasan más de esto, se da la estancia por terminada
        static readonly TimeSpan HUECO_MAX = TimeSpan.FromMinutes(30);

        // La base guarda con NOW() de Aiven, que es hora UTC. Para agrupar por día y hora se pasa a hora de México.
        internal static readonly TimeZoneInfo Zona = BuscarZona();   // también la usa PlumaController
        static TimeZoneInfo BuscarZona()
        {
            foreach (var id in new[] { "America/Mexico_City", "Central Standard Time (Mexico)" })
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
            return TimeZoneInfo.CreateCustomTimeZone("UTC-6", TimeSpan.FromHours(-6), "UTC-6", "UTC-6");
        }
        static DateTime ALocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zona);
        static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("o");

        // Cada quien guarda la hora distinto: unos con NOW() de MySQL (Aiven = hora UTC) y otros con la hora
        // de su computadora (Monterrey). Estas tablas traen hora de Monterrey; las demás, UTC.
        // Si un equipo cambia cómo guarda la hora, se ajusta solo esta lista.
        static readonly HashSet<string> TABLAS_HORA_LOCAL = new(StringComparer.OrdinalIgnoreCase)
            { "Ultrasonico", "Indicador_Reserva", "Pluma", "Boton", "Reservacion", "Temperatura", "Ventilador" };
        static bool EsLocal(string tabla) => TABLAS_HORA_LOCAL.Contains(tabla);
        static DateTime AUtc(DateTime t, string tabla) =>
            EsLocal(tabla) ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(t, DateTimeKind.Unspecified), Zona) : t;
        static DateTime ALocalDe(DateTime t, string tabla) => EsLocal(tabla) ? t : ALocal(t);
        static string IsoDe(DateTime t, string tabla) => Iso(AUtc(t, tabla));
        // Inicio de un rango (en hora de Monterrey) expresado como lo guarda cada tabla, para el WHERE
        static DateTime DesdeEn(string tabla, DateTime inicioLocal) => EsLocal(tabla) ? inicioLocal : TimeZoneInfo.ConvertTimeToUtc(inicioLocal, Zona);

        readonly string cs;
        public DashboardController(IConfiguration config) { cs = config.GetConnectionString("Estacionamiento")!; }

        List<object?[]> Leer(string sql, params (string, object)[] p)
        {
            using var con = new MySqlConnection(cs);
            con.Open();
            using var cmd = new MySqlCommand(sql, con);
            foreach (var (k, v) in p) cmd.Parameters.AddWithValue(k, v);
            using var r = cmd.ExecuteReader();
            var filas = new List<object?[]>();
            while (r.Read())
            {
                var f = new object?[r.FieldCount];
                for (int i = 0; i < r.FieldCount; i++) f[i] = r.IsDBNull(i) ? null : r.GetValue(i);
                filas.Add(f);
            }
            return filas;
        }

        record CajonInfo(int Id, int Sensor, int? Indicador, string Tipo, double Tarifa);
        List<CajonInfo> Cajones() => Leer(@"SELECT c.id_cajon, c.id_sensor_ultrasonico, c.id_actuador_indicador, t.nombre, t.tarifa_hora
                                            FROM Cajon c JOIN Tipo_Cajon t ON t.id_tipo_cajon = c.id_tipo_cajon ORDER BY c.id_cajon")
            .Select(f => new CajonInfo(Convert.ToInt32(f[0]), Convert.ToInt32(f[1]), f[2] == null ? null : Convert.ToInt32(f[2]), (string)f[3]!, Convert.ToDouble(f[4])))
            .ToList();

        // GET /Dashboard/estado → lo que se ve "en vivo".
        // Solo 2 consultas: la base está en internet y cada consulta tarda ~250 ms, así que se pide todo junto.
        [HttpGet("estado")]
        public IActionResult Estado()
        {
            // 1) Cada cajón con su última lectura, desde cuándo está ocupado, su cartel y su reservación
            var cajones = Leer(@"
                SELECT c.id_cajon, t.nombre, t.tarifa_hora,
                  (SELECT u.distancia FROM Ultrasonico u WHERE u.id_sensor = c.id_sensor_ultrasonico ORDER BY u.id_lectura DESC LIMIT 1),
                  (SELECT u.fecha_hora FROM Ultrasonico u WHERE u.id_sensor = c.id_sensor_ultrasonico ORDER BY u.id_lectura DESC LIMIT 1),
                  -- desde cuándo está ocupado: primera lectura ocupada después de la última libre (lib se calcula una sola vez)
                  (SELECT MIN(u.fecha_hora) FROM Ultrasonico u WHERE u.id_sensor = c.id_sensor_ultrasonico AND u.distancia < @u
                     AND u.fecha_hora > COALESCE(lib.ultima, '1000-01-01')),
                  (SELECT i.estado FROM Indicador_Reserva i WHERE i.id_actuador = c.id_actuador_indicador ORDER BY i.id_evento DESC LIMIT 1),
                  (SELECT i.fecha_hora FROM Indicador_Reserva i WHERE i.id_actuador = c.id_actuador_indicador ORDER BY i.id_evento DESC LIMIT 1),
                  (SELECT CONCAT(us.nombre, ' ', us.apellido) FROM Reservacion r JOIN Usuario us ON us.id_usuario = r.id_usuario
                     WHERE r.id_cajon = c.id_cajon AND r.estado = 'activa' ORDER BY r.fecha_hora DESC LIMIT 1),
                  (SELECT r.fecha_hora FROM Reservacion r WHERE r.id_cajon = c.id_cajon AND r.estado = 'activa' ORDER BY r.fecha_hora DESC LIMIT 1),
                  (SELECT r.id_reservacion FROM Reservacion r WHERE r.id_cajon = c.id_cajon AND r.estado = 'activa' ORDER BY r.fecha_hora DESC LIMIT 1)
                FROM Cajon c JOIN Tipo_Cajon t ON t.id_tipo_cajon = c.id_tipo_cajon
                LEFT JOIN (SELECT id_sensor, MAX(fecha_hora) AS ultima FROM Ultrasonico WHERE distancia >= @u GROUP BY id_sensor) lib
                  ON lib.id_sensor = c.id_sensor_ultrasonico
                ORDER BY c.id_cajon", ("@u", UMBRAL_CM))
                .Select(f =>
                {
                    double? dist = f[3] == null ? null : Convert.ToDouble(f[3]);
                    bool ocupado = dist < UMBRAL_CM;
                    return new
                    {
                        id = Convert.ToInt32(f[0]), tipo = (string)f[1]!, tarifa = Convert.ToDouble(f[2]),
                        distancia = dist,
                        ultimaLectura = f[4] == null ? null : IsoDe((DateTime)f[4]!, "Ultrasonico"),
                        ocupado,
                        desde = ocupado && f[5] != null ? IsoDe((DateTime)f[5]!, "Ultrasonico") : null,
                        cartel = f[6] == null ? null : new { estado = ((string)f[6]!).ToLowerInvariant(), fecha = IsoDe((DateTime)f[7]!, "Indicador_Reserva") },
                        reserva = f[8] == null ? null : new { id = Convert.ToInt32(f[10]), nombre = (string)f[8]!, hora = ALocalDe((DateTime)f[9]!, "Reservacion").ToString("HH:mm") },
                    };
                }).ToList();

            // 2) Lo último de plumas, ventilador, temperatura y luz, en una sola consulta
            var ultimos = Leer(@"
                (SELECT 'entrada' AS k, e.estado AS s, NULL AS v, e.fecha_hora AS f FROM Pluma e JOIN Actuador a ON a.id_actuador = e.id_actuador
                   WHERE a.tipo_actuador = @pe ORDER BY e.id_evento DESC LIMIT 1)
                UNION ALL
                (SELECT 'salida', e.estado, NULL, e.fecha_hora FROM Pluma e JOIN Actuador a ON a.id_actuador = e.id_actuador
                   WHERE a.tipo_actuador = @ps ORDER BY e.id_evento DESC LIMIT 1)
                UNION ALL (SELECT 'ventilador', estado, NULL, fecha_hora FROM Ventilador ORDER BY id_evento DESC LIMIT 1)
                UNION ALL (SELECT 'temperatura', NULL, valor, fecha_hora FROM Temperatura ORDER BY id_lectura DESC LIMIT 1)
                UNION ALL (SELECT 'luz', NULL, valor, fecha_hora FROM Sensor_Luz ORDER BY id_lectura DESC LIMIT 1)
                UNION ALL (SELECT 'faros', (" + ComandoController.SQL_MODO + @"), NULL, UTC_TIMESTAMP())",
                ("@pe", PLUMA_ENTRADA), ("@ps", PLUMA_SALIDA))
                .ToDictionary(f => (string)f[0]!, f => f);
            var tablaDe = new Dictionary<string, string> { ["entrada"] = "Pluma", ["salida"] = "Pluma", ["ventilador"] = "Ventilador", ["temperatura"] = "Temperatura", ["luz"] = "Sensor_Luz" };
            object? Evento(string k) => ultimos.TryGetValue(k, out var f)
                ? new { estado = ((string)f[1]!).ToLowerInvariant(), fecha = IsoDe((DateTime)f[3]!, tablaDe[k]) } : null;
            object? Lectura(string k) => ultimos.TryGetValue(k, out var f)
                ? new { valor = Convert.ToDouble(f[2]), fecha = IsoDe((DateTime)f[3]!, tablaDe[k]) } : null;

            return Ok(new
            {
                ahora = Iso(DateTime.UtcNow),
                cajones,
                plumas = new { entrada = Evento("entrada"), salida = Evento("salida") },
                ventilador = Evento("ventilador"),
                temperatura = Lectura("temperatura"),
                luz = Lectura("luz"),
                modoFaros = ultimos["faros"][1] as string ?? "automatico",
            });
        }

        class Dia
        {
            public int Entradas; public double Ingresos; public List<double> Estancias = new();
            public double[] HorasMin = new double[16];          // 7:00 a 22:00
            public double[] CajonMin = new double[4];
            public double[] LuzSuma = new double[24]; public int[] LuzN = new int[24];
            public double[] TempSuma = new double[24]; public int[] TempN = new int[24];
            public int[] EntradasHora = new int[24];
            public int Reservas, Canceladas;
        }

        // GET /Dashboard/historial?dias=60 → un resumen por día (hora de México).
        // Mientras Registro_Estacionamiento esté vacía, las entradas y estancias se calculan con las lecturas del ultrasónico.
        [HttpGet("historial")]
        public IActionResult Historial(int dias = 60)
        {
            dias = Math.Clamp(dias, 1, 120);
            var hoy = ALocal(DateTime.UtcNow).Date;
            var inicio = hoy.AddDays(-(dias - 1));
            var porDia = Enumerable.Range(0, dias).ToDictionary(i => inicio.AddDays(i), _ => new Dia());

            // Reparte un rato ocupado entre las horas (y días) que abarca
            void Repartir(DateTime ini, DateTime fin, int bahia)
            {
                for (var t = ini; t < fin;)
                {
                    var finHora = t.Date.AddHours(t.Hour + 1);
                    var hasta = finHora < fin ? finHora : fin;
                    var min = (hasta - t).TotalMinutes;
                    if (porDia.TryGetValue(t.Date, out var d) && t.Hour >= 7 && t.Hour <= 22)
                    {
                        d.HorasMin[t.Hour - 7] += min;
                        d.CajonMin[bahia] += min;
                    }
                    t = hasta;
                }
            }

            var cajones = Cajones();
            var ahoraLocal = ALocal(DateTime.UtcNow);
            var todas = Leer("SELECT id_sensor, distancia, fecha_hora FROM Ultrasonico WHERE fecha_hora >= @d ORDER BY fecha_hora, id_lectura",
                             ("@d", DesdeEn("Ultrasonico", inicio).AddDays(-1)));
            for (int b = 0; b < cajones.Count && b < 4; b++)
            {
                var c = cajones[b];
                var lecturas = todas.Where(f => Convert.ToInt32(f[0]) == c.Sensor)
                    .Select(f => (ocupado: Convert.ToDouble(f[1]) < UMBRAL_CM, t: ALocalDe((DateTime)f[2]!, "Ultrasonico"))).ToList();

                DateTime? ini = null, ultOcupado = null;
                void Cerrar(DateTime fin, bool terminada)
                {
                    Repartir(ini!.Value, fin, b);
                    if (porDia.TryGetValue(ini.Value.Date, out var d)) { d.Entradas++; d.EntradasHora[ini.Value.Hour]++; }
                    if (terminada && porDia.TryGetValue(fin.Date, out var df))
                    {
                        var min = (fin - ini.Value).TotalMinutes;
                        df.Estancias.Add(min);
                        df.Ingresos += min / 60 * c.Tarifa;
                    }
                    ini = null;
                }
                foreach (var (ocupado, t) in lecturas)
                {
                    if (ini != null && t - ultOcupado!.Value > HUECO_MAX) Cerrar(ultOcupado.Value, true);
                    if (ocupado) { ini ??= t; ultOcupado = t; }
                    else if (ini != null) Cerrar(t, true);
                }
                if (ini != null)
                {
                    if (ahoraLocal - ultOcupado!.Value > HUECO_MAX) Cerrar(ultOcupado.Value, true);
                    else Cerrar(ahoraLocal, false); // sigue estacionado
                }
            }

            foreach (var f in Leer("SELECT valor, fecha_hora FROM Sensor_Luz WHERE fecha_hora >= @d", ("@d", DesdeEn("Sensor_Luz", inicio))))
            {
                var t = ALocalDe((DateTime)f[1]!, "Sensor_Luz");
                if (porDia.TryGetValue(t.Date, out var d)) { d.LuzSuma[t.Hour] += Convert.ToDouble(f[0]); d.LuzN[t.Hour]++; }   // lectura cruda del sensor (0 a 1024), sin porcentaje
            }
            foreach (var f in Leer("SELECT valor, fecha_hora FROM Temperatura WHERE fecha_hora >= @d", ("@d", DesdeEn("Temperatura", inicio))))
            {
                var t = ALocalDe((DateTime)f[1]!, "Temperatura");
                if (porDia.TryGetValue(t.Date, out var d)) { d.TempSuma[t.Hour] += Convert.ToDouble(f[0]); d.TempN[t.Hour]++; }
            }
            foreach (var f in Leer("SELECT estado, fecha_hora FROM Reservacion WHERE fecha_hora >= @d", ("@d", DesdeEn("Reservacion", inicio))))
            {
                var t = ALocalDe((DateTime)f[1]!, "Reservacion");
                if (porDia.TryGetValue(t.Date, out var d)) { d.Reservas++; if (((string)f[0]!).ToLowerInvariant() == "cancelada") d.Canceladas++; }
            }

            static double? Prom(double s, int n) => n == 0 ? null : Math.Round(s / n, 1);
            var resumen = porDia.OrderBy(kv => kv.Key).Select(kv =>
            {
                var d = kv.Value;
                return new
                {
                    fecha = kv.Key.ToString("yyyy-MM-dd"),
                    entradas = d.Entradas,
                    ingresos = Math.Round(d.Ingresos, 2),
                    estancia = d.Estancias.Count == 0 ? (double?)null : Math.Round(d.Estancias.Average(), 1),
                    ocupacion = Math.Round(d.CajonMin.Sum() / (16 * 60 * 4), 3),
                    horas = d.HorasMin.Select(m => Math.Round(m / 60, 2)),
                    cajones = d.CajonMin.Select(m => Math.Round(m / (16 * 60), 3)),
                    luz = Enumerable.Range(0, 24).Select(h => Prom(d.LuzSuma[h], d.LuzN[h])),
                    temp = Enumerable.Range(0, 24).Select(h => Prom(d.TempSuma[h], d.TempN[h])),
                    reservas = d.Reservas, canceladas = d.Canceladas,
                };
            }).ToList();

            var dHoy = porDia[hoy];
            return Ok(new
            {
                dias = resumen,
                hoy = new
                {
                    entradasHora = Enumerable.Range(7, 16).Select(h => h <= ahoraLocal.Hour ? (int?)dHoy.EntradasHora[h] : null),
                    entradas = dHoy.Entradas,
                    ingresos = Math.Round(dHoy.Ingresos, 2),
                    estancia = dHoy.Estancias.Count == 0 ? (double?)null : Math.Round(dHoy.Estancias.Average(), 1),
                },
            });
        }
    }
}
