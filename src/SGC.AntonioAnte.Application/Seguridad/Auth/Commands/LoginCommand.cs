using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Shared.Validaciones.Seguridad;
using System.Linq;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands;

public record LoginCommand(string Identificacion, string Password, bool Recordarme) : IRequest<InicioMfaResultado>
{
    public override string ToString() => nameof(LoginCommand);
}

public class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Identificacion).NotEmpty().WithMessage("Debe proporcionar la cédula o el nombre de usuario.")
            .MaximumLength(50).WithMessage("La cédula o el nombre de usuario supera la longitud permitida.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Debe proporcionar la contraseña.")
            .MaximumLength(256).WithMessage("La contraseña supera la longitud permitida.");
    }
}

public class LoginCommandHandler : IRequestHandler<LoginCommand, InicioMfaResultado>
{
    private readonly UserManager<Usuario> _userManager;
    private readonly MfaDesafioService _desafios;
    private readonly IDummyPasswordVerifier _dummyVerifier;
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ISecurityTransactionExecutor _executor;

    public LoginCommandHandler(UserManager<Usuario> userManager, MfaDesafioService desafios,
        IDummyPasswordVerifier dummyVerifier, IApplicationDbContext context,
        ICurrentUserService currentUserService, ISecurityTransactionExecutor executor)
    {
        _userManager = userManager; _desafios = desafios; _dummyVerifier = dummyVerifier;
        _context = context; _currentUserService = currentUserService; _executor = executor;
    }

    public async Task<InicioMfaResultado> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var nombre = request.Identificacion.Trim();
        var candidato = await ResolverCuentaAsync(_userManager, nombre, cancellationToken);
        if (candidato == null)
        {
            _dummyVerifier.Verificar(request.Password);
            Auditar(_context, null, AuditActions.LoginFallido, "Credenciales incorrectas.");
            await _context.SaveChangesAsync(cancellationToken);
            throw CredencialesInvalidas();
        }

        var resultado = await _executor.ExecuteAsync<(InicioMfaResultado? Desafio, Exception? Error)>(
            candidato.Id, async (context, manager, ct) =>
        {
            var usuario = await ResolverCuentaAsync(manager, nombre, ct);
            if (usuario == null || usuario.Id != candidato.Id || !await manager.HasPasswordAsync(usuario))
            {
                _dummyVerifier.Verificar(request.Password);
                Auditar(context, usuario?.Id == candidato.Id ? candidato.Id : null,
                    AuditActions.LoginFallido, "Credenciales incorrectas.");
                return (null, CredencialesInvalidas());
            }

            if (await manager.IsLockedOutAsync(usuario))
            {
                _dummyVerifier.Verificar(request.Password);
                Auditar(context, usuario.Id, AuditActions.CuentaBloqueadaConsulta, "Acceso rechazado por bloqueo vigente.");
                return (null, CrearExcepcionBloqueo(usuario));
            }

            if (!await manager.CheckPasswordAsync(usuario, request.Password))
            {
                if (await manager.GetLockoutEnabledAsync(usuario))
                    ComprobarResultadoIdentity(await manager.AccessFailedAsync(usuario));
                if (await manager.IsLockedOutAsync(usuario))
                {
                    Auditar(context, usuario.Id, AuditActions.CuentaBloqueada, "Se alcanzó el límite de intentos fallidos.");
                    return (null, CrearExcepcionBloqueo(usuario));
                }
                Auditar(context, usuario.Id, AuditActions.LoginFallido, "Credenciales incorrectas.");
                return (null, CredencialesInvalidas());
            }

            if (!usuario.EstadoActivo)
            {
                Auditar(context, usuario.Id, AuditActions.CuentaInactiva, "Acceso rechazado a funcionario inactivo.");
                return (null, new AuthException(AuthErrorCodes.CuentaInactiva,
                    "El acceso al sistema se encuentra deshabilitado.", 403));
            }
            if (!usuario.EmailConfirmed || string.IsNullOrWhiteSpace(usuario.Email))
            {
                Auditar(context, usuario.Id, AuditActions.LoginFallido, "Correo institucional ausente o pendiente de verificación.");
                return (null, new AuthException("CORREO_NO_VERIFICADO",
                    "Su correo institucional no está confirmado. Use «¿Olvidaste tu contraseña?» con su correo registrado para verificarlo y establecer una nueva contraseña. Si no tiene acceso a ese buzón, contacte a Sistemas.", 403));
            }
            ComprobarResultadoIdentity(await manager.ResetAccessFailedCountAsync(usuario));
            var desafio = await _desafios.EmitirAsync(context, manager, usuario, request.Recordarme, ct);
            return (new InicioMfaResultado(desafio.Credencial, desafio.VinculoNavegador,
                desafio.ExpiraUtc, desafio.RequiereEnrolamiento), null);
        }, cancellationToken);

        // Los rechazos previstos se lanzan después del commit de su auditoría y contador.
        if (resultado.Error != null) throw resultado.Error;
        // No emitir JWT ni cookie de renovación en el primer factor.
        return resultado.Desafio ?? throw CredencialesInvalidas();
    }

    // La cédula y el nombre de usuario tienen espacios de nombres disjuntos.
    // Nunca buscar por correo ni seleccionar arbitrariamente entre duplicados.
    internal static async Task<Usuario?> ResolverCuentaAsync(UserManager<Usuario> manager,
        string identificador, CancellationToken ct)
    {
        if (ReglasNombreUsuario.EsIdentificacion(identificador))
        {
            var candidatos = await manager.Users.Where(u => u.Identificacion == identificador)
                .Take(2).ToListAsync(ct);
            if (candidatos.Count != 1 ||
                !string.Equals(candidatos[0].Identificacion, identificador, StringComparison.Ordinal))
                return null;
            var u = candidatos[0];
            if (!ReglasNombreUsuario.EsNombrePersistidoValido(u.UserName, u.Identificacion) ||
                !string.Equals(u.NormalizedUserName, manager.NormalizeName(u.UserName), StringComparison.Ordinal))
                return null;
            // La cuenta también debe tener nombre normalizado inequívoco.
            return await manager.Users.CountAsync(x => x.NormalizedUserName == u.NormalizedUserName, ct) == 1
                ? u : null;
        }
        if (!ReglasNombreUsuario.EsValido(identificador)) return null;
        var normalizado = manager.NormalizeName(identificador);
        if (string.IsNullOrWhiteSpace(normalizado)) return null;
        var usuarios = await manager.Users.Where(x => x.NormalizedUserName == normalizado)
            .Take(2).ToListAsync(ct);
        if (usuarios.Count != 1) return null;
        var candidato = usuarios[0];
        if (!ReglasNombreUsuario.EsValido(candidato.UserName) ||
            !string.Equals(manager.NormalizeName(candidato.UserName), normalizado, StringComparison.Ordinal) ||
            !string.Equals(candidato.NormalizedUserName, normalizado, StringComparison.Ordinal) ||
            !ReglasNombreUsuario.EsIdentificacion(candidato.Identificacion))
            return null;
        return await manager.Users.CountAsync(x => x.Identificacion == candidato.Identificacion, ct) == 1
            ? candidato : null;
    }

    private static AuthException CredencialesInvalidas() => new(AuthErrorCodes.CredencialesInvalidas,
        "La cédula, el nombre de usuario o la contraseña son incorrectos.", 401);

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

    private void Auditar(IApplicationDbContext context, Guid? destino, string accion, string detalle)
    {
        context.Auditorias.Add(new Auditoria
        {
            UsuarioId = null, Accion = accion, Entidad = "Usuario", EntidadId = destino?.ToString(),
            DatosAdicionales = AuditDetail.Verificado(detalle),
            DireccionIp = _currentUserService.IpAddress, Navegador = _currentUserService.UserAgent,
            FechaCreacion = DateTime.UtcNow
        });
    }
}
