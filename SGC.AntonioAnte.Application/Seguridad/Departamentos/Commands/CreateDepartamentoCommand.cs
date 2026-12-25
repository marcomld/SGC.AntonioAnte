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

public record CreateDepartamentoCommand(string Nombre, string? Descripcion) : IRequest<OperacionResultadoDto>;

public sealed class CreateDepartamentoCommandValidator : AbstractValidator<CreateDepartamentoCommand>
{
    public CreateDepartamentoCommandValidator()
    {
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("El nombre del departamento es obligatorio.")
            .MaximumLength(100).WithMessage("El nombre no debe superar los 100 caracteres.");
        RuleFor(x => x.Descripcion).MaximumLength(250)
            .WithMessage("La descripción no debe superar los 250 caracteres.");
    }
}

public sealed class CreateDepartamentoCommandHandler : IRequestHandler<CreateDepartamentoCommand, OperacionResultadoDto>
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly ICurrentUserService _current;

    public CreateDepartamentoCommandHandler(IAuthorizationTransactionExecutor executor, ICurrentUserService current)
    {
        _executor = executor;
        _current = current;
    }
    public Task<OperacionResultadoDto> Handle(CreateDepartamentoCommand request, CancellationToken cancellationToken)
    {
        var nuevoId = Guid.NewGuid();
        return _executor.ExecuteAsync(async (context, manager, roles, ct) =>
        {
            await context.BloquearGestionDepartamentosAsync(ct);
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, manager, _current, ct);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, Permissions.Departamentos.Creacion);
            // Reconocer un posible commit anterior si la estrategia de ejecución reintenta.
            if (await context.Departamentos.AsNoTracking().AnyAsync(d => d.Id == nuevoId, ct))
                return OperacionResultadoDto.Exito("Departamento registrado correctamente.", nuevoId);

            var nombre = request.Nombre.Trim();
            if (await DepartamentoPolicy.NombreOcupadoAsync(context, nombre, null, ct))
                return OperacionResultadoDto.Fallo("Ya existe un departamento con ese nombre.");

            context.Departamentos.Add(new Departamento
            {
                Id = nuevoId,
                Nombre = nombre,
                Descripcion = DepartamentoPolicy.NormalizarDescripcion(request.Descripcion),
                EstadoActivo = true,
                FechaCreacion = DateTime.UtcNow
            });
            await context.SaveChangesAsync(ct);
            return OperacionResultadoDto.Exito("Departamento registrado correctamente.", nuevoId);
        }, cancellationToken);
    }
}
