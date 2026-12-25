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

public record AsignarPermisosGranularesCommand(Guid UsuarioId, List<PermissionDto> Permisos, string VersionMatriz)
    : IRequest<OperacionResultadoDto>;

public sealed class AsignarPermisosGranularesCommandValidator : AbstractValidator<AsignarPermisosGranularesCommand>
{
    public AsignarPermisosGranularesCommandValidator()
    {
        RuleFor(x => x.UsuarioId).NotEmpty().WithMessage("El identificador es obligatorio.");
        RuleFor(x => x.Permisos).NotNull().WithMessage("Debe enviar la lista de permisos.");
        RuleFor(x => x.VersionMatriz).NotEmpty().Length(64).WithMessage("Vuelva a abrir la matriz.");
    }
}

public sealed class AsignarPermisosGranularesCommandHandler : IRequestHandler<AsignarPermisosGranularesCommand, OperacionResultadoDto>
{
    private readonly IAdministracionAccesosService _servicio;
    public AsignarPermisosGranularesCommandHandler(IAdministracionAccesosService servicio) => _servicio = servicio;

    public Task<OperacionResultadoDto> Handle(AsignarPermisosGranularesCommand request, CancellationToken ct)
        => _servicio.ActualizarPermisosUsuarioAsync(request.UsuarioId, request.Permisos, request.VersionMatriz, ct);
}
