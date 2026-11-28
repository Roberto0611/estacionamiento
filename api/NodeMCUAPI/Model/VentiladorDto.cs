using System;

namespace NodeMCUAPI.Model
{
    public class VentiladorDto
    {
        public int IdEvento { get; set; }
        public int IdActuador { get; set; }
        public string Estado { get; set; } = "";
        public DateTime FechaHora { get; set; }
    }
}