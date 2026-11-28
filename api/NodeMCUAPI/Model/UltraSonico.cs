using System;
namespace NodeMCUAPI.Model
{
    public class UltrasonicDto
    {
        public int LogId { get; set; }
        public DateTime LogDate { get; set; }
        public int DeviceId { get; set; }
        public float Distance { get; set; }
    }
}