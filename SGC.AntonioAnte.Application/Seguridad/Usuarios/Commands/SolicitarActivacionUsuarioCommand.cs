using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;

public record SolicitarActivacionUsuarioCommand(Guid Id) : IRequest<OperacionResultadoDto>
{
    internal bool EsAltaInicial { get; init; }
}

public class SolicitarActivacionUsuarioCommandValidator : AbstractValidator<SolicitarActivacionUsuarioCommand>
{
    public SolicitarActivacionUsuarioCommandValidator() => RuleFor(x => x.Id).NotEmpty();
}

public class SolicitarActivacionUsuarioCommandHandler : IRequestHandler<SolicitarActivacionUsuarioCommand, OperacionResultadoDto>
{
    private readonly ActivacionCuentaService _activacion;
    public SolicitarActivacionUsuarioCommandHandler(ActivacionCuentaService activacion) => _activacion = activacion;
    public Task<OperacionResultadoDto> Handle(SolicitarActivacionUsuarioCommand request, CancellationToken ct)
        => _activacion.SolicitarAdministrativaAsync(request.Id, request.EsAltaInicial, ct);
}
