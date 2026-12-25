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

public record UpdateDepartamentoCommand(Guid Id, string Nombre, string? Descripcion, string Version)
    : IRequest<OperacionResultadoDto>;

public sealed class UpdateDepartamentoCommandValidator : AbstractValidator<UpdateDepartamentoCommand>
{
    public UpdateDepartamentoCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithMessage("El identificador es obligatorio.");
        RuleFor(x => x.Version).NotEmpty().Length(64).WithMessage("Actualice la lista antes de editar.");
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("El nombre del departamento es obligatorio.")
            .MaximumLength(100).WithMessage("El nombre no debe superar los 100 caracteres.");
        RuleFor(x => x.Descripcion).MaximumLength(250)
            .WithMessage("La descripción no debe superar los 250 caracteres.");
    }
}

public sealed class UpdateDepartamentoCommandHandler : IRequestHandler<UpdateDepartamentoCommand, OperacionResultadoDto>
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly ICurrentUserService _current;

    public UpdateDepartamentoCommandHandler(IAuthorizationTransactionExecutor executor, ICurrentUserService current)
    {
        _executor = executor;
        _current = current;
    }
    public Task<OperacionResultadoDto> Handle(UpdateDepartamentoCommand request, CancellationToken cancellationToken)
        => _executor.ExecuteAsync(async (context, manager, roles, ct) =>
        {
            await context.BloquearGestionDepartamentosAsync(ct);
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, manager, _current, ct);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, Permissions.Departamentos.Edicion);
            var dep = await context.Departamentos.FirstOrDefaultAsync(d => d.Id == request.Id, ct);
            if (dep == null) return OperacionResultadoDto.Fallo("Departamento no encontrado.");

            var nombre = request.Nombre.Trim();
            var descripcion = DepartamentoPolicy.NormalizarDescripcion(request.Descripcion);
            if (dep.Nombre == nombre && dep.Descripcion == descripcion)
                return OperacionResultadoDto.Exito("No se detectaron cambios.", dep.Id);

            DepartamentoPolicy.ExigirVersion(dep, request.Version);
            if (await DepartamentoPolicy.NombreOcupadoAsync(context, nombre, dep.Id, ct))
                return OperacionResultadoDto.Fallo("Ya existe otro departamento con ese nombre.");

            dep.Nombre = nombre;
            dep.Descripcion = descripcion;
            await context.SaveChangesAsync(ct);
            return OperacionResultadoDto.Exito("Departamento actualizado correctamente.", dep.Id);
        }, cancellationToken);
}
