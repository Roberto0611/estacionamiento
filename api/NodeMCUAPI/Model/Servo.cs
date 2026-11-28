using System;

namespace NodeMCUAPI.Model
{
    public class ServoDto
    {
        public int LogId { get; set; }
        public DateTime LogDate { get; set; }
        
        // Sustituimos UltraId por los IDs correctos de la base de datos
        public int IdActuador { get; set; } 
        public int IdReservacion { get; set; } 
        
        public string Estado { get; set; } = string.Empty;
    }
}