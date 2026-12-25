using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Settings
{
    public class PasswordRecoverySettings
    {
        public const string SectionName =
            "PasswordRecoverySettings";

        [Range(6, 6)]
        public int OtpLength { get; set; } = 6;

        [Range(1, 15)]
        public int OtpExpirationMinutes { get; set; } = 5;

        [Range(1, 30)]
        public int ResetTokenExpirationMinutes { get; set; } = 10;

        [Range(1, 10)]
        public int MaxOtpAttempts { get; set; } = 5;

        [Range(30, 600)]
        public int ResendIntervalSeconds { get; set; } = 120;
    }
}
