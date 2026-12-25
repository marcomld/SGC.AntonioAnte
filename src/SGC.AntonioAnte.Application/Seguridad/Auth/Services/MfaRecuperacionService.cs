using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Services;

// Solo desde el callback de seguridad por usuario, despues de acreditar el factor.
// Nunca exponer un endpoint que genere o consuma codigos sin la prueba primaria.
public sealed class MfaRecuperacionService
{
    private const string Proveedor = "SGC.Mfa";
    private const string Nombre = "Recuperacion.v1";
    // Versión 1: lotes históricos de diez códigos. Versión 2: cinco.
    // Conservar el propósito criptográfico y los lotes existentes hasta renovar.
    private const int Cantidad = 5;
    private const int CantidadHistorica = 10;
    private const int VersionActual = 2;
    private readonly IDataProtector _protector;
    private readonly ICurrentUserService _current;
    private sealed record Estado(int Version, string[] Hashes)
    {
        public override string ToString() => nameof(Estado);
    }

    public MfaRecuperacionService(IDataProtectionProvider proteccion, ICurrentUserService current)
    {
        _protector = proteccion.CreateProtector("SGC.Mfa.Recuperacion.v1");
        _current = current;
    }

    // Un registro vacio significa agotado, NO ausencia. Nunca reponer
    // automaticamente tras consumo. Permite migrar TOTP existente sin lote.
    internal async Task<string[]?> GenerarSiAusenteAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await manager.GetTwoFactorEnabledAsync(u)) throw EstadoInvalido();
        if (await LeerAsync(manager, u) != null) return null;
        var codigos = new List<string>(Cantidad);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        while (codigos.Count < Cantidad)
        {
            var bytes = RandomNumberGenerator.GetBytes(16);
            try
            {
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                if (!hashes.Add(hash)) continue;
                var raw = Convert.ToHexString(bytes);
                codigos.Add(string.Join("-", raw[..8], raw[8..16], raw[16..24], raw[24..]));
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        await GuardarAsync(manager, u, new Estado(VersionActual, hashes.ToArray()));
        Auditar(db, u.Id, AuditActions.MfaCodigosRecuperacionGenerados,
            $"Lote de {Cantidad} códigos de recuperación generado.");
        return codigos.ToArray();
    }

    internal async Task<int> ContarAsync(UserManager<Usuario> manager, Usuario u,
        CancellationToken ct)
    {
        var lote = await ConsultarLoteAsync(manager, u, ct);
        return lote.Disponibles;
    }

    internal async Task<(int Disponibles, int Total)> ConsultarLoteAsync(
        UserManager<Usuario> manager, Usuario u, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAsync(manager, u);
        return estado == null ? (0, Cantidad) : (estado.Hashes.Length, Capacidad(estado.Version));
    }

    private static int Capacidad(int version) => version switch
    {
        1 => CantidadHistorica,
        VersionActual => Cantidad,
        _ => throw EstadoInvalido()
    };

    // Solo tras reautenticación o sustitución confirmada del segundo factor.
    // El siguiente login TOTP correcto emitirá un nuevo lote; el anterior
    // ya no existe. No devolver secretos junto a una sesión revocada.
    internal async Task InvalidarLoteAsync(UserManager<Usuario> manager, Usuario u,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await manager.GetTwoFactorEnabledAsync(u)) throw EstadoInvalido();
        var res = await manager.RemoveAuthenticationTokenAsync(u, Proveedor, Nombre);
        if (!res.Succeeded)
        {
            if (res.Errors.Any(e => e.Code == "ConcurrencyFailure"))
                throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                    "La configuración de seguridad cambió. Intente nuevamente.", 409);
            throw new InvalidOperationException("No se pudo invalidar el lote de recuperación.");
        }
    }

    internal async Task<bool> ConsumirAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, string? codigo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAsync(manager, u);
        if (estado == null || !IntentarHash(codigo, out var hash)) return false;
        try
        {
            int indice = -1;
            for (int i = 0; i < estado.Hashes.Length; i++)
            {
                var esperado = Convert.FromHexString(estado.Hashes[i]);
                try
                {
                    if (CryptographicOperations.FixedTimeEquals(esperado, hash)) indice = i;
                }
                finally { CryptographicOperations.ZeroMemory(esperado); }
            }
            if (indice < 0) return false;
            var restantes = estado.Hashes.Where((_, i) => i != indice).ToArray();
            await GuardarAsync(manager, u, estado with { Hashes = restantes });
            Auditar(db, u.Id, AuditActions.MfaCodigoRecuperacionUsado,
                $"Código de recuperación consumido. Restantes: {restantes.Length}.");
            return true;
        }
        finally { CryptographicOperations.ZeroMemory(hash); }
    }

    private static bool EsHex(string? valor, int longitud) =>
        valor != null && valor.Length == longitud &&
        valor.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f');

    private static bool IntentarHash(string? codigo, out byte[] hash)
    {
        hash = Array.Empty<byte>();
        if (codigo == null || codigo.Length > 64) return false;
        var texto = codigo.Trim();
        if (texto.Length == 35)
        {
            if (texto[8] != '-' || texto[17] != '-' || texto[26] != '-') return false;
            texto = texto.Replace("-", "");
        }
        if (!EsHex(texto, 32)) return false;
        var bytes = Convert.FromHexString(texto);
        try { hash = SHA256.HashData(bytes); return true; }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private IDataProtector Protector(Guid id) => _protector.CreateProtector(id.ToString("D"));
    private async Task<Estado?> LeerAsync(UserManager<Usuario> manager, Usuario u)
    {
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, Nombre);
        if (valor == null) return null;
        try
        {
            var estado = JsonSerializer.Deserialize<Estado>(Protector(u.Id).Unprotect(valor));
            if (estado == null || estado.Version is not (1 or VersionActual) || estado.Hashes == null ||
                estado.Hashes.Length > Capacidad(estado.Version) || estado.Hashes.Any(h => !EsHex(h, 64)) ||
                estado.Hashes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != estado.Hashes.Length)
                throw EstadoInvalido();
            return estado;
        }
        catch (CryptographicException) { throw EstadoInvalido(); }
        catch (JsonException) { throw EstadoInvalido(); }
    }

    private async Task GuardarAsync(UserManager<Usuario> manager, Usuario u, Estado estado)
    {
        var res = await manager.SetAuthenticationTokenAsync(u, Proveedor, Nombre,
            Protector(u.Id).Protect(JsonSerializer.Serialize(estado)));
        if (res.Succeeded) return;
        if (res.Errors.Any(e => e.Code == "ConcurrencyFailure"))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                "La configuración de seguridad cambió. Intente nuevamente.", 409);
        throw new InvalidOperationException("No se pudo actualizar la recuperación MFA.");
    }

    private static AuthException EstadoInvalido() => new("MFA_ESTADO_NO_DISPONIBLE",
        "No se pudo validar la recuperación del autenticador. Contacte a Sistemas.", 409);

    private void Auditar(IApplicationDbContext db, Guid id, string accion, string detalle)
        => db.Auditorias.Add(new Auditoria
        {
            UsuarioId = null, Entidad = "Usuario", EntidadId = id.ToString("D"), Accion = accion,
            DatosAdicionales = AuditDetail.Verificado(detalle), DireccionIp = _current.IpAddress,
            Navegador = _current.UserAgent, FechaCreacion = DateTime.UtcNow
        });
}
