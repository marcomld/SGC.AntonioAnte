using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record AsignarPermisosRolCommand(
        Guid RolId,
        List<PermissionDto> Permisos
    ) : IRequest<OperacionResultadoDto>;

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class AsignarPermisosRolCommandValidator
        : AbstractValidator<AsignarPermisosRolCommand>
    {
        public AsignarPermisosRolCommandValidator()
        {
            RuleFor(v => v.RolId)
                .NotEmpty()
                .WithMessage(
                    "El identificador del rol es obligatorio.");

            RuleFor(v => v.Permisos)
                .NotNull()
                .WithMessage(
                    "La lista de permisos no puede ser nula.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class AsignarPermisosRolCommandHandler
        : IRequestHandler<
            AsignarPermisosRolCommand,
            OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;

        public AsignarPermisosRolCommandHandler(
            IAdministracionAccesosService accesos)
        {
            _accesos = accesos;
        }

        public Task<OperacionResultadoDto> Handle(
            AsignarPermisosRolCommand request,
            CancellationToken cancellationToken)
        {
            return _accesos.ActualizarPermisosRolAsync(
                request.RolId,
                request.Permisos,
                cancellationToken);
        }
    }
}