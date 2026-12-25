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
        bool Enrolar, bool Recordarme)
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

    internal async Task<EnrolamientoTotp> PrepararEnrolamientoAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario usuario, string? credencial, string? vinculo,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAutorizadoAsync(manager, usuario, credencial, vinculo);
        if (!estado.Enrolar) throw DesafioInvalido();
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
        if (estado.Enrolar && usarCodigoRecuperacion)
            throw new AuthException("MFA_CODIGO_INVALIDO", "Confirme primero el autenticador.", 400);
        var resultado = estado.Enrolar
            ? await _totp.ConfirmarEnrolamientoAsync(db, manager, usuario, prueba, codigo, ct)
            : await _totp.VerificarAsync(db, manager, usuario, prueba, codigo, ct,
                usarCodigoRecuperacion ? _recuperacion : null);

        if (resultado == ResultadoTotp.Valido)
        {
            // El código TOTP y el desafío se consumen en la misma transacción.
            // En enrolamiento se emplea el nuevo sello actualizado por MfaTotpService.
            ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(usuario, Proveedor, Nombre));
            Auditar(db, usuario.Id, AuditActions.MfaDesafioConsumido, "Segundo factor acreditado.");
            var codigos = usarCodigoRecuperacion ? null :
                await _recuperacion.GenerarSiAusenteAsync(db, manager, usuario, ct);
            return new MfaDesafioResultado(resultado, usuario.SecurityStamp, estado.Recordarme, codigos);
        }
        if (resultado is ResultadoTotp.IntentosAgotados or ResultadoTotp.Bloqueado)
            ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(usuario, Proveedor, Nombre));

        // Retornar y confirmar la transacción antes de comunicar rechazo, para
        // conservar intentos, bloqueo y auditoría. No emitir ningún token.
        return new MfaDesafioResultado(resultado, null, false);
    }

    internal async Task CancelarAsync(UserManager<Usuario> manager, Usuario usuario,
        string? credencial, string? vinculo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await LeerAutorizadoAsync(manager, usuario, credencial, vinculo);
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
