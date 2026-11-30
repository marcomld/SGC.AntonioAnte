using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Settings
{
    public class SeguridadMaintenanceSettings
    {
        public const string SectionName =
            "SeguridadMaintenanceSettings";

        public bool Enabled { get; set; } = true;

        [Range(1, 1440)]
        public int IntervalMinutes { get; set; } = 60;

        [Range(1, 365)]
        public int SessionRetentionDays { get; set; } = 30;

        [Range(1, 90)]
        public int RecoveryRetentionDays { get; set; } = 7;

        [Range(10, 1000)]
        public int BatchSize { get; set; } = 200;
    }
}