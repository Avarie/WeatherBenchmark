using System.ComponentModel.DataAnnotations;

namespace WeatherBenchmark.Models
{
    public class Location
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty; // Напр. "Kharkiv"

        public double Latitude { get; set; }
        public double Longitude { get; set; }

        [Required, MaxLength(64)]
        public string TimeZoneId { get; set; } = "Europe/Kyiv"; // IANA формат

        public bool IsActive { get; set; } = true;
    }
}
