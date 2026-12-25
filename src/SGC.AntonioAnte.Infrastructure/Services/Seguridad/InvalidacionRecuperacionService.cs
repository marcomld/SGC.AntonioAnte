using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class InvalidacionRecuperacionService
        : IInvalidacionRecuperacionService
    {
        public async Task<bool> PrepararInvalidacionAsync(
            IApplicationDbContext context,
            Guid usuarioId,
            DateTime fechaActualUtc,
            CancellationToken cancellationToken)
        {
            var recuperacion = await context
                .RecuperacionesPassword
                .SingleOrDefaultAsync(
                    x => x.UsuarioId == usuarioId,
                    cancellationToken);

            if (recuperacion == null)
                return false;

            var tieneCredencial =
                !string.IsNullOrEmpty(
                    recuperacion.CodigoOtpProtegido)
                ||
                !string.IsNullOrEmpty(
                    recuperacion.ResetTokenHash);

            if (!tieneCredencial)
                return false;

            // Eliminar las credenciales de recuperación.
            recuperacion.CodigoOtpProtegido = null;
            recuperacion.ResetTokenHash = null;

            // Invalidar su vigencia.
            recuperacion.FechaExpiracionOtp = fechaActualUtc;
            recuperacion.FechaExpiracionResetToken = null;

            // Impedir su utilización posterior.
            recuperacion.FechaUtilizacion = fechaActualUtc;

            // No guardar cambios aquí.
            // No iniciar una segunda transacción.

            return true;
        }
    }
}