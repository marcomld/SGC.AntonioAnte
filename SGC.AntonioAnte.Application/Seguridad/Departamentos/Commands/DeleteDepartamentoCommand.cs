using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;

namespace SGC.AntonioAnte.Application.Seguridad.Departamentos.Commands;

// Se conserva el contrato para referencias antiguas. No se autoriza el borrado por MediatR.
public record DeleteDepartamentoCommand(Guid Id) : IRequest<OperacionResultadoDto>;

public sealed class DeleteDepartamentoCommandValidator : AbstractValidator<DeleteDepartamentoCommand>
{
    public DeleteDepartamentoCommandValidator() => RuleFor(x => x.Id).NotEmpty();
}

public sealed class DeleteDepartamentoCommandHandler : IRequestHandler<DeleteDepartamentoCommand, OperacionResultadoDto>
{
    public Task<OperacionResultadoDto> Handle(DeleteDepartamentoCommand request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw new AuthException(AuthErrorCodes.AccesoDenegado,
            "No se permite eliminar departamentos. Utilice la desactivación.", 403);
    }
}
