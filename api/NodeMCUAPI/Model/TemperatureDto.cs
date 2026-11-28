using System;

namespace NodeMCUAPI.Model
{
    public class TemperatureDto
    {
        public int LogId { get; set; }
        public int DeviceId { get; set; }
        public int? IdEventoVentilador { get; set; }
        public float Temp { get; set; }
        public DateTime LogDate { get; set; }
        public bool? Ventilador { get; set; }
    }
}