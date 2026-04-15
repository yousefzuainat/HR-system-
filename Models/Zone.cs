using System.ComponentModel.DataAnnotations;

namespace YousefZuaianatAPI.Models
{
    public class Zone
    {
        [Key]
        public int Id { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public double Radius { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
