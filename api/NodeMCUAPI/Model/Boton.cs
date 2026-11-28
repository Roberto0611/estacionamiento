using System;

namespace NodeMCUAPI.Model
{
    public class BotonDto
    {
        public int IdLectura { get; set; }
        public int IdSensor { get; set; }
        public int? IdEventoPluma { get; set; }
        public DateTime FechaHora { get; set; }
    }
}