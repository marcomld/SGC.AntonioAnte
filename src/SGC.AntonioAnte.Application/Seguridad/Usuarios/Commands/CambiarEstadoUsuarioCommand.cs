using Microsoft.EntityFrameworkCore;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    public record CambiarEstadoUsuarioCommand(Guid Id, bool EstadoActivo) : IRequest<OperacionResultadoDto>;
    public class CambiarEstadoUsuarioCommandValidator : AbstractValidator<CambiarEstadoUsuarioCommand>
    {
        public CambiarEstadoUsuarioCommandValidator() => RuleFor(x => x.Id).NotEmpty();
    }
    public class CambiarEstadoUsuarioCommandHandler : IRequestHandler<CambiarEstadoUsuarioCommand, OperacionResultadoDto>
    {
        private readonly ISecurityTransactionExecutor _executor;
        private readonly IRevocacionSesionService _revocacion;
        private readonly IInvalidacionRecuperacionService _invalidacion;
        private readonly ICurrentUserService _current;
        public CambiarEstadoUsuarioCommandHandler(ISecurityTransactionExecutor executor, IRevocacionSesionService revocacionService,
            IInvalidacionRecuperacionService invalidacionService, ICurrentUserService currentUserService)
        { _executor = executor; _revocacion = revocacionService; _invalidacion = invalidacionService; _current = currentUserService; }
        public Task<OperacionResultadoDto> Handle(CambiarEstadoUsuarioCommand request, CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(request.Id, async (context, manager, ct) =>
            {
                await context.BloquearGestionDepartamentosAsync(ct);
                var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, manager, _current, ct);
                await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor,
                    request.EstadoActivo ? Permissions.Usuarios.Activacion : Permissions.Usuarios.Desactivacion);
                if (actor.Id == request.Id) throw new AuthException(AuthErrorCodes.AccesoDenegado, "No puede modificar el estado de su propia cuenta.", 403);
                var u = await manager.FindByIdAsync(request.Id.ToString());
                if (u == null) return OperacionResultadoDto.Fallo("Funcionario no encontrado.");
                if (await manager.IsInRoleAsync(u, "SuperAdmin") || await manager.IsInRoleAsync(u, "AdminSistemas"))
                    throw new AuthException(AuthErrorCodes.AccesoDenegado, "Las cuentas administrativas requieren un procedimiento específico.", 403);
                if (u.EstadoActivo == request.EstadoActivo)
                    return OperacionResultadoDto.Exito("El funcionario ya se encuentra en el estado solicitado.", u.Id);
                if (request.EstadoActivo &&
                    (!u.DepartamentoId.HasValue || !await context.Departamentos.AsNoTracking().AnyAsync(
                        d => d.Id == u.DepartamentoId.Value && d.EstadoActivo, ct)))
                    return OperacionResultadoDto.Fallo(
                        "Antes de habilitar al funcionario, asígnele un departamento activo.");

                var ahora = DateTime.UtcNow;
                u.EstadoActivo = request.EstadoActivo;
                var sesiones = 0;
                var invalidada = false;
                if (!u.EstadoActivo)
                {
                    sesiones = await _revocacion.PrepararRevocacionAsync(context, u.Id, MotivosRevocacionSesion.UsuarioDesactivado, ahora, ct);
                    invalidada = await _invalidacion.PrepararInvalidacionAsync(context, u.Id, ahora, ct);
                    if (invalidada) context.Auditorias.Add(new Auditoria
                    {
                        UsuarioId = actor.Id, Accion = AuditActions.InvalidarRecuperacionPassword,
                        Entidad = "Usuario", EntidadId = u.Id.ToString(), DatosAdicionales = AuditDetail.Verificado("Recuperación invalidada por desactivación del funcionario."),
                        DireccionIp = _current.IpAddress, Navegador = _current.UserAgent, FechaCreacion = ahora
                    });
                }
                var res = await manager.UpdateSecurityStampAsync(u);
                if (!res.Succeeded)
                {
                    foreach (var error in res.Errors)
                        if (error.Code == "ConcurrencyFailure") throw new AuthException(AuthErrorCodes.ConflictoConcurrencia, "El funcionario fue modificado por otra operación.", 409);
                    throw new InvalidOperationException("No se pudo actualizar el estado de seguridad del funcionario.");
                }
                return OperacionResultadoDto.Exito(u.EstadoActivo ? "Funcionario habilitado administrativamente." : "Funcionario desactivado correctamente.", u.Id,
                    new { u.EstadoActivo, SesionesRevocadas = sesiones, RecuperacionInvalidada = invalidada });
            }, cancellationToken);
        }
    }
}
