using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    public sealed record RestablecerPasswordAdminCommand(Guid UsuarioId) : IRequest<OperacionResultadoDto>;

    public sealed class RestablecerPasswordAdminCommandValidator : AbstractValidator<RestablecerPasswordAdminCommand>
    {
        public RestablecerPasswordAdminCommandValidator() => RuleFor(x => x.UsuarioId).NotEmpty();
    }

    public sealed class RestablecerPasswordAdminCommandHandler : IRequestHandler<RestablecerPasswordAdminCommand, OperacionResultadoDto>
    {
        private readonly IAuthorizationTransactionExecutor _executor;
        private readonly ICurrentUserService _current;
        private readonly IMediator _mediator;

        public RestablecerPasswordAdminCommandHandler(IAuthorizationTransactionExecutor executor,
            ICurrentUserService current, IMediator mediator)
        {
            _executor = executor;
            _current = current;
            _mediator = mediator;
        }

        public async Task<OperacionResultadoDto> Handle(RestablecerPasswordAdminCommand request, CancellationToken cancellationToken)
        {
            var actorId = _current.UsuarioIdGuid;
            var sid = _current.SesionId;
            if (!actorId.HasValue || !sid.HasValue || actorId.Value == Guid.Empty || sid.Value == Guid.Empty)
                throw new AuthException("SESION_NO_ENCONTRADA", "No existe una sesión autorizada.", 401);

            var destino = await _executor.ExecuteAsync(async (context, manager, roles, ct) =>
            {
                var ahora = DateTime.UtcNow;
                var actor = await manager.FindByIdAsync(actorId.Value.ToString());
                var sesion = await context.SesionesUsuario.AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == sid.Value && s.UsuarioId == actorId.Value, ct);
                if (actor == null || !actor.EstadoActivo || !actor.EmailConfirmed ||
                    string.IsNullOrWhiteSpace(actor.Email) || string.IsNullOrWhiteSpace(actor.SecurityStamp) ||
                    !await manager.HasPasswordAsync(actor) || sesion == null || sesion.FechaRevocacion.HasValue ||
                    sesion.FechaExpiracion <= ahora || !string.Equals(sesion.SecurityStamp, actor.SecurityStamp, StringComparison.Ordinal))
                    throw new AuthException("SESION_REVOCADA", "La sesión dejó de estar autorizada.", 401);

                if (!await manager.IsInRoleAsync(actor, "SuperAdmin") || await manager.IsLockedOutAsync(actor))
                    throw new AuthException("ACCESO_DENEGADO", "No está autorizado para iniciar esta recuperación.", 403);

                if (actorId.Value == request.UsuarioId)
                    throw new AuthException("ACCESO_DENEGADO", "Utilice el cambio de contraseña o la recuperación personal.", 403);

                var usuario = await manager.FindByIdAsync(request.UsuarioId.ToString());
                if (usuario == null || !usuario.EstadoActivo)
                    throw new AuthException("USUARIO_NO_DISPONIBLE", "El funcionario no existe o está inactivo.", 400);
                if (await manager.IsInRoleAsync(usuario, "SuperAdmin") || await manager.IsInRoleAsync(usuario, "AdminSistemas"))
                    throw new AuthException("ACCESO_DENEGADO", "La recuperación administrativa de cuentas privilegiadas está restringida.", 403);
                if (string.IsNullOrWhiteSpace(usuario.Email) || !usuario.EmailConfirmed || string.IsNullOrWhiteSpace(usuario.SecurityStamp))
                    throw new AuthException("CORREO_NO_VERIFICADO", "El funcionario necesita un correo previamente verificado.", 400);

                if (!await manager.HasPasswordAsync(usuario))
                    throw new AuthException("ACTIVACION_PENDIENTE", "El funcionario debe completar la activación inicial.", 400);

                context.Auditorias.Add(new Auditoria
                {
                    UsuarioId = actor.Id,
                    Accion = AuditActions.SolicitarRestablecimientoAdmin,
                    Entidad = "Usuario", EntidadId = usuario.Id.ToString(),
                    DatosAdicionales = AuditDetail.Verificado("Solicitud administrativa de recuperación. No se ha confirmado un envío ni un cambio de contraseña."),
                    DireccionIp = _current.IpAddress, Navegador = _current.UserAgent,
                    FechaCreacion = ahora
                });
                return (Id: usuario.Id, Email: usuario.Email!, Stamp: usuario.SecurityStamp!);
            }, cancellationToken);

            // El envío de correo no debe ejecutarse bajo el bloqueo de administración.
            // El comando existente DEBE verificar estas condiciones dentro de su propia transacción.
            await _mediator.Send(new ForgotPasswordCommand(destino.Email)
            {
                UsuarioEsperadoId = destino.Id,
                SecurityStampEsperado = destino.Stamp
            }, cancellationToken);

            return new OperacionResultadoDto
            {
                Exitoso = true,
                Mensaje = "Solicitud procesada. Si procede, el funcionario recibirá un código para recuperar su contraseña."
            };
        }
    }
}
