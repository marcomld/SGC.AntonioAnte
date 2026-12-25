using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Commands
{
    // 1. COMMAND
    public record CreateRolCommand(string Nombre, string Descripcion) : IRequest<OperacionResultadoDto>;

    // 2. VALIDATOR
    public class CreateRolCommandValidator : AbstractValidator<CreateRolCommand>
    {
        public CreateRolCommandValidator()
        {
            RuleFor(v => v.Nombre)
                .NotEmpty().WithMessage("El nombre del rol es obligatorio.")
                .MaximumLength(50).WithMessage("El nombre del rol no debe superar los 50 caracteres.");
            RuleFor(v => v.Descripcion)
                .NotEmpty().WithMessage("La descripción del rol es obligatoria.")
                .MaximumLength(250).WithMessage("La descripción no debe superar los 250 caracteres.");
        }
    }

    // 3. HANDLER
    public class CreateRolCommandHandler : IRequestHandler<CreateRolCommand, OperacionResultadoDto>
    {
        private readonly IAdministracionAccesosService _accesos;
        public CreateRolCommandHandler(IAdministracionAccesosService accesos) => _accesos = accesos;

        public Task<OperacionResultadoDto> Handle(CreateRolCommand request, CancellationToken cancellationToken)
            => _accesos.CrearRolAsync(request.Nombre, request.Descripcion, cancellationToken);
    }
}
