using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class SeguridadMaintenanceService
        : ISeguridadMaintenanceService
    {
        private readonly IAuthorizationTransactionExecutor
            _executor;

        private readonly SeguridadMaintenanceSettings
            _settings;

        public SeguridadMaintenanceService(
            IAuthorizationTransactionExecutor executor,
            IOptions<SeguridadMaintenanceSettings> settings)
        {
            _executor = executor;
            _settings = settings.Value;
        }

        public Task<ResultadoMantenimientoSeguridad>
            EjecutarAsync(
                CancellationToken cancellationToken)
        {
            if (!_settings.Enabled)
            {
                return Task.FromResult(
                    new ResultadoMantenimientoSeguridad());
            }

            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    var ahora = DateTime.UtcNow;

                    var limiteSesiones = ahora.AddDays(
                        -_settings.SessionRetentionDays);

                    var limiteRecuperaciones = ahora.AddDays(
                        -_settings.RecoveryRetentionDays);

                    var resultado =
                        new ResultadoMantenimientoSeguridad();

                    // =========================================
                    // 1. REFRESH TOKENS UTILIZADOS
                    // =========================================

                    var tokensIds = await context
                        .RefreshTokensUtilizados
                        .Where(x =>
                            x.FechaExpiracion <= ahora &&
                            x.Sesion.FechaExpiracion <= ahora)
                        .OrderBy(x => x.FechaExpiracion)
                        .ThenBy(x => x.Id)
                        .Take(_settings.BatchSize)
                        .Select(x => x.Id)
                        .ToListAsync(ct);

                    if (tokensIds.Count > 0)
                    {
                        resultado.RefreshTokensEliminados =
                            await context
                                .RefreshTokensUtilizados
                                .Where(x =>
                                    tokensIds.Contains(x.Id) &&
                                    x.FechaExpiracion <= ahora &&
                                    x.Sesion.FechaExpiracion <= ahora)
                                .ExecuteDeleteAsync(ct);
                    }

                    // =========================================
                    // 2. SESIONES HISTÓRICAS
                    // =========================================

                    var sesionesIds = await context
                        .SesionesUsuario
                        .Where(x =>
                            (
                                x.FechaRevocacion.HasValue &&
                                x.FechaRevocacion.Value
                                    <= limiteSesiones
                            )
                            ||
                            (
                                !x.FechaRevocacion.HasValue &&
                                x.FechaExpiracion
                                    <= limiteSesiones
                            ))
                        .OrderBy(x =>
                            x.FechaRevocacion
                                ?? x.FechaExpiracion)
                        .ThenBy(x => x.Id)
                        .Take(_settings.BatchSize)
                        .Select(x => x.Id)
                        .ToListAsync(ct);

                    if (sesionesIds.Count > 0)
                    {
                        // Contabilizar también los tokens
                        // dependientes eliminados en cascada.

                        var tokensDependientes = await context
                            .RefreshTokensUtilizados
                            .CountAsync(
                                x => sesionesIds.Contains(
                                    x.SesionId),
                                ct);

                        resultado.SesionesEliminadas =
                            await context.SesionesUsuario
                                .Where(x =>
                                    sesionesIds.Contains(x.Id) &&
                                    (
                                        (
                                            x.FechaRevocacion.HasValue &&
                                            x.FechaRevocacion.Value
                                                <= limiteSesiones
                                        )
                                        ||
                                        (
                                            !x.FechaRevocacion.HasValue &&
                                            x.FechaExpiracion
                                                <= limiteSesiones
                                        )
                                    ))
                                .ExecuteDeleteAsync(ct);

                        resultado.RefreshTokensEliminados +=
                            tokensDependientes;
                    }

                    // =========================================
                    // 3. OTP EXPIRADOS
                    // =========================================

                    var otpIds = await context
                        .RecuperacionesPassword
                        .Where(x =>
                            x.CodigoOtpProtegido != null &&
                            x.FechaExpiracionOtp <= ahora)
                        .OrderBy(x => x.FechaExpiracionOtp)
                        .ThenBy(x => x.UsuarioId)
                        .Take(_settings.BatchSize)
                        .Select(x => x.UsuarioId)
                        .ToListAsync(ct);

                    if (otpIds.Count > 0)
                    {
                        resultado.OtpInvalidados =
                            await context
                                .RecuperacionesPassword
                                .Where(x =>
                                    otpIds.Contains(x.UsuarioId) &&
                                    x.CodigoOtpProtegido != null &&
                                    x.FechaExpiracionOtp <= ahora)
                                .ExecuteUpdateAsync(
                                    setters => setters
                                        .SetProperty(
                                            x => x.CodigoOtpProtegido,
                                            (string?)null),
                                    ct);
                    }

                    // =========================================
                    // 4. RESET TOKENS EXPIRADOS
                    // =========================================

                    var resetIds = await context
                        .RecuperacionesPassword
                        .Where(x =>
                            x.ResetTokenHash != null &&
                            (
                                !x.FechaExpiracionResetToken
                                    .HasValue
                                ||
                                x.FechaExpiracionResetToken
                                    .Value <= ahora
                            ))
                        .OrderBy(x =>
                            x.FechaExpiracionResetToken)
                        .ThenBy(x => x.UsuarioId)
                        .Take(_settings.BatchSize)
                        .Select(x => x.UsuarioId)
                        .ToListAsync(ct);

                    if (resetIds.Count > 0)
                    {
                        resultado.ResetTokensInvalidados =
                            await context
                                .RecuperacionesPassword
                                .Where(x =>
                                    resetIds.Contains(x.UsuarioId) &&
                                    x.ResetTokenHash != null &&
                                    (
                                        !x.FechaExpiracionResetToken
                                            .HasValue
                                        ||
                                        x.FechaExpiracionResetToken
                                            .Value <= ahora
                                    ))
                                .ExecuteUpdateAsync(
                                    setters => setters
                                        .SetProperty(
                                            x => x.ResetTokenHash,
                                            (string?)null)
                                        .SetProperty(
                                            x => x.FechaExpiracionResetToken,
                                            (DateTime?)null),
                                    ct);
                    }

                    // =========================================
                    // 5. RECUPERACIONES HISTÓRICAS
                    // =========================================

                    var recuperacionesIds = await context
                        .RecuperacionesPassword
                        .Where(x =>
                            x.FechaUltimoEnvio <=
                                limiteRecuperaciones &&
                            x.CodigoOtpProtegido == null &&
                            x.ResetTokenHash == null &&
                            x.FechaExpiracionOtp <= ahora &&
                            (
                                !x.FechaExpiracionResetToken
                                    .HasValue
                                ||
                                x.FechaExpiracionResetToken
                                    .Value <= ahora
                            ))
                        .OrderBy(x => x.FechaUltimoEnvio)
                        .ThenBy(x => x.UsuarioId)
                        .Take(_settings.BatchSize)
                        .Select(x => x.UsuarioId)
                        .ToListAsync(ct);

                    if (recuperacionesIds.Count > 0)
                    {
                        resultado.RecuperacionesEliminadas =
                            await context
                                .RecuperacionesPassword
                                .Where(x =>
                                    recuperacionesIds.Contains(
                                        x.UsuarioId) &&
                                    x.FechaUltimoEnvio <=
                                        limiteRecuperaciones &&
                                    x.CodigoOtpProtegido == null &&
                                    x.ResetTokenHash == null &&
                                    x.FechaExpiracionOtp <= ahora &&
                                    (
                                        !x.FechaExpiracionResetToken
                                            .HasValue
                                        ||
                                        x.FechaExpiracionResetToken
                                            .Value <= ahora
                                    ))
                                .ExecuteDeleteAsync(ct);
                    }

                    // =========================================
                    // 6. AUDITORÍA DEL MANTENIMIENTO
                    // =========================================

                    if (resultado.TieneCambios)
                    {
                        context.Auditorias.Add(
                            new Auditoria
                            {
                                UsuarioId = null,

                                Accion =
                                    AuditActions.MantenimientoSeguridad,

                                Entidad = "Seguridad",

                                EntidadId = null,

                                DatosAdicionales =
                                    AuditDetail.Verificado($"Refresh Tokens eliminados: " +
                                    $"{resultado.RefreshTokensEliminados}. " +
                                    $"Sesiones eliminadas: " +
                                    $"{resultado.SesionesEliminadas}. " +
                                    $"OTP invalidados: " +
                                    $"{resultado.OtpInvalidados}. " +
                                    $"Reset Tokens invalidados: " +
                                    $"{resultado.ResetTokensInvalidados}. " +
                                    $"Recuperaciones eliminadas: " +
                                    $"{resultado.RecuperacionesEliminadas}."),

                                DireccionIp = string.Empty,

                                Navegador =
                                    "Servicio automático de mantenimiento",

                                FechaCreacion = ahora
                            });
                    }

                    return resultado;
                },
                cancellationToken);
        }
    }
}