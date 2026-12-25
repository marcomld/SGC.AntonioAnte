using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Globalization;
using System.Threading.RateLimiting;

namespace SGC.AntonioAnte.API.Infrastructure.Security
{
    public static class AuthRateLimitingRegistration
    {
        public static IServiceCollection AddAuthRateLimiting(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            var settings = configuration
                .GetRequiredSection(
                    LoginSecuritySettings.SectionName)
                .Get<LoginSecuritySettings>()
                ?? new LoginSecuritySettings();

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = 429;

                // =========================================
                // LOGIN
                // =========================================

                options.AddPolicy(
                    "AuthLogin",
                    httpContext =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            ObtenerIp(httpContext),
                            _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit =
                                    settings.RateLimitPermit,

                                Window = TimeSpan.FromSeconds(
                                    settings.RateLimitWindowSeconds),

                                QueueLimit = 0,

                                AutoReplenishment = true
                            }));

                // =========================================
                // REFRESH Y LOGOUT
                // =========================================

                options.AddPolicy(
                    "AuthRefresh",
                    httpContext =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            ObtenerIp(httpContext),
                            _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit =
                                    settings.RefreshRateLimitPermit,

                                Window = TimeSpan.FromSeconds(
                                    settings.RefreshRateLimitWindowSeconds),

                                QueueLimit = 0,

                                AutoReplenishment = true
                            }));

                // =========================================
                // RECUPERACIÓN DE CONTRASEÑA
                // =========================================

                options.AddPolicy(
                    "PasswordRecovery",
                    httpContext =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            ObtenerIp(httpContext),
                            _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = 20,

                                Window = TimeSpan.FromMinutes(1),

                                QueueLimit = 0,

                                AutoReplenishment = true
                            }));

                // =========================================
                // RESPUESTA HTTP 429
                // =========================================

                options.OnRejected =
                    async (context, cancellationToken) =>
                    {
                        int? segundosRestantes = null;

                        if (context.Lease.TryGetMetadata(
                            MetadataName.RetryAfter,
                            out var retryAfter))
                        {
                            segundosRestantes = Math.Max(
                                1,
                                (int)Math.Ceiling(
                                    retryAfter.TotalSeconds));

                            context.HttpContext.Response
                                .Headers["Retry-After"] =
                                    segundosRestantes.Value
                                        .ToString(
                                            CultureInfo.InvariantCulture);
                        }

                        var response =
                            context.HttpContext.Response;

                        response.StatusCode = 429;

                        response.Headers["Cache-Control"] =
                            "no-store";

                        await response.WriteAsJsonAsync(
                            new ErrorApiDto
                            {
                                Status = 429,

                                Codigo =
                                    AuthErrorCodes.LimiteSolicitudes,

                                Mensaje =
                                    "Se ha superado el límite de solicitudes. " +
                                    "Intente nuevamente más tarde.",

                                SegundosRestantes =
                                    segundosRestantes,

                                TraceId =
                                    context.HttpContext.TraceIdentifier
                            },
                            cancellationToken);
                    };
            });

            return services;
        }

        private static string ObtenerIp(
            HttpContext context)
        {
            var direccionIp =
                context.Connection.RemoteIpAddress;

            if (direccionIp?.IsIPv4MappedToIPv6 == true)
            {
                direccionIp = direccionIp.MapToIPv4();
            }

            return direccionIp?.ToString()
                ?? "IP_DESCONOCIDA";
        }
    }
}