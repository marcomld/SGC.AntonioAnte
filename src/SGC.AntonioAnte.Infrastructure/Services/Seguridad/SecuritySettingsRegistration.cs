using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using System;
using System.Text;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public static class SecuritySettingsRegistration
    {
        public static IServiceCollection AddSecuritySettings(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddOptions<JwtSettings>()
                .Bind(configuration.GetRequiredSection(
                    JwtSettings.SectionName))
                .ValidateDataAnnotations()
                .Validate(
                    options =>
                        Encoding.UTF8.GetByteCount(options.Key) >= 32 &&
                        !options.Key.StartsWith(
                            "PRODUCT_",
                            StringComparison.Ordinal),
                    "La clave JWT debe configurarse mediante un secreto válido.")
                .ValidateOnStart();

            services.AddOptions<SessionSettings>()
                .Bind(configuration.GetRequiredSection(
                    SessionSettings.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddOptions<LoginSecuritySettings>()
                .Bind(configuration.GetRequiredSection(
                    LoginSecuritySettings.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddOptions<PasswordRecoverySettings>()
                .Bind(configuration.GetRequiredSection(
                    PasswordRecoverySettings.SectionName))
                .ValidateDataAnnotations()
                .Validate(options =>
                    options.ResendIntervalSeconds <
                    options.OtpExpirationMinutes * 60,
                    "El intervalo de reenvío debe ser menor que la vigencia del OTP.")
                .ValidateOnStart();

            return services;
        }
    }
}