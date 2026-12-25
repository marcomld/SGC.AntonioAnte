using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using FluentValidation;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.DTOs.Common;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;

public record AsignarPermisoUsuarioCommand(Guid UsuarioId, string TipoClaim, string ValorClaim)
    : IRequest<OperacionResultadoDto>;

public class AsignarPermisoUsuarioCommandValidator : AbstractValidator<AsignarPermisoUsuarioCommand>
{
    public AsignarPermisoUsuarioCommandValidator()
    {
        RuleFor(x => x.UsuarioId).NotEmpty().WithMessage("Seleccione un funcionario.");
        RuleFor(x => x.TipoClaim).NotEmpty().WithMessage("Falta el tipo de permiso.");
        RuleFor(x => x.ValorClaim).NotEmpty().WithMessage("Falta el permiso.");
    }
}

public class AsignarPermisoUsuarioCommandHandler : IRequestHandler<AsignarPermisoUsuarioCommand, OperacionResultadoDto>
{
    private readonly IAdministracionAccesosService _servicio;
    public AsignarPermisoUsuarioCommandHandler(IAdministracionAccesosService servicio) => _servicio = servicio;
    public Task<OperacionResultadoDto> Handle(AsignarPermisoUsuarioCommand request, CancellationToken ct)
        => _servicio.AsignarPermisoUsuarioAsync(request.UsuarioId, request.TipoClaim, request.ValorClaim, ct);
}
