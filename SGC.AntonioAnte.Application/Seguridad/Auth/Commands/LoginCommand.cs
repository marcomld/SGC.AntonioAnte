using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    public record LoginCommand(string Identificacion, string Password, bool Recordarme,
        string? RefreshTokenAnterior = null) : IRequest<ResultadoSesion>;

    public class LoginCommandValidator : AbstractValidator<LoginCommand>
    {
        public LoginCommandValidator()
        {
            RuleFor(x => x.Identificacion).NotEmpty().WithMessage("Debe proporcionar la identificación.")
                .MaximumLength(50).WithMessage("La identificación supera la longitud permitida.");
            RuleFor(x => x.Password).NotEmpty().WithMessage("Debe proporcionar la contraseña.")
                .MaximumLength(256).WithMessage("La contraseña supera la longitud permitida.");
        }
    }

    public class LoginCommandHandler : IRequestHandler<LoginCommand, ResultadoSesion>
    {
        private readonly UserManager<Usuario> _userManager;
        private readonly ISesionService _sesionService;
        private readonly IDummyPasswordVerifier _dummyVerifier;
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        public LoginCommandHandler(UserManager<Usuario> userManager, ISesionService sesionService,
            IDummyPasswordVerifier dummyVerifier, IApplicationDbContext context, ICurrentUserService currentUserService)
        {
            _userManager = userManager; _sesionService = sesionService; _dummyVerifier = dummyVerifier;
            _context = context; _currentUserService = currentUserService;
        }

        public async Task<ResultadoSesion> Handle(LoginCommand request, CancellationToken cancellationToken)
        {
            var usuario = await _userManager.FindByNameAsync(request.Identificacion.Trim());
            // Las cuentas sin contraseña no pueden autenticarse ni acumular bloqueo mediante intentos de login.
            // No revelar si la identificación corresponde a una cuenta pendiente de activación.
            if (usuario == null || !await _userManager.HasPasswordAsync(usuario))
            {
                _dummyVerifier.Verificar(request.Password);
                await RegistrarAuditoriaAsync(usuario?.Id, AuditActions.LoginFallido, "Credenciales incorrectas.", cancellationToken);
                throw CredencialesInvalidas();
            }
            var securityStamp = usuario.SecurityStamp ?? string.Empty;
            if (await _userManager.IsLockedOutAsync(usuario))
            {
                _dummyVerifier.Verificar(request.Password);
                throw CrearExcepcionBloqueo(usuario);
            }
            var passwordCorrecta = await _userManager.CheckPasswordAsync(usuario, request.Password);
            if (!passwordCorrecta)
            {
                ComprobarResultadoIdentity(await _userManager.AccessFailedAsync(usuario));
                if (await _userManager.IsLockedOutAsync(usuario))
                {
                    await RegistrarAuditoriaAsync(usuario.Id, AuditActions.CuentaBloqueada, "Se alcanzó el límite de intentos fallidos.", cancellationToken);
                    throw CrearExcepcionBloqueo(usuario);
                }
                await RegistrarAuditoriaAsync(usuario.Id, AuditActions.LoginFallido, "Credenciales incorrectas.", cancellationToken);
                throw CredencialesInvalidas();
            }
            if (!usuario.EstadoActivo)
            {
                await RegistrarAuditoriaAsync(usuario.Id, AuditActions.CuentaInactiva, "Acceso rechazado a funcionario inactivo.", cancellationToken);
                throw new AuthException(AuthErrorCodes.CuentaInactiva, "El acceso al sistema se encuentra deshabilitado.", 403);
            }
            // Identity no aplica automáticamente SignInOptions a nuestro login JWT personalizado.
            // Activar esta política antes del arranque limpio, una vez definido el bootstrap de cuentas privilegiadas.
            if (_userManager.Options.SignIn.RequireConfirmedEmail && !usuario.EmailConfirmed)
            {
                await RegistrarAuditoriaAsync(usuario.Id, AuditActions.LoginFallido, "Correo pendiente de verificación.", cancellationToken);
                throw new AuthException("CORREO_NO_VERIFICADO", "Verifique su correo mediante la opción de activación o recuperación de contraseña.", 403);
            }
            ComprobarResultadoIdentity(await _userManager.ResetAccessFailedCountAsync(usuario));
            if (usuario.SecurityStamp != securityStamp) securityStamp = usuario.SecurityStamp ?? string.Empty;
            return await _sesionService.CrearSesionAsync(usuario.Id, securityStamp, request.Recordarme,
                request.RefreshTokenAnterior, cancellationToken);
        }
        private static AuthException CredencialesInvalidas() => new(AuthErrorCodes.CredencialesInvalidas,
            "La identificación o contraseña son incorrectas.", 401);
        private static LoginBloqueadoException CrearExcepcionBloqueo(Usuario usuario)
        {
            var segundos = Math.Max(0, (int)Math.Ceiling(((usuario.LockoutEnd ?? DateTimeOffset.UtcNow) - DateTimeOffset.UtcNow).TotalSeconds));
            return new LoginBloqueadoException(segundos);
        }
        private static void ComprobarResultadoIdentity(IdentityResult resultado)
        {
            if (resultado.Succeeded) return;
            foreach (var error in resultado.Errors)
                if (error.Code == "ConcurrencyFailure") throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                    "Otra operación modificó el estado de la cuenta. Intente nuevamente.", 409);
            throw new InvalidOperationException("No se pudo actualizar el estado de autenticación.");
        }
        private async Task RegistrarAuditoriaAsync(Guid? usuarioId, string accion, string detalle, CancellationToken cancellationToken)
        {
            _context.Auditorias.Add(new Auditoria
            {
                UsuarioId = usuarioId, Accion = accion, Entidad = "Usuario", EntidadId = usuarioId?.ToString(),
                DatosAdicionales = detalle, DireccionIp = _currentUserService.IpAddress,
                Navegador = _currentUserService.UserAgent, FechaCreacion = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
