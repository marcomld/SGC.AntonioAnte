using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Departamentos.Policies;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;

namespace SGC.AntonioAnte.Application.Seguridad.Departamentos.Commands;

public record CambiarEstadoDepartamentoCommand(Guid Id, bool EstadoActivo, string Version)
    : IRequest<OperacionResultadoDto>;

public sealed class CambiarEstadoDepartamentoCommandValidator : AbstractValidator<CambiarEstadoDepartamentoCommand>
{
    public CambiarEstadoDepartamentoCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithMessage("El identificador es obligatorio.");
        RuleFor(x => x.Version).NotEmpty().Length(64).WithMessage("Actualice la lista antes de continuar.");
    }
}

public sealed class CambiarEstadoDepartamentoCommandHandler : IRequestHandler<CambiarEstadoDepartamentoCommand, OperacionResultadoDto>
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly ICurrentUserService _current;

    public CambiarEstadoDepartamentoCommandHandler(IAuthorizationTransactionExecutor executor, ICurrentUserService current)
    {
        _executor = executor;
        _current = current;
    }
    public Task<OperacionResultadoDto> Handle(CambiarEstadoDepartamentoCommand request, CancellationToken cancellationToken)
        => _executor.ExecuteAsync(async (context, manager, roles, ct) =>
        {
            await context.BloquearGestionDepartamentosAsync(ct);
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, manager, _current, ct);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, request.EstadoActivo ? Permissions.Departamentos.Activacion : Permissions.Departamentos.Desactivacion);
            var dep = await context.Departamentos.FirstOrDefaultAsync(d => d.Id == request.Id, ct);
            if (dep == null) return OperacionResultadoDto.Fallo("Departamento no encontrado.");
            if (dep.EstadoActivo == request.EstadoActivo)
                return OperacionResultadoDto.Exito("El departamento ya se encuentra en el estado solicitado.", dep.Id);

            DepartamentoPolicy.ExigirVersion(dep, request.Version);
            if (!request.EstadoActivo && await manager.Users.AsNoTracking().AnyAsync(
                u => u.DepartamentoId == dep.Id && u.EstadoActivo, ct))
                return OperacionResultadoDto.Fallo(
                    "Existen funcionarios activos asignados. Trasládelos a un departamento activo antes de desactivar esta dependencia.");

            dep.EstadoActivo = request.EstadoActivo;
            await context.SaveChangesAsync(ct);
            return OperacionResultadoDto.Exito(
                dep.EstadoActivo ? "Departamento activado correctamente." : "Departamento desactivado correctamente.", dep.Id);
        }, cancellationToken);
}
