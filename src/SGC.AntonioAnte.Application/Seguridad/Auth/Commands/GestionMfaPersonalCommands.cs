using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands;

public sealed record MiPerfilQuery : IRequest<MiPerfilDto>;

public sealed record PrepararCambioMfaCommand(string Password, string Codigo, bool UsarCodigoRecuperacion)
    : IRequest<ConfiguracionCambioMfa>
{
    public override string ToString() => nameof(PrepararCambioMfaCommand);
}

public sealed record ConfirmarCambioMfaCommand(Guid CambioId, string Codigo)
    : IRequest<MfaCambioResultadoDto>
{
    public override string ToString() => nameof(ConfirmarCambioMfaCommand);
}

public sealed record CancelarCambioMfaCommand(Guid CambioId) : IRequest<bool>;

public sealed record RenovarCodigosMfaCommand(string Password, string Codigo) : IRequest<MfaCambioResultadoDto>
{
    public override string ToString() => nameof(RenovarCodigosMfaCommand);
}

// No enviar este contrato directamente al cliente; la API genera el QR local.
public sealed record ConfiguracionCambioMfa(Guid CambioId, string ClaveManual, string UriOtpauth, DateTimeOffset ExpiraUtc)
{
    public override string ToString() => nameof(ConfiguracionCambioMfa);
}

public sealed class PrepararCambioMfaCommandValidator : AbstractValidator<PrepararCambioMfaCommand>
{
    public PrepararCambioMfaCommandValidator()
    {
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Codigo).NotEmpty().MaximumLength(64);
    }
}
public sealed class ConfirmarCambioMfaCommandValidator : AbstractValidator<ConfirmarCambioMfaCommand>
{
    public ConfirmarCambioMfaCommandValidator()
    {
        RuleFor(x => x.CambioId).NotEmpty();
        RuleFor(x => x.Codigo).NotEmpty().Length(6);
    }
}
public sealed class RenovarCodigosMfaCommandValidator : AbstractValidator<RenovarCodigosMfaCommand>
{
    public RenovarCodigosMfaCommandValidator()
    {
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Codigo).NotEmpty().MaximumLength(64);
    }
}

public sealed class GestionMfaPersonalHandler : IRequestHandler<MiPerfilQuery, MiPerfilDto>,
    IRequestHandler<PrepararCambioMfaCommand, ConfiguracionCambioMfa>,
    IRequestHandler<ConfirmarCambioMfaCommand, MfaCambioResultadoDto>,
    IRequestHandler<RenovarCodigosMfaCommand, MfaCambioResultadoDto>,
    IRequestHandler<CancelarCambioMfaCommand, bool>
{
    private readonly ISecurityTransactionExecutor _executor;
    private readonly ICurrentUserService _current;
    private readonly MfaTotpService _totp;
    private readonly MfaRecuperacionService _recuperacion;
    private readonly IInvalidacionAutorizacionService _invalidacion;
    private readonly IEmailService _email;

    public GestionMfaPersonalHandler(ISecurityTransactionExecutor executor, ICurrentUserService current,
        MfaTotpService totp, MfaRecuperacionService recuperacion, IInvalidacionAutorizacionService invalidacion,
        IEmailService email)
    {
        _executor = executor; _current = current; _totp = totp; _recuperacion = recuperacion;
        _invalidacion = invalidacion; _email = email;
    }

    private (Guid Id, Guid Sid) Identidad()
    {
        if (_current.UsuarioIdGuid is not Guid id || id == Guid.Empty ||
            _current.SesionId is not Guid sid || sid == Guid.Empty)
            throw SesionInvalida();
        return (id, sid);
    }

    private static AuthException SesionInvalida() => new(AuthErrorCodes.SesionRevocada,
        "La sesión dejó de estar autorizada. Inicie nuevamente.", 401);

    private async Task<Usuario> ExigirSesionAsync(IApplicationDbContext db, UserManager<Usuario> manager,
        Guid id, Guid sid, CancellationToken ct)
    {
        var u = await manager.FindByIdAsync(id.ToString("D"));
        var sesion = await db.SesionesUsuario.AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == sid && s.UsuarioId == id, ct);
        if (u == null || !u.EstadoActivo || !u.EmailConfirmed ||
            string.IsNullOrWhiteSpace(u.Email) || string.IsNullOrWhiteSpace(u.SecurityStamp) ||
            sesion == null || sesion.FechaRevocacion.HasValue || sesion.FechaExpiracion <= DateTime.UtcNow ||
            !string.Equals(sesion.SecurityStamp, u.SecurityStamp, StringComparison.Ordinal) ||
            !await manager.HasPasswordAsync(u) || (await _totp.ConsultarEstadoAsync(manager, u, ct)) != EstadoTotpCuenta.Activo)
            throw SesionInvalida();
        if (await manager.IsLockedOutAsync(u))
            throw new AuthException(AuthErrorCodes.CuentaBloqueada, "La cuenta está bloqueada temporalmente.", 423);
        return u;
    }

    public Task<MiPerfilDto> Handle(MiPerfilQuery request, CancellationToken ct)
    {
        var (id, sid) = Identidad();
        return _executor.ExecuteAsync(id, async (db, manager, token) =>
        {
            var u = await ExigirSesionAsync(db, manager, id, sid, token);
            var departamento = await db.Departamentos.AsNoTracking().Where(x => x.Id == u.DepartamentoId)
                .Select(x => x.Nombre).SingleOrDefaultAsync(token);
            var lote = await _recuperacion.ConsultarLoteAsync(manager, u, token);
            return new MiPerfilDto
            {
                NombreUsuario = u.UserName ?? string.Empty, Identificacion = u.Identificacion, Nombres = u.Nombres, Apellidos = u.Apellidos,
                Email = u.Email!, Departamento = departamento, Roles = (await manager.GetRolesAsync(u)).ToArray(),
                CorreoConfirmado = u.EmailConfirmed, MfaActivo = true,
                CodigosDisponibles = lote.Disponibles, CodigosTotales = lote.Total
            };
        }, ct);
    }

    private async Task<(int Estado, MfaPruebaPrimaria Prueba)> ReautenticarAsync(
        IApplicationDbContext db, UserManager<Usuario> manager, Usuario u,
        string password, string codigo, bool respaldo, CancellationToken ct)
    {
        // Evitar rehash/actualización de sello antes de validar el segundo factor.
        var prueba = new MfaPruebaPrimaria(u.Id, Guid.NewGuid(), u.SecurityStamp!, DateTimeOffset.UtcNow.AddMinutes(5));
        if (string.IsNullOrEmpty(u.PasswordHash) ||
            manager.PasswordHasher.VerifyHashedPassword(u, u.PasswordHash, password) == PasswordVerificationResult.Failed)
        {
            if (await manager.GetLockoutEnabledAsync(u))
                ExigirIdentity(await manager.AccessFailedAsync(u));
            Auditar(db, u.Id, AuditActions.MfaCambioReautenticacionFallida, "Reautenticación de gestión MFA rechazada.");
            return (await manager.IsLockedOutAsync(u) ? 423 : 400, prueba);
        }
        var resultado = await _totp.VerificarAsync(db, manager, u, prueba, codigo, ct,
            respaldo ? _recuperacion : null);
        if (resultado != ResultadoTotp.Valido)
            return (resultado is ResultadoTotp.Bloqueado or ResultadoTotp.IntentosAgotados ? 429 : 400, prueba);
        ExigirIdentity(await manager.ResetAccessFailedCountAsync(u));
        return (200, prueba);
    }

    public async Task<ConfiguracionCambioMfa> Handle(PrepararCambioMfaCommand request, CancellationToken ct)
    {
        var (id, sid) = Identidad();
        var res = await _executor.ExecuteAsync<(int Estado, ConfiguracionCambioMfa? Config)>(id, async (db, manager, token) =>
        {
            var u = await ExigirSesionAsync(db, manager, id, sid, token);
            var (estado, prueba) = await ReautenticarAsync(db, manager, u, request.Password, request.Codigo,
                request.UsarCodigoRecuperacion, token);
            if (estado != 200) return (estado, null);
            var config = await _totp.PrepararCambioAsync(db, manager, u, sid, prueba, token);
            return (200, new ConfiguracionCambioMfa(prueba.DesafioId, config.ClaveManual,
                config.UriOtpauth, config.ExpiraUtc));
        }, ct);
        ExigirAceptado(res.Estado);
        return res.Config!;
    }

    public async Task<MfaCambioResultadoDto> Handle(ConfirmarCambioMfaCommand request, CancellationToken ct)
    {
        var (id, sid) = Identidad();
        var res = await _executor.ExecuteAsync<(int Estado, string? Email)>(id, async (db, manager, token) =>
        {
            var u = await ExigirSesionAsync(db, manager, id, sid, token);
            var resultado = await _totp.ConfirmarCambioAsync(db, manager, u, sid, request.CambioId,
                request.Codigo, _recuperacion, token);
            if (resultado != ResultadoTotp.Valido)
                return (resultado is ResultadoTotp.Bloqueado or ResultadoTotp.IntentosAgotados ? 429 : 400, null);
            return (200, u.Email);
        }, ct);
        ExigirAceptado(res.Estado);
        return await NotificarAsync(res.Email!, "Se ha sustituido el autenticador de tu cuenta SGC.");
    }

    public Task<bool> Handle(CancelarCambioMfaCommand request, CancellationToken ct)
    {
        var (id, sid) = Identidad();
        if (request.CambioId == Guid.Empty) throw new AuthException("MFA_CAMBIO_INVALIDO", "Cambio no válido.", 400);
        return _executor.ExecuteAsync(id, async (db, manager, token) =>
        {
            var u = await ExigirSesionAsync(db, manager, id, sid, token);
            await _totp.CancelarCambioAsync(db, manager, u, sid, request.CambioId, token);
            return true;
        }, ct);
    }

    public async Task<MfaCambioResultadoDto> Handle(RenovarCodigosMfaCommand request, CancellationToken ct)
    {
        var (id, sid) = Identidad();
        var res = await _executor.ExecuteAsync<(int Estado, string? Email)>(id, async (db, manager, token) =>
        {
            var u = await ExigirSesionAsync(db, manager, id, sid, token);
            // Regeneración requiere el autenticador (no código de respaldo).
            var (estado, _) = await ReautenticarAsync(db, manager, u, request.Password, request.Codigo, false, token);
            if (estado != 200) return (estado, null);
            await _totp.EliminarCambioAsync(manager, u);
            await _recuperacion.InvalidarLoteAsync(manager, u, token);
            await _invalidacion.PrepararInvalidacionAsync(db, manager, u, MotivosRevocacionSesion.MfaRenovacionCodigos, token);
            Auditar(db, id, AuditActions.MfaCodigosRenovacionSolicitada, "Lote anterior invalidado; nueva emisión requiere login TOTP.");
            return (200, u.Email);
        }, ct);
        ExigirAceptado(res.Estado);
        return await NotificarAsync(res.Email!, "Se han invalidado los códigos de recuperación de tu cuenta SGC.");
    }

    // Los intentos y auditorías ya están confirmados antes de convertir a HTTP error.
    private static void ExigirAceptado(int estado)
    {
        if (estado == 200) return;
        if (estado == 429) throw new AuthException("MFA_INTENTOS_AGOTADOS", "Límite de intentos MFA. Intente más tarde.", 429);
        if (estado == 423) throw new AuthException(AuthErrorCodes.CuentaBloqueada, "La cuenta está bloqueada temporalmente.", 423);
        throw new AuthException("MFA_CODIGO_INVALIDO", "La credencial no fue aceptada. Verifique los datos; si usó TOTP, espere el siguiente código.", 400);
    }

    // Después del commit. El correo nunca lleva claves, QR o códigos. Un fallo
    // SMTP no deshace el cambio ni lo convierte en una operación fallida.
    private async Task<MfaCambioResultadoDto> NotificarAsync(string email, string mensaje)
    {
        try
        {
            await _email.EnviarCorreoAsync(email, "Cambio de seguridad - SGC Antonio Ante",
                $"<p>{mensaje}</p><p>Si no reconoces esta operación, contacta inmediatamente a Sistemas.</p>");
            return new MfaCambioResultadoDto { NotificacionConfirmada = true };
        }
        catch (Exception) { return new MfaCambioResultadoDto { NotificacionConfirmada = false }; }
    }

    private static void ExigirIdentity(IdentityResult res)
    {
        if (res.Succeeded) return;
        if (res.Errors.Any(x => x.Code == "ConcurrencyFailure"))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia, "La cuenta cambió durante la operación.", 409);
        throw new InvalidOperationException("No se pudo actualizar la seguridad.");
    }

    private void Auditar(IApplicationDbContext db, Guid id, string accion, string detalle) =>
        db.Auditorias.Add(new Auditoria
        {
            UsuarioId = id, Accion = accion, Entidad = "Usuario", EntidadId = id.ToString("D"),
            DatosAdicionales = AuditDetail.Verificado(detalle), DireccionIp = _current.IpAddress,
            Navegador = _current.UserAgent, FechaCreacion = DateTime.UtcNow
        });
}
