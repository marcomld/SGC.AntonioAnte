using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Services;

// 16.3.5A: infraestructura interna, sin endpoints ni emisión de sesiones.
// Siempre dentro del ejecutor de seguridad por usuario, con sus servicios
// del callback. El resultado satisfactorio solo habilita el siguiente paso
// dentro de ESA transacción. No utilizarlo como autorización reutilizable.
public sealed class MfaDesafioService
{
    private const string Proveedor = "SGC.Mfa";
    private const string Nombre = "Desafio.v1";
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(5);
    private readonly MfaTotpService _totp;
    private readonly MfaRecuperacionService _recuperacion;
    private readonly IDataProtector _protector;
    private readonly ICurrentUserService _current;

    private sealed record Estado(int Version, Guid Id, string HashCredencial,
        string HashVinculo, string Sello, DateTimeOffset ExpiraUtc,
        bool Enrolar, bool Recordarme, bool RecuperacionExcepcional = false, bool RecuperacionPrivilegiadaLocal = false)
    {
        public override string ToString() => nameof(Estado);
    }

    public MfaDesafioService(MfaTotpService totp, MfaRecuperacionService recuperacion, IDataProtectionProvider dataProtection,
        ICurrentUserService current)
    {
        _totp = totp;
        _recuperacion = recuperacion;
        _protector = dataProtection.CreateProtector("SGC.Mfa.Desafio.v1");
        _current = current;
    }

    // Invocar solamente después de CheckPasswordAsync correcto en el mismo
    // callback y tras finalizar las actualizaciones de Identity del primer factor.
    internal async Task<MfaDesafioEmitido> EmitirAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario usuario, bool recordarme, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await ExigirCuentaAsync(manager, usuario);
        var estadoTotp = await _totp.ConsultarEstadoAsync(manager, usuario, ct);
        var credencial = usuario.Id.ToString("N") + "." + NuevoSecreto();
        var vinculo = NuevoSecreto();
        var ahora = DateTimeOffset.UtcNow;
        var estado = new Estado(1, Guid.NewGuid(), Hash(credencial), Hash(vinculo),
            usuario.SecurityStamp!, ahora.Add(Vigencia),
            estadoTotp != EstadoTotpCuenta.Activo, recordarme);

        // Un desafío por funcionario: el anterior deja de estar autorizado.
        ExigirIdentity(await manager.SetAuthenticationTokenAsync(usuario, Proveedor, Nombre,
            Protector(usuario.Id).Protect(JsonSerializer.Serialize(estado))));
        Auditar(db, usuario.Id, AuditActions.MfaDesafioEmitido,
            "Primer factor acreditado; segundo factor pendiente.");
        return new MfaDesafioEmitido(credencial, vinculo, estado.ExpiraUtc, estado.Enrolar);
    }

    // El prefijo solo selecciona el bloqueo/usuario. NO autentica.
    internal static bool IntentarIdentificarUsuario(string? credencial, out Guid usuarioId)
    {
        usuarioId = Guid.Empty;
        if (credencial == null || credencial.Length != 76 || credencial[32] != '.' ||
            !EsSecretoValido(credencial.Substring(33))) return false;
        if (!Guid.TryParseExact(credencial.Substring(0, 32), "N", out var id) ||
            id == Guid.Empty || !string.Equals(credencial.Substring(0, 32), id.ToString("N"),
                StringComparison.Ordinal)) return false;
        usuarioId = id;
        return true;
    }

    private const string NombreRecuperacion = "RecuperacionExcepcional.v1";
    private static readonly TimeSpan VigenciaRecuperacion = TimeSpan.FromMinutes(15);
    private sealed record Autorizacion(int Version, string HashCodigo, string Sello, string Correo,
        DateTimeOffset EmitidaUtc, DateTimeOffset ExpiraUtc, int Fallos, bool PrivilegiadaLocal = false)
    {
        public override string ToString() => nameof(Autorizacion);
    }

    private IDataProtector ProtectorRecuperacion(Guid id) =>
        _protector.CreateProtector("RecuperacionExcepcional.v1").CreateProtector(id.ToString("D"));

    // Solo desde la transacción administrativa exclusiva, tras reautenticar al actor.
    internal Task ExigirDestinoRecuperableAsync(UserManager<Usuario> manager, Usuario u, CancellationToken ct) =>
        ExigirDestinoRecuperableSegunOrigenAsync(manager, u, false, ct);

    internal Task ExigirDestinoPrivilegiadoLocalAsync(UserManager<Usuario> manager, Usuario u, CancellationToken ct) =>
        ExigirDestinoRecuperableSegunOrigenAsync(manager, u, true, ct);

    private async Task ExigirDestinoRecuperableSegunOrigenAsync(UserManager<Usuario> manager, Usuario u,
        bool privilegiadaLocal, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // No responder 401 por una cuenta DESTINO no elegible: el actor administrativo
        // puede tener una sesión válida. El desafío, cuando existe, ya fue validado.
        if (u.Id == Guid.Empty || !u.EstadoActivo || !u.EmailConfirmed ||
            string.IsNullOrWhiteSpace(u.Email) || string.IsNullOrWhiteSpace(u.SecurityStamp) ||
            !await manager.HasPasswordAsync(u) || await manager.IsLockedOutAsync(u) ||
            (await manager.IsInRoleAsync(u, "SuperAdmin") || await manager.IsInRoleAsync(u, "AdminSistemas")) != privilegiadaLocal ||
            await _totp.ConsultarEstadoAsync(manager, u, ct) != EstadoTotpCuenta.Activo)
            throw new AuthException(AuthErrorCodes.AccesoDenegado, "Esta cuenta requiere otro procedimiento de recuperación.", 403);
    }

    internal async Task ExigirReenvioDisponibleAsync(UserManager<Usuario> manager, Usuario u)
    {
        var anterior = await LeerRecuperacionAsync(manager, u);
        if (anterior != null && anterior.EmitidaUtc.AddSeconds(120) > DateTimeOffset.UtcNow)
            throw new AuthException(AuthErrorCodes.LimiteSolicitudes, "Espere dos minutos antes de emitir otra autorización.", 429);
    }

    internal Task<string> EmitirRecuperacionAsync(UserManager<Usuario> manager, Usuario u, CancellationToken ct = default) =>
        EmitirRecuperacionSegunOrigenAsync(manager, u, false, ct);

    internal Task<string> EmitirRecuperacionPrivilegiadaLocalAsync(UserManager<Usuario> manager, Usuario u, CancellationToken ct = default) =>
        EmitirRecuperacionSegunOrigenAsync(manager, u, true, ct);

    private async Task<string> EmitirRecuperacionSegunOrigenAsync(UserManager<Usuario> manager, Usuario u, bool privilegiadaLocal, CancellationToken ct)
    {
        // Llamar DESPUÉS de rotar el sello de la cuenta.
        await ExigirDestinoRecuperableSegunOrigenAsync(manager, u, privilegiadaLocal, ct);
        var codigo = NuevoSecreto();
        var ahora = DateTimeOffset.UtcNow;
        var estado = new Autorizacion(1, Hash(codigo), u.SecurityStamp!, u.Email!, ahora,
            ahora.Add(VigenciaRecuperacion), 0, privilegiadaLocal);
        await GuardarRecuperacionAsync(manager, u, estado);
        return codigo;
    }

    private async Task<Autorizacion?> LeerRecuperacionAsync(UserManager<Usuario> manager, Usuario u)
    {
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, NombreRecuperacion);
        if (valor == null) return null;
        try
        {
            var r = JsonSerializer.Deserialize<Autorizacion>(ProtectorRecuperacion(u.Id).Unprotect(valor));
            if (r == null || r.Version != 1 || r.HashCodigo?.Length != 64 || r.Fallos < 0 || r.Fallos > 5 ||
                r.ExpiraUtc != r.EmitidaUtc.Add(VigenciaRecuperacion) || r.EmitidaUtc > DateTimeOffset.UtcNow ||
                string.IsNullOrWhiteSpace(r.Sello) || string.IsNullOrWhiteSpace(r.Correo))
                throw DesafioInvalido();
            return r;
        }
        catch (CryptographicException) { throw DesafioInvalido(); }
        catch (JsonException) { throw DesafioInvalido(); }
    }

    private async Task GuardarRecuperacionAsync(UserManager<Usuario> manager, Usuario u, Autorizacion r) =>
        ExigirIdentity(await manager.SetAuthenticationTokenAsync(u, Proveedor, NombreRecuperacion,
            ProtectorRecuperacion(u.Id).Protect(JsonSerializer.Serialize(r))));

    private async Task EliminarRecuperacionAsync(UserManager<Usuario> manager, Usuario u)
    {
        if (await manager.GetAuthenticationTokenAsync(u, Proveedor, NombreRecuperacion) != null)
            ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(u, Proveedor, NombreRecuperacion));
    }

    // El correo se verifica SIEMPRE junto al desafío obtenido con contraseña y cookie.
    // No devolver una sesión. Consumir la autorización y vincular la clave pendiente
    // al desafío en la misma transacción. Si se pierde la respuesta, solicitar otra.
    internal async Task<EnrolamientoTotp?> PrepararRecuperacionExcepcionalAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario usuario, string credencial, string vinculo, string codigo,
        CancellationToken ct)
    {
        var e = await LeerAutorizadoAsync(manager, usuario, credencial, vinculo);
        if (e.Enrolar || e.RecuperacionExcepcional) throw DesafioInvalido();
        var r = await LeerRecuperacionAsync(manager, usuario);
        var ahora = DateTimeOffset.UtcNow;
        if (r == null || r.ExpiraUtc <= ahora || r.Fallos >= 5 ||
            !string.Equals(r.Sello, usuario.SecurityStamp, StringComparison.Ordinal) ||
            !string.Equals(r.Correo, usuario.Email, StringComparison.Ordinal))
            return null;
        await ExigirDestinoRecuperableSegunOrigenAsync(manager, usuario, r.PrivilegiadaLocal, ct);
        if (!EsSecretoValido(codigo) || !Coincide(r.HashCodigo, codigo))
        {
            await GuardarRecuperacionAsync(manager, usuario, r with { Fallos = r.Fallos + 1 });
            Auditar(db, usuario.Id, AuditActions.MfaRecuperacionExcepcionalRechazada, "Autorización de recuperación no aceptada.");
            return null;
        }
        var expira = e.ExpiraUtc < r.ExpiraUtc ? e.ExpiraUtc : r.ExpiraUtc;
        var nuevo = e with { RecuperacionExcepcional = true, RecuperacionPrivilegiadaLocal = r.PrivilegiadaLocal, ExpiraUtc = expira };
        var configuracion = await _totp.PrepararCambioAsync(db, manager, usuario, e.Id, Prueba(usuario, nuevo), ct);
        await EliminarRecuperacionAsync(manager, usuario);
        ExigirIdentity(await manager.SetAuthenticationTokenAsync(usuario, Proveedor, Nombre,
            Protector(usuario.Id).Protect(JsonSerializer.Serialize(nuevo))));
        Auditar(db, usuario.Id, AuditActions.MfaRecuperacionExcepcionalAcreditada, "Autorización de correo consumida; autenticador nuevo pendiente.");
        return configuracion;
    }

    internal async Task<EnrolamientoTotp> PrepararEnrolamientoAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario usuario, string? credencial, string? vinculo,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAutorizadoAsync(manager, usuario, credencial, vinculo);
        if (!estado.Enrolar || estado.RecuperacionExcepcional) throw DesafioInvalido();
        return await _totp.PrepararEnrolamientoAsync(db, manager, usuario, Prueba(usuario, estado), ct);
    }

    internal async Task<MfaDesafioResultado> CompletarAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario usuario, string? credencial, string? vinculo,
        string? codigo, bool usarCodigoRecuperacion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAutorizadoAsync(manager, usuario, credencial, vinculo);
        var prueba = Prueba(usuario, estado);
        // El primer enrolamiento siempre acredita un TOTP nuevo.
        if ((estado.Enrolar || estado.RecuperacionExcepcional) && usarCodigoRecuperacion)
            throw new AuthException("MFA_CODIGO_INVALIDO", "Confirme primero el autenticador.", 400);
        if (estado.RecuperacionExcepcional)
            await ExigirDestinoRecuperableSegunOrigenAsync(manager, usuario, estado.RecuperacionPrivilegiadaLocal, ct);
        var resultado = estado.RecuperacionExcepcional
            ? await _totp.ConfirmarCambioAsync(db, manager, usuario, estado.Id, estado.Id, codigo ?? string.Empty, _recuperacion, ct)
            : estado.Enrolar
            ? await _totp.ConfirmarEnrolamientoAsync(db, manager, usuario, prueba, codigo, ct)
            : await _totp.VerificarAsync(db, manager, usuario, prueba, codigo, ct,
                usarCodigoRecuperacion ? _recuperacion : null);

        if (resultado == ResultadoTotp.Valido)
        {
            // El código TOTP y el desafío se consumen en la misma transacción.
            // En enrolamiento se emplea el nuevo sello actualizado por MfaTotpService.
            ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(usuario, Proveedor, Nombre));
            Auditar(db, usuario.Id, AuditActions.MfaDesafioConsumido, "Segundo factor acreditado.");
            await EliminarRecuperacionAsync(manager, usuario);
            if (estado.RecuperacionExcepcional)
                Auditar(db, usuario.Id, AuditActions.MfaRecuperacionExcepcionalConfirmada, "Nuevo autenticador confirmado; factor y lote anteriores invalidados.");
            var codigos = usarCodigoRecuperacion ? null :
                await _recuperacion.GenerarSiAusenteAsync(db, manager, usuario, ct);
            return new MfaDesafioResultado(resultado, usuario.SecurityStamp, estado.Recordarme, codigos, estado.RecuperacionExcepcional);
        }
        if (resultado is ResultadoTotp.IntentosAgotados or ResultadoTotp.Bloqueado)
        {
            if (estado.RecuperacionExcepcional) await _totp.EliminarCambioAsync(manager, usuario);
            ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(usuario, Proveedor, Nombre));
        }

        // Retornar y confirmar la transacción antes de comunicar rechazo, para
        // conservar intentos, bloqueo y auditoría. No emitir ningún token.
        return new MfaDesafioResultado(resultado, null, false);
    }

    internal async Task CancelarAsync(UserManager<Usuario> manager, Usuario usuario,
        string? credencial, string? vinculo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAutorizadoAsync(manager, usuario, credencial, vinculo);
        if (estado.RecuperacionExcepcional)
            await _totp.EliminarCambioAsync(manager, usuario);
        ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(usuario, Proveedor, Nombre));
    }

    private async Task<Estado> LeerAutorizadoAsync(UserManager<Usuario> manager,
        Usuario usuario, string? credencial, string? vinculo)
    {
        if (!IntentarIdentificarUsuario(credencial, out var id) || id != usuario.Id ||
            !EsSecretoValido(vinculo)) throw DesafioInvalido();
        await ExigirCuentaAsync(manager, usuario);
        var valor = await manager.GetAuthenticationTokenAsync(usuario, Proveedor, Nombre);
        if (string.IsNullOrEmpty(valor)) throw DesafioInvalido();
        Estado? estado;
        try { estado = JsonSerializer.Deserialize<Estado>(Protector(id).Unprotect(valor)); }
        catch (CryptographicException) { throw DesafioInvalido(); }
        catch (JsonException) { throw DesafioInvalido(); }

        var ahora = DateTimeOffset.UtcNow;
        if (estado == null || estado.Version != 1 || estado.Id == Guid.Empty ||
            estado.ExpiraUtc <= ahora || estado.ExpiraUtc > ahora.Add(Vigencia) ||
            !string.Equals(estado.Sello, usuario.SecurityStamp, StringComparison.Ordinal) ||
            !Coincide(estado.HashCredencial, credencial!) ||
            !Coincide(estado.HashVinculo, vinculo!))
            throw DesafioInvalido();
        return estado;
    }

    private static MfaPruebaPrimaria Prueba(Usuario u, Estado e) =>
        new(u.Id, e.Id, e.Sello, e.ExpiraUtc);

    private static async Task ExigirCuentaAsync(UserManager<Usuario> manager, Usuario usuario)
    {
        if (usuario.Id == Guid.Empty || !usuario.EstadoActivo ||
            !usuario.EmailConfirmed || string.IsNullOrWhiteSpace(usuario.Email) ||
            string.IsNullOrWhiteSpace(usuario.SecurityStamp) ||
            !await manager.HasPasswordAsync(usuario) || await manager.IsLockedOutAsync(usuario))
            throw DesafioInvalido();
    }

    private IDataProtector Protector(Guid id) => _protector.CreateProtector(id.ToString("D"));

    private static string NuevoSecreto()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        try { return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static bool EsSecretoValido(string? value)
    {
        if (value == null || value.Length != 43) return false;
        foreach (var c in value)
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_'))
                return false;
        // 32 bytes, Base64Url sin padding: los dos bits finales deben ser cero.
        return "AEIMQUYcgkosw048".Contains(value[42]);
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));

    private static bool Coincide(string? esperado, string recibido)
    {
        if (esperado == null || esperado.Length != 64) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(esperado),
            Encoding.ASCII.GetBytes(Hash(recibido)));
    }

    private static AuthException DesafioInvalido() => new("MFA_DESAFIO_INVALIDO",
        "El proceso de inicio de sesión no es válido o ha expirado. Inicie nuevamente.", 401);

    private static void ExigirIdentity(IdentityResult resultado)
    {
        if (resultado.Succeeded) return;
        if (resultado.Errors.Any(e => e.Code == "ConcurrencyFailure"))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                "La cuenta cambió durante la operación. Intente nuevamente.", 409);
        throw new InvalidOperationException("No se pudo actualizar el desafío de autenticación.");
    }

    private void Auditar(IApplicationDbContext db, Guid destino, string accion, string detalle) =>
        db.Auditorias.Add(new Auditoria
        {
            UsuarioId = null, Entidad = "Usuario", EntidadId = destino.ToString("D"),
            Accion = accion, DatosAdicionales = AuditDetail.Verificado(detalle),
            DireccionIp = _current.IpAddress, Navegador = _current.UserAgent, FechaCreacion = DateTime.UtcNow
        });
}
