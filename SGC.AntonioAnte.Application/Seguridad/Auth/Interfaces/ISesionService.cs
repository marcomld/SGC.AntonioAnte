using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface ISesionService
    {
        Task<ResultadoSesion> CrearSesionAsync(
            Guid usuarioId,
            string securityStampVerificado,
            bool recordarme,
            string? refreshTokenAnterior,
            CancellationToken cancellationToken);

        Task<ResultadoSesion> RenovarSesionAsync(
            string refreshToken,
            CancellationToken cancellationToken);

        Task<bool> ValidarSesionAsync(
            Guid usuarioId,
            Guid sesionId,
            CancellationToken cancellationToken);

        Task<bool> RevocarSesionAsync(
            Guid usuarioId,
            Guid sesionId,
            string motivo,
            CancellationToken cancellationToken);

        Task<bool> RevocarSesionPorRefreshTokenAsync(
            string refreshToken,
            string motivo,
            CancellationToken cancellationToken);

        Task<int> RevocarTodasLasSesionesAsync(
            Guid usuarioId,
            string motivo,
            CancellationToken cancellationToken);
    }
}