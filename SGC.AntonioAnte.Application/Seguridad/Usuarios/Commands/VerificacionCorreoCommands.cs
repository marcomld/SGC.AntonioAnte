using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    // Mantener contratos de compatibilidad del controlador y clientes existentes.
    public sealed record ConsultarMiCorreoQuery : IRequest<EstadoCorreoDto>;
    public sealed record SolicitarVerificacionCorreoCommand(Guid? DestinoId) : IRequest<OperacionResultadoDto>;
    public sealed record ConfirmarMiCorreoCommand(string Codigo) : IRequest<OperacionResultadoDto>
    {
        public override string ToString() => nameof(ConfirmarMiCorreoCommand);
    }

    public sealed class VerificacionCorreoHandler :
        IRequestHandler<ConsultarMiCorreoQuery, EstadoCorreoDto>,
        IRequestHandler<SolicitarVerificacionCorreoCommand, OperacionResultadoDto>,
        IRequestHandler<ConfirmarMiCorreoCommand, OperacionResultadoDto>
    {
        private readonly ISecurityTransactionExecutor _executor;
        private readonly ICurrentUserService _actual;

        public VerificacionCorreoHandler(ISecurityTransactionExecutor executor, ICurrentUserService actual)
        {
            _executor = executor;
            _actual = actual;
        }

        public Task<EstadoCorreoDto> Handle(ConsultarMiCorreoQuery request, CancellationToken ct)
        {
            if (_actual.UsuarioIdGuid is not Guid id || id == Guid.Empty ||
                _actual.SesionId is not Guid sid || sid == Guid.Empty)
                throw SesionRevocada();

            return _executor.ExecuteAsync(id, async (db, manager, token) =>
            {
                var u = await manager.FindByIdAsync(id.ToString());
                var ahora = DateTime.UtcNow;
                if (u == null || !u.EstadoActivo || !u.EmailConfirmed ||
                    string.IsNullOrWhiteSpace(u.Email) || string.IsNullOrWhiteSpace(u.SecurityStamp) ||
                    !await manager.HasPasswordAsync(u) || await manager.IsLockedOutAsync(u) ||
                    !await db.SesionesUsuario.AsNoTracking().AnyAsync(s =>
                        s.Id == sid && s.UsuarioId == id && s.FechaRevocacion == null &&
                        s.FechaExpiracion > ahora && s.SecurityStamp == u.SecurityStamp, token))
                    throw SesionRevocada();

                return new EstadoCorreoDto { Email = u.Email!, EmailConfirmed = true };
            }, ct);
        }

        // Ya no hay verificación mediante OTP dentro de una sesión. No se emite,
        // lee ni consume el desafío antiguo, ni se consulta el usuario destino.
        // La primera contraseña se establece por activación; cuentas existentes
        // sin confirmar deben verificar su correo vía recuperación pública.
        public Task<OperacionResultadoDto> Handle(SolicitarVerificacionCorreoCommand request, CancellationToken ct)
            => throw FlujoRetirado();

        public Task<OperacionResultadoDto> Handle(ConfirmarMiCorreoCommand request, CancellationToken ct)
            => throw FlujoRetirado();

        private static AuthException FlujoRetirado() => new("VERIFICACION_CORREO_LEGACY_RETIRADA",
            "La verificación desde el perfil ya no está disponible. Use Activar cuenta o ¿Olvidaste tu contraseña? desde el inicio de sesión, según corresponda.", 409);

        private static AuthException SesionRevocada() => new(AuthErrorCodes.SesionRevocada,
            "La sesión no está disponible.", 401);
    }
}
