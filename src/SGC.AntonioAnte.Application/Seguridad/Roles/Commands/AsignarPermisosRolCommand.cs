using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Commands;

public record AsignarPermisosRolCommand(Guid RolId, List<PermissionDto> Permisos, string VersionMatriz)
    : IRequest<OperacionResultadoDto>;

public sealed class AsignarPermisosRolCommandValidator : AbstractValidator<AsignarPermisosRolCommand>
{
    public AsignarPermisosRolCommandValidator()
    {
        RuleFor(x => x.RolId).NotEmpty().WithMessage("El identificador es obligatorio.");
        RuleFor(x => x.Permisos).NotNull().WithMessage("Debe enviar la lista de permisos.");
        RuleFor(x => x.VersionMatriz).NotEmpty().Length(64).WithMessage("Vuelva a abrir la matriz.");
    }
}

public sealed class AsignarPermisosRolCommandHandler : IRequestHandler<AsignarPermisosRolCommand, OperacionResultadoDto>
{
    private readonly IAdministracionAccesosService _servicio;
    public AsignarPermisosRolCommandHandler(IAdministracionAccesosService servicio) => _servicio = servicio;

    public Task<OperacionResultadoDto> Handle(AsignarPermisosRolCommand request, CancellationToken ct)
        => _servicio.ActualizarPermisosRolAsync(request.RolId, request.Permisos, request.VersionMatriz, ct);
}
