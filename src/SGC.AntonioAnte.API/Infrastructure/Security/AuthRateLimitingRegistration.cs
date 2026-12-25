using Microsoft.AspNetCore.Builder;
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

namespace SGC.AntonioAnte.API.Infrastructure.Security;

public static class AuthRateLimitingRegistration
{
    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetRequiredSection(LoginSecuritySettings.SectionName)
            .Get<LoginSecuritySettings>() ?? new LoginSecuritySettings();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.AddPolicy("AuthLogin", c => Ventana(c, settings.RateLimitPermit,
                TimeSpan.FromSeconds(settings.RateLimitWindowSeconds)));
            options.AddPolicy("AuthRefresh", c => Ventana(c, settings.RefreshRateLimitPermit,
                TimeSpan.FromSeconds(settings.RefreshRateLimitWindowSeconds)));
            options.AddPolicy("PasswordRecovery", c => Ventana(c, 20, TimeSpan.FromMinutes(1)));
            // Complementa (no reemplaza) los intentos persistentes por usuario.
            options.AddPolicy("AuthMfa", c => Ventana(c, 20, TimeSpan.FromMinutes(1)));
            options.OnRejected = async (context, ct) =>
            {
                int? segundos = null;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    segundos = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                    context.HttpContext.Response.Headers["Retry-After"] = segundos.Value.ToString(CultureInfo.InvariantCulture);
                }
                var response = context.HttpContext.Response;
                response.StatusCode = 429;
                response.Headers["Cache-Control"] = "no-store";
                await response.WriteAsJsonAsync(new ErrorApiDto
                {
                    Status = 429, Codigo = AuthErrorCodes.LimiteSolicitudes,
                    Mensaje = "Se ha superado el límite de solicitudes. Intente nuevamente más tarde.",
                    SegundosRestantes = segundos, TraceId = context.HttpContext.TraceIdentifier
                }, ct);
            };
        });
        return services;
    }

    private static RateLimitPartition<string> Ventana(HttpContext context, int limite, TimeSpan duracion) =>
        RateLimitPartition.GetFixedWindowLimiter(ObtenerIp(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limite, Window = duracion, QueueLimit = 0, AutoReplenishment = true
        });

    private static string ObtenerIp(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
        return ip?.ToString() ?? "IP_DESCONOCIDA";
    }
}
