using MediatR;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using System.Threading;
using System.Threading.Tasks;
namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
public record LogoutCommand(string? RefreshToken = null) : IRequest<bool>
{
    public override string ToString() => nameof(LogoutCommand);
}
public class LogoutCommandHandler : IRequestHandler<LogoutCommand, bool>
{
    private readonly ISesionService _sesionService;
    private readonly ICurrentUserService _currentUserService;
    public LogoutCommandHandler(ISesionService sesionService, ICurrentUserService currentUserService)
    {
        _sesionService = sesionService;
        _currentUserService = currentUserService;
    }
    public async Task<bool> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
            return await _sesionService.RevocarSesionPorRefreshTokenAsync(request.RefreshToken,
                MotivosRevocacionSesion.Logout, cancellationToken);
        var usuarioId = _currentUserService.UsuarioIdGuid;
        var sesionId = _currentUserService.SesionId;
        if (usuarioId.HasValue && sesionId.HasValue)
            return await _sesionService.RevocarSesionAsync(usuarioId.Value, sesionId.Value,
                MotivosRevocacionSesion.Logout, cancellationToken);
        return false;
    }
}
