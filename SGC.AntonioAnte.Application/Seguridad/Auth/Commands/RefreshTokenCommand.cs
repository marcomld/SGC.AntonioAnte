using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record RefreshTokenCommand(
        string RefreshToken
    ) : IRequest<ResultadoSesion>;

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class RefreshTokenCommandValidator
        : AbstractValidator<RefreshTokenCommand>
    {
        public RefreshTokenCommandValidator()
        {
            RuleFor(x => x.RefreshToken)
                .NotEmpty()
                .WithMessage(
                    "La credencial de renovación es obligatoria.")
                .Length(43)
                .WithMessage(
                    "La credencial de renovación no es válida.")
                .Matches("^[A-Za-z0-9_-]{43}$")
                .WithMessage(
                    "La credencial de renovación no es válida.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class RefreshTokenCommandHandler
        : IRequestHandler<RefreshTokenCommand, ResultadoSesion>
    {
        private readonly ISesionService _sesionService;

        public RefreshTokenCommandHandler(
            ISesionService sesionService)
        {
            _sesionService = sesionService;
        }

        public Task<ResultadoSesion> Handle(
            RefreshTokenCommand request,
            CancellationToken cancellationToken)
        {
            return _sesionService.RenovarSesionAsync(
                request.RefreshToken,
                cancellationToken);
        }
    }
}