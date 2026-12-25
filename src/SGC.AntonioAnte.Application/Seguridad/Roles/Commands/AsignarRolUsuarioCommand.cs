using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Commands
{
    // 1. COMMAND (record posicional e inmutable)
    public record AsignarRolUsuarioCommand(Guid UsuarioId, string NombreRol) : IRequest<OperacionResultadoDto>;

    // 2. VALIDATOR (FluentValidation)
    public class AsignarRolUsuarioCommandValidator : AbstractValidator<AsignarRolUsuarioCommand>
    {
        public AsignarRolUsuarioCommandValidator()
        {
            RuleFor(v => v.UsuarioId)
                .NotEmpty().WithMessage("El identificador del funcionario es obligatorio.");

            RuleFor(v => v.NombreRol)
                .NotEmpty().WithMessage("El nombre del rol es obligatorio.");
        }
    }

    // 3. HANDLER
    public class AsignarRolUsuarioCommandHandler
    : IRequestHandler<
        AsignarRolUsuarioCommand,
        OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;

        public AsignarRolUsuarioCommandHandler(
            IAdministracionAccesosService accesos)
        {
            _accesos = accesos;
        }

        public Task<OperacionResultadoDto> Handle(
            AsignarRolUsuarioCommand request,
            CancellationToken cancellationToken)
        {
            return _accesos.CambiarRolUsuarioAsync(
                request.UsuarioId,
                request.NombreRol,
                true,
                cancellationToken);
        }
    }
}