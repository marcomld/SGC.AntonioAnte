using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    public record SolicitarActivacionUsuarioCommand(Guid Id) : IRequest<OperacionResultadoDto>;
    public class SolicitarActivacionUsuarioCommandValidator : AbstractValidator<SolicitarActivacionUsuarioCommand>
    {
        public SolicitarActivacionUsuarioCommandValidator() => RuleFor(x => x.Id).NotEmpty();
    }
    public class SolicitarActivacionUsuarioCommandHandler : IRequestHandler<SolicitarActivacionUsuarioCommand, OperacionResultadoDto>
    {
        private readonly IAuthorizationTransactionExecutor _executor;
        private readonly ICurrentUserService _current;
        private readonly IMediator _mediator;
        public SolicitarActivacionUsuarioCommandHandler(IAuthorizationTransactionExecutor executor,
            ICurrentUserService current, IMediator mediator)
        { _executor = executor; _current = current; _mediator = mediator; }
        public async Task<OperacionResultadoDto> Handle(SolicitarActivacionUsuarioCommand request, CancellationToken cancellationToken)
        {
            var destino = await _executor.ExecuteAsync(async (context, manager, roles, ct) =>
            {
                var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, manager, _current, ct);
                var u = await manager.FindByIdAsync(request.Id.ToString());
                if (u == null || !u.EstadoActivo || actor.Id == u.Id || string.IsNullOrWhiteSpace(u.Email) ||
                    string.IsNullOrWhiteSpace(u.SecurityStamp) || await manager.HasPasswordAsync(u))
                    throw new AuthException("ACTIVACION_NO_DISPONIBLE", "El funcionario no está pendiente de activación inicial o no está habilitado.", 400);
                if (await manager.IsInRoleAsync(u, "SuperAdmin") || await manager.IsInRoleAsync(u, "AdminSistemas"))
                    throw new AuthException("ACCESO_DENEGADO", "La activación administrativa de cuentas privilegiadas está restringida.", 403);
                return (Id: u.Id, Email: u.Email!, Stamp: u.SecurityStamp!);
            }, cancellationToken);
            await _mediator.Send(new ForgotPasswordCommand(destino.Email)
            {
                UsuarioEsperadoId = destino.Id, SecurityStampEsperado = destino.Stamp, InvitacionInicial = true
            }, cancellationToken);
            return OperacionResultadoDto.Exito("Solicitud de activación procesada. Si procede, el funcionario recibirá un código en su correo.", destino.Id);
        }
    }
}
