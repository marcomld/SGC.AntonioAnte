using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Settings
{
    public class LoginSecuritySettings
    {
        public const string SectionName =
            "LoginSecuritySettings";

        [Range(1, 10)]
        public int MaxFailedAttempts { get; set; } = 5;

        [Range(1, 60)]
        public int LockoutMinutes { get; set; } = 15;

        [Range(1, 100)]
        public int RateLimitPermit { get; set; } = 10;

        [Range(1, 600)]
        public int RateLimitWindowSeconds { get; set; } = 60;

        [Range(1, 100)]
        public int RefreshRateLimitPermit { get; set; } = 30;

        [Range(1, 600)]
        public int RefreshRateLimitWindowSeconds { get; set; } = 60;
    }
}
