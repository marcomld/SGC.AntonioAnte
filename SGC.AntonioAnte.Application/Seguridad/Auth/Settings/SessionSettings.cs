using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Settings
{
    public class SessionSettings
    {
        public const string SectionName = "SessionSettings";

        [Range(1, 10)]
        public int MaxActiveSessions { get; set; } = 3;

        [Range(1, 24)]
        public int NormalSessionHours { get; set; } = 9;

        [Range(1, 90)]
        public int RememberMeDays { get; set; } = 30;

        public bool RevokeOldestSession { get; set; } = true;

        [Range(0, 30)]
        public int RefreshConcurrencySeconds { get; set; } = 5;

        [Range(1, 365)]
        public int RevokedSessionRetentionDays { get; set; } = 90;

        [Range(1, 60)]
        public int TransactionLockTimeoutSeconds { get; set; } = 10;
    }
}
