using System;

namespace NodeMCUAPI.Model
{
    public class MotorDto
    {
        public int IdEvento { get; set; }
        public int IdActuador { get; set; }
        public string Estado { get; set; } = string.Empty;
        public DateTime FechaHora { get; set; }
    }
}