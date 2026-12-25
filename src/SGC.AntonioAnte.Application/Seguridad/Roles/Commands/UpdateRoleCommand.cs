using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Commands
{
    // 1. COMMAND (record posicional e inmutable)
    public record UpdateRolCommand(Guid Id, string Nombre, string Descripcion) : IRequest<OperacionResultadoDto>;

    // 2. VALIDATOR (FluentValidation)
    public class UpdateRolCommandValidator : AbstractValidator<UpdateRolCommand>
    {
        public UpdateRolCommandValidator()
        {
            RuleFor(v => v.Id)
                .NotEmpty().WithMessage("El identificador del rol es obligatorio.");

            RuleFor(v => v.Nombre)
                .NotEmpty().WithMessage("El nombre del rol es obligatorio.")
                .MaximumLength(50).WithMessage("El nombre del rol no debe superar los 50 caracteres.");

            RuleFor(v => v.Descripcion)
                .NotEmpty().WithMessage("La descripción del rol es obligatoria.")
                .MaximumLength(250).WithMessage("La descripción no debe superar los 250 caracteres.");
        }
    }

    // 3. HANDLER
    public class UpdateRolCommandHandler
    : IRequestHandler<
        UpdateRolCommand,
        OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;

        public UpdateRolCommandHandler(
            IAdministracionAccesosService accesos)
        {
            _accesos = accesos;
        }

        public Task<OperacionResultadoDto> Handle(
            UpdateRolCommand request,
            CancellationToken cancellationToken)
        {
            return _accesos.ActualizarRolAsync(
                request.Id,
                request.Nombre,
                request.Descripcion,
                cancellationToken);
        }
    }
}
