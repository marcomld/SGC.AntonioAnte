using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    // 1. COMMAND (record posicional e inmutable)
    public record AsignarPermisoUsuarioCommand(
        Guid UsuarioId,
        string TipoClaim,
        string ValorClaim
    ) : IRequest<OperacionResultadoDto>;

    // 2. VALIDATOR (FluentValidation)
    public class AsignarPermisoUsuarioCommandValidator : AbstractValidator<AsignarPermisoUsuarioCommand>
    {
        public AsignarPermisoUsuarioCommandValidator()
        {
            RuleFor(v => v.UsuarioId)
                .NotEmpty().WithMessage("El identificador del funcionario es obligatorio.");

            RuleFor(v => v.TipoClaim)
                .NotEmpty().WithMessage("El tipo de permiso (TipoClaim) es obligatorio.");

            RuleFor(v => v.ValorClaim)
                .NotEmpty().WithMessage("El valor del permiso (ValorClaim) es obligatorio.");
        }
    }

    // 3. HANDLER
    public class AsignarPermisoUsuarioCommandHandler
    : IRequestHandler<
        AsignarPermisoUsuarioCommand,
        OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;

        public AsignarPermisoUsuarioCommandHandler(
            IAdministracionAccesosService accesos)
        {
            _accesos = accesos;
        }

        public Task<OperacionResultadoDto> Handle(
            AsignarPermisoUsuarioCommand request,
            CancellationToken cancellationToken)
        {
            return _accesos.AsignarPermisoUsuarioAsync(
                request.UsuarioId,
                request.TipoClaim,
                request.ValorClaim,
                cancellationToken);
        }
    }
}