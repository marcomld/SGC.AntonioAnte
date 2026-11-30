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

    public record AsignarPermisosGranularesCommand(
        Guid UsuarioId,
        List<PermissionDto> Permisos
    ) : IRequest<OperacionResultadoDto>;

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class AsignarPermisosGranularesCommandValidator
        : AbstractValidator<AsignarPermisosGranularesCommand>
    {
        public AsignarPermisosGranularesCommandValidator()
        {
            RuleFor(v => v.UsuarioId)
                .NotEmpty()
                .WithMessage(
                    "El identificador del funcionario es obligatorio.");

            RuleFor(v => v.Permisos)
                .NotNull()
                .WithMessage(
                    "La lista de permisos no puede ser nula.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class AsignarPermisosGranularesCommandHandler
        : IRequestHandler<
            AsignarPermisosGranularesCommand,
            OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;

        public AsignarPermisosGranularesCommandHandler(
            IAdministracionAccesosService accesos)
        {
            _accesos = accesos;
        }

        public Task<OperacionResultadoDto> Handle(
            AsignarPermisosGranularesCommand request,
            CancellationToken cancellationToken)
        {
            return _accesos.ActualizarPermisosUsuarioAsync(
                request.UsuarioId,
                request.Permisos,
                cancellationToken);
        }
    }
}