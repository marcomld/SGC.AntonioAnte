using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;

public sealed record SolicitarCambioCorreoExcepcionalCommand(Guid Id, string CorreoEsperado,
    string NuevoCorreo, string Motivo, string Referencia, bool IdentidadVerificada, string Password, string CodigoTotp)
    : IRequest<EmisionCambioCorreoDto>
{
    public override string ToString() => nameof(SolicitarCambioCorreoExcepcionalCommand);
}
public sealed record ConsultarCambioCorreoExcepcionalQuery : IRequest<CambioCorreoPendienteDto>;
public sealed record ConfirmarCambioCorreoExcepcionalCommand(string Autorizacion, string Password, string CodigoTotp) : IRequest<bool>
{
    public override string ToString() => nameof(ConfirmarCambioCorreoExcepcionalCommand);
}
public sealed record CancelarCambioCorreoExcepcionalCommand : IRequest<bool>;

public sealed class CambioCorreoExcepcionalHandler :
    IRequestHandler<SolicitarCambioCorreoExcepcionalCommand, EmisionCambioCorreoDto>,
    IRequestHandler<ConsultarCambioCorreoExcepcionalQuery, CambioCorreoPendienteDto>,
    IRequestHandler<ConfirmarCambioCorreoExcepcionalCommand, bool>,
    IRequestHandler<CancelarCambioCorreoExcepcionalCommand, bool>
{
    private const string Proveedor = "SGC.Correo";
    private const string Nombre = "CambioExcepcional.v1";
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(15);
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly ICurrentUserService _actual;
    private readonly MfaTotpService _totp;
    private readonly IInvalidacionAutorizacionService _invalidacion;
    private readonly IEmailService _email;
    private readonly IDataProtector _protector;

    private sealed record Pendiente(int Version, Guid ActorId, string SelloActor, string SelloTitular,
        string CorreoAnterior, string NuevoCorreo, string HashCodigo, string Motivo, string Referencia,
        DateTimeOffset EmitidaUtc, DateTimeOffset ExpiraUtc, int Fallos)
    {
        public override string ToString() => nameof(Pendiente);
    }
    private sealed record Emision(int Estado, string? Anterior = null, string? Nuevo = null, string? Codigo = null)
    {
        public override string ToString() => nameof(Emision);
    }

    public CambioCorreoExcepcionalHandler(IAuthorizationTransactionExecutor executor, ICurrentUserService actual,
        MfaTotpService totp, IInvalidacionAutorizacionService invalidacion, IEmailService email,
        IDataProtectionProvider dataProtection)
    {
        _executor = executor; _actual = actual; _totp = totp; _invalidacion = invalidacion; _email = email;
        _protector = dataProtection.CreateProtector("SGC.Correo.CambioExcepcional.v1");
    }

    public async Task<EmisionCambioCorreoDto> Handle(SolicitarCambioCorreoExcepcionalCommand r, CancellationToken ct)
    {
        if (r.Id == Guid.Empty || !r.IdentidadVerificada || !CorreoValido(r.CorreoEsperado) ||
            !CorreoValido(r.NuevoCorreo) ||
            r.Motivo is not ("BUZON_INACCESIBLE" or "CAMBIO_INSTITUCIONAL" or "CORRECCION_ACTIVADA") ||
            !ReferenciaValida(r.Referencia) || !CredencialesValidas(r.Password, r.CodigoTotp))
            throw DatosInvalidos();

        var res = await _executor.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(db, manager, _actual, token);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, Permissions.Usuarios.CambiarCorreo);
            if (actor.Id == r.Id || !await manager.IsInRoleAsync(actor, "SuperAdmin") ||
                await _totp.ConsultarEstadoAsync(manager, actor, token) != EstadoTotpCuenta.Activo)
                throw Denegado();

            var u = await manager.FindByIdAsync(r.Id.ToString("D")) ?? throw Denegado();
            await ExigirTitularAsync(manager, u, token);
            if (!string.Equals(u.Email, r.CorreoEsperado, StringComparison.Ordinal))
                throw Conflicto("El correo registrado cambió. Consulta nuevamente el perfil.");
            await ExigirCorreoDisponibleAsync(manager, u, r.NuevoCorreo, token);

            var anterior = await LeerAsync(manager, u);
            if (anterior != null && anterior.EmitidaUtc.AddMinutes(2) > DateTimeOffset.UtcNow)
                throw new AuthException(AuthErrorCodes.LimiteSolicitudes, "Espera dos minutos antes de emitir otra autorización.", 429);
            var estado = await ReautenticarAsync(db, manager, actor, r.Password, r.CodigoTotp, u.Id, token);
            if (estado != 200) return new Emision(estado);

            var codigo = NuevoCodigo();
            var ahora = DateTimeOffset.UtcNow;
            await GuardarAsync(manager, u, new Pendiente(1, actor.Id, actor.SecurityStamp!, u.SecurityStamp!,
                u.Email!, r.NuevoCorreo, Hash(codigo), r.Motivo, r.Referencia, ahora, ahora.Add(Vigencia), 0));
            Auditar(db, actor.Id, u.Id, AuditActions.CambioCorreoExcepcionalSolicitado,
                $"Solicitud excepcional; motivo: {r.Motivo}; referencia: {r.Referencia}. El correo anterior sigue vigente.");
            return new Emision(200, u.Email, r.NuevoCorreo, codigo);
        }, ct);
        ExigirReautenticacion(res.Estado);

        // No revelar la autorización al administrador. SMTP después del commit.
        var nuevo = await EnviarAsync(res.Nuevo!, "SGC Antonio Ante - confirma tu cambio de correo",
            "<p>Sistemas ha iniciado una solicitud excepcional de cambio de correo para tu cuenta.</p>" +
            "<p>Entra al SGC por su dirección habitual, abre Mi perfil y confirma el cambio con tu contraseña y aplicación autenticadora.</p>" +
            $"<p>Autorización de un solo uso (15 minutos): <strong>{res.Codigo}</strong></p>" +
            "<p>No compartas este código ni tus credenciales. Si no solicitaste el cambio, contacta a Sistemas.</p>");
        var aviso = await EnviarAsync(res.Anterior!, "SGC Antonio Ante - solicitud de cambio de correo",
            "<p>Se ha solicitado una sustitución excepcional del correo de tu cuenta. Todavía no se ha cambiado.</p>" +
            "<p>Si no reconoces esta solicitud, cancélala desde Mi perfil y contacta inmediatamente a Sistemas.</p>");
        return new EmisionCambioCorreoDto { EnvioNuevoAceptado = nuevo, AvisoAnteriorAceptado = aviso };
    }

    public Task<CambioCorreoPendienteDto> Handle(ConsultarCambioCorreoExcepcionalQuery r, CancellationToken ct)
        => _executor.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var u = await ExigirSesionTitularAsync(db, manager, token);
            var p = await LeerAsync(manager, u);
            if (!EsVigente(p, u) || !await EmisorVigenteAsync(manager, p!, token))
                return new CambioCorreoPendienteDto();
            return new CambioCorreoPendienteDto { Pendiente = true, NuevoCorreo = p!.NuevoCorreo, ExpiraUtc = p.ExpiraUtc };
        }, ct);

    public async Task<bool> Handle(ConfirmarCambioCorreoExcepcionalCommand r, CancellationToken ct)
    {
        if (!CredencialesValidas(r.Password, r.CodigoTotp) || !CodigoValido(r.Autorizacion))
            throw DatosInvalidos();
        var res = await _executor.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var u = await ExigirSesionTitularAsync(db, manager, token);
            var p = await LeerAsync(manager, u);
            if (!EsVigente(p, u) || !await EmisorVigenteAsync(manager, p!, token))
                return new Emision(410);
            if (!Iguales(p!.HashCodigo, Hash(r.Autorizacion)))
            {
                await GuardarAsync(manager, u, p with { Fallos = p.Fallos + 1 });
                Auditar(db, u.Id, u.Id, AuditActions.CambioCorreoExcepcionalRechazado, "Autorización de correo rechazada.");
                return new Emision(400);
            }
            await ExigirCorreoDisponibleAsync(manager, u, p.NuevoCorreo, token);
            var estado = await ReautenticarAsync(db, manager, u, r.Password, r.CodigoTotp, u.Id, token);
            if (estado != 200) return new Emision(estado);

            // Solo una prueba del buzón nuevo Y reautenticación del titular
            // habilita el cambio. No desactivar MFA ni establecer otra contraseña.
            ExigirIdentity(await manager.SetEmailAsync(u, p.NuevoCorreo));
            u.EmailConfirmed = true;
            ExigirIdentity(await manager.UpdateAsync(u));
            await EliminarAsync(manager, u);
            await _totp.EliminarCambioAsync(manager, u);
            await _invalidacion.PrepararInvalidacionAsync(db, manager, u, MotivosRevocacionSesion.CambioCorreo, token);
            Auditar(db, u.Id, u.Id, AuditActions.CambioCorreoExcepcionalConfirmado,
                $"Buzón nuevo acreditado por el titular; referencia: {p.Referencia}. Sesiones invalidadas.");
            return new Emision(200, p.CorreoAnterior, p.NuevoCorreo);
        }, ct);
        if (res.Estado == 410)
            throw new AuthException("CAMBIO_CORREO_EXPIRADO", "La autorización no está vigente. Solicita una nueva a Sistemas.", 410);
        ExigirReautenticacion(res.Estado);
        // Resultado del cambio ya confirmado: no convertir una falla SMTP en
        // un supuesto fracaso de la transacción ni repetir el cambio.
        await EnviarAsync(res.Anterior!, "SGC Antonio Ante - cambio de correo confirmado",
            "<p>Se ha confirmado la sustitución del correo de tu cuenta SGC. Si no reconoces este cambio, contacta a Sistemas inmediatamente.</p>");
        await EnviarAsync(res.Nuevo!, "SGC Antonio Ante - nuevo correo confirmado",
            "<p>Tu nuevo correo ha sido verificado. Inicia sesión nuevamente con la misma cédula, contraseña y autenticador.</p>");
        return true;
    }

    public Task<bool> Handle(CancelarCambioCorreoExcepcionalCommand r, CancellationToken ct)
        => _executor.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var u = await ExigirSesionTitularAsync(db, manager, token);
            if (await manager.GetAuthenticationTokenAsync(u, Proveedor, Nombre) != null)
            {
                await EliminarAsync(manager, u);
                Auditar(db, u.Id, u.Id, AuditActions.CambioCorreoExcepcionalCancelado, "Solicitud cancelada por el titular.");
            }
            return true;
        }, ct);

    private async Task<Usuario> ExigirSesionTitularAsync(IApplicationDbContext db, UserManager<Usuario> manager, CancellationToken ct)
    {
        if (_actual.UsuarioIdGuid is not Guid id || id == Guid.Empty || _actual.SesionId is not Guid sid || sid == Guid.Empty)
            throw SesionInvalida();
        var u = await manager.FindByIdAsync(id.ToString("D")) ?? throw SesionInvalida();
        await ExigirTitularAsync(manager, u, ct);
        if (!await db.SesionesUsuario.AsNoTracking().AnyAsync(s => s.Id == sid && s.UsuarioId == id &&
                s.FechaRevocacion == null && s.FechaExpiracion > DateTime.UtcNow && s.SecurityStamp == u.SecurityStamp, ct))
            throw SesionInvalida();
        return u;
    }

    private async Task ExigirTitularAsync(UserManager<Usuario> manager, Usuario u, CancellationToken ct)
    {
        if (u.Id == Guid.Empty || !u.EstadoActivo || !u.EmailConfirmed || !CorreoValido(u.Email) ||
            string.IsNullOrWhiteSpace(u.SecurityStamp) || !await manager.HasPasswordAsync(u) ||
            await manager.IsLockedOutAsync(u) || await manager.IsInRoleAsync(u, "SuperAdmin") ||
            await manager.IsInRoleAsync(u, "AdminSistemas") ||
            await _totp.ConsultarEstadoAsync(manager, u, ct) != EstadoTotpCuenta.Activo)
            throw Denegado();
    }

    private async Task<bool> EmisorVigenteAsync(UserManager<Usuario> manager, Pendiente p, CancellationToken ct)
    {
        var a = await manager.FindByIdAsync(p.ActorId.ToString("D"));
        return a != null && a.EstadoActivo && a.EmailConfirmed && CorreoValido(a.Email)
            && string.Equals(a.SecurityStamp, p.SelloActor, StringComparison.Ordinal)
            && await manager.HasPasswordAsync(a) && !await manager.IsLockedOutAsync(a)
            && await manager.IsInRoleAsync(a, "SuperAdmin")
            && await _totp.ConsultarEstadoAsync(manager, a, ct) == EstadoTotpCuenta.Activo;
    }

    private static async Task ExigirCorreoDisponibleAsync(UserManager<Usuario> manager, Usuario u, string nuevo, CancellationToken ct)
    {
        if (!CorreoValido(nuevo)) throw DatosInvalidos();
        var normalizado = manager.NormalizeEmail(nuevo);
        if (string.IsNullOrWhiteSpace(normalizado) ||
            string.Equals(normalizado, manager.NormalizeEmail(u.Email), StringComparison.Ordinal) ||
            await manager.Users.AsNoTracking().AnyAsync(x => x.Id != u.Id && x.NormalizedEmail == normalizado, ct))
            throw Conflicto("El nuevo correo no está disponible o coincide con el actual.");
    }

    private async Task<int> ReautenticarAsync(IApplicationDbContext db, UserManager<Usuario> manager,
        Usuario u, string password, string codigo, Guid destino, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(u.PasswordHash) ||
            manager.PasswordHasher.VerifyHashedPassword(u, u.PasswordHash, password) == PasswordVerificationResult.Failed)
        {
            if (await manager.GetLockoutEnabledAsync(u)) ExigirIdentity(await manager.AccessFailedAsync(u));
            Auditar(db, u.Id, destino, AuditActions.CambioCorreoExcepcionalRechazado, "Reautenticación rechazada.");
            return await manager.IsLockedOutAsync(u) ? 423 : 400;
        }
        var prueba = new MfaPruebaPrimaria(u.Id, Guid.NewGuid(), u.SecurityStamp!, DateTimeOffset.UtcNow.AddMinutes(5));
        var result = await _totp.VerificarAsync(db, manager, u, prueba, codigo, ct);
        if (result != ResultadoTotp.Valido)
            return result is ResultadoTotp.Bloqueado or ResultadoTotp.IntentosAgotados ? 429 : 400;
        ExigirIdentity(await manager.ResetAccessFailedCountAsync(u));
        return 200;
    }

    private static bool EsVigente(Pendiente? p, Usuario u) => p != null && p.Fallos < 5 &&
        p.ActorId != u.Id && p.ExpiraUtc > DateTimeOffset.UtcNow &&
        string.Equals(p.SelloTitular, u.SecurityStamp, StringComparison.Ordinal) &&
        string.Equals(p.CorreoAnterior, u.Email, StringComparison.Ordinal);

    private async Task<Pendiente?> LeerAsync(UserManager<Usuario> manager, Usuario u)
    {
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, Nombre);
        if (valor == null) return null;
        try
        {
            var p = JsonSerializer.Deserialize<Pendiente>(_protector.CreateProtector(u.Id.ToString("D")).Unprotect(valor));
            if (p == null || p.Version != 1 || p.ActorId == Guid.Empty ||
                string.IsNullOrWhiteSpace(p.SelloActor) || string.IsNullOrWhiteSpace(p.SelloTitular) ||
                !CorreoValido(p.CorreoAnterior) || !CorreoValido(p.NuevoCorreo) || p.HashCodigo?.Length != 64 ||
                p.Fallos is < 0 or > 5 || p.EmitidaUtc > DateTimeOffset.UtcNow || p.ExpiraUtc != p.EmitidaUtc.Add(Vigencia) ||
                p.Motivo is not ("BUZON_INACCESIBLE" or "CAMBIO_INSTITUCIONAL" or "CORRECCION_ACTIVADA") || !ReferenciaValida(p.Referencia))
                throw Conflicto("El estado de la autorización requiere revisión.");
            return p;
        }
        catch (CryptographicException) { throw Conflicto("El estado de la autorización requiere revisión."); }
        catch (JsonException) { throw Conflicto("El estado de la autorización requiere revisión."); }
    }

    private Task GuardarAsync(UserManager<Usuario> manager, Usuario u, Pendiente p) =>
        GuardarTokenAsync(manager, u, _protector.CreateProtector(u.Id.ToString("D")).Protect(JsonSerializer.Serialize(p)));
    private static async Task GuardarTokenAsync(UserManager<Usuario> manager, Usuario u, string valor) =>
        ExigirIdentity(await manager.SetAuthenticationTokenAsync(u, Proveedor, Nombre, valor));
    private static async Task EliminarAsync(UserManager<Usuario> manager, Usuario u) =>
        ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(u, Proveedor, Nombre));

    private async Task<bool> EnviarAsync(string correo, string asunto, string html)
    {
        try { await _email.EnviarCorreoAsync(correo, asunto, html); return true; }
        catch (Exception) { return false; }
    }

    internal static bool CorreoValido(string? v) => !string.IsNullOrWhiteSpace(v) && v.Length <= 256 &&
        v == v.Trim() && !v.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) &&
        new EmailAddressAttribute().IsValid(v) && System.Net.Mail.MailAddress.TryCreate(v, out var direccion) &&
        string.Equals(direccion.Address, v, StringComparison.Ordinal);
    private static bool ReferenciaValida(string? v) => v != null && Regex.IsMatch(v, @"\A[A-Za-z0-9][A-Za-z0-9/_-]{3,39}\z");
    private static bool CredencialesValidas(string? p, string? c) => !string.IsNullOrEmpty(p) && p.Length <= 256 &&
        c != null && Regex.IsMatch(c, @"\A[0-9]{6}\z");
    internal static bool CodigoValido(string? v) => v != null && Regex.IsMatch(v, @"\A[A-Za-z0-9_-]{42}[AEIMQUYcgkosw048]\z");
    private static string NuevoCodigo()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        try { return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_'); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private static string Hash(string v) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(v)));
    private static bool Iguales(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    private void Auditar(IApplicationDbContext db, Guid actor, Guid destino, string accion, string detalle) =>
        db.Auditorias.Add(new Auditoria { UsuarioId = actor, Entidad = "Usuario", EntidadId = destino.ToString("D"),
            Accion = accion, DatosAdicionales = AuditDetail.Verificado(detalle), DireccionIp = _actual.IpAddress,
            Navegador = _actual.UserAgent, FechaCreacion = DateTime.UtcNow });

    private static void ExigirIdentity(IdentityResult r)
    {
        if (r.Succeeded) return;
        if (r.Errors.Any(e => e.Code is "ConcurrencyFailure" or "DuplicateEmail"))
            throw Conflicto("La cuenta cambió o el correo no está disponible.");
        throw new InvalidOperationException("No se pudo actualizar la seguridad de la cuenta.");
    }
    private static void ExigirReautenticacion(int estado)
    {
        if (estado == 200) return;
        if (estado == 423) throw new AuthException(AuthErrorCodes.CuentaBloqueada, "La cuenta está bloqueada temporalmente.", 423);
        if (estado == 429) throw new AuthException(AuthErrorCodes.LimiteSolicitudes, "Inténtalo nuevamente más tarde.", 429);
        throw new AuthException("CAMBIO_CORREO_NO_ACEPTADO", "No se pudo confirmar la autorización. Comprueba los datos y usa un código nuevo de tu autenticador.", 400);
    }
    private static AuthException DatosInvalidos() => new(AuthErrorCodes.ValidacionFallida, "Los datos del cambio de correo no son válidos.", 400);
    private static AuthException Denegado() => new(AuthErrorCodes.AccesoDenegado, "La cuenta requiere otro procedimiento de cambio de correo.", 403);
    private static AuthException Conflicto(string mensaje) => new(AuthErrorCodes.ConflictoConcurrencia, mensaje, 409);
    private static AuthException SesionInvalida() => new(AuthErrorCodes.SesionRevocada, "La sesión no está disponible.", 401);
}
