using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Commands
{
    // 1. COMMAND (record posicional e inmutable)
    public record DeleteRolCommand(Guid Id) : IRequest<OperacionResultadoDto>;

    // 2. VALIDATOR
    public class DeleteRolCommandValidator : AbstractValidator<DeleteRolCommand>
    {
        public DeleteRolCommandValidator()
        {
            RuleFor(v => v.Id)
                .NotEmpty().WithMessage("El identificador del rol es obligatorio.");
        }
    }

    // 3. HANDLER
    public class DeleteRolCommandHandler
    : IRequestHandler<
        DeleteRolCommand,
        OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;

        public DeleteRolCommandHandler(
            IAdministracionAccesosService accesos)
        {
            _accesos = accesos;
        }

        public Task<OperacionResultadoDto> Handle(
            DeleteRolCommand request,
            CancellationToken cancellationToken)
        {
            return _accesos.EliminarRolAsync(
                request.Id,
                cancellationToken);
        }
    }
}