using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class InvalidacionAutorizacionService
        : IInvalidacionAutorizacionService
    {
        private readonly IRevocacionSesionService
            _revocacionService;

        private readonly IInvalidacionRecuperacionService
            _recuperacionService;

        private readonly ICurrentUserService
            _currentUserService;

        public InvalidacionAutorizacionService(
            IRevocacionSesionService revocacionService,
            IInvalidacionRecuperacionService recuperacionService,
            ICurrentUserService currentUserService)
        {
            _revocacionService = revocacionService;
            _recuperacionService = recuperacionService;
            _currentUserService = currentUserService;
        }

        public async Task<int> PrepararInvalidacionAsync(
            IApplicationDbContext context,
            UserManager<Usuario> userManager,
            Usuario usuario,
            string motivo,
            CancellationToken cancellationToken)
        {
            var ahora = DateTime.UtcNow;

            // 1. Revocar sesiones vigentes.

            var sesionesRevocadas =
                await _revocacionService
                    .PrepararRevocacionAsync(
                        context,
                        usuario.Id,
                        motivo,
                        ahora,
                        cancellationToken);

            // 2. Invalidar recuperaciones pendientes.

            var recuperacionInvalidada =
                await _recuperacionService
                    .PrepararInvalidacionAsync(
                        context,
                        usuario.Id,
                        ahora,
                        cancellationToken);

            if (recuperacionInvalidada)
            {
                context.Auditorias.Add(new Auditoria
                {
                    UsuarioId =
                        _currentUserService.UsuarioIdGuid,

                    Accion =
                        AuditActions.InvalidarRecuperacionPassword,

                    Entidad = "Usuario",

                    EntidadId = usuario.Id.ToString(),

                    DatosAdicionales =
                        $"Recuperación invalidada por {motivo}.",

                    DireccionIp =
                        _currentUserService.IpAddress,

                    Navegador =
                        _currentUserService.UserAgent,

                    FechaCreacion = ahora
                });
            }

            // 3. Actualizar sello de seguridad.

            var resultado = await userManager
                .UpdateSecurityStampAsync(usuario);

            if (!resultado.Succeeded)
            {
                if (resultado.Errors.Any(x =>
                    x.Code == "ConcurrencyFailure"))
                {
                    throw new AuthException(
                        AuthErrorCodes.ConflictoConcurrencia,
                        "El estado de seguridad fue modificado " +
                        "por otra operación.",
                        409);
                }

                throw new InvalidOperationException(
                    "No se pudo invalidar la autorización " +
                    "del funcionario.");
            }

            return sesionesRevocadas;
        }
    }
}