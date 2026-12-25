using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Policies;

// RFC 4226 / RFC 6238. Perfil interoperable con aplicaciones autenticadoras:
// HMAC-SHA1, seis dígitos, 30 segundos, secreto aleatorio de 160 bits.
// SHA1 se usa exclusivamente para HMAC del protocolo TOTP, no para contraseñas.
internal static class TotpPolicy
{
    internal const int BytesClave = 20;
    internal const int PeriodoSegundos = 30;
    internal const int Digitos = 6;
    private const string AlfabetoBase32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    internal static string Base32(ReadOnlySpan<byte> clave)
    {
        if (clave.Length != BytesClave) throw new ArgumentException("Longitud de clave inválida.");
        var salida = new StringBuilder(32);
        int buffer = 0, bits = 0;
        foreach (var b in clave)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                salida.Append(AlfabetoBase32[(buffer >> bits) & 31]);
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) salida.Append(AlfabetoBase32[(buffer << (5 - bits)) & 31]);
        return salida.ToString();
    }

    internal static string GenerarCodigo(ReadOnlySpan<byte> clave, long paso)
    {
        if (clave.Length != BytesClave || paso < 0)
            throw new ArgumentException("Parámetros TOTP inválidos.");
        Span<byte> contador = stackalloc byte[8];
        Span<byte> digest = stackalloc byte[20];
        BinaryPrimitives.WriteInt64BigEndian(contador, paso);
        try
        {
            HMACSHA1.HashData(clave, contador, digest);
            var offset = digest[19] & 0x0F;
            var valor = BinaryPrimitives.ReadUInt32BigEndian(digest.Slice(offset, 4)) & 0x7FFFFFFFu;
            return (valor % 1_000_000u).ToString("D6", CultureInfo.InvariantCulture);
        }
        finally { CryptographicOperations.ZeroMemory(digest); }
    }

    internal static bool EsFormatoValido(string? codigo)
    {
        if (codigo == null || codigo.Length != Digitos) return false;
        foreach (var c in codigo)
            if (c < '0' || c > '9') return false;
        return true;
    }

    // Solo una ventana contigua en cada dirección. Si coincide con un paso
    // ya consumido se rechaza, incluso en la rara colisión de códigos entre pasos.
    internal static bool IntentarValidar(ReadOnlySpan<byte> clave, string? codigo,
        DateTimeOffset ahoraUtc, long? ultimoPaso, out long pasoAceptado)
    {
        pasoAceptado = -1;
        if (clave.Length != BytesClave || !EsFormatoValido(codigo)) return false;
        var unix = ahoraUtc.ToUnixTimeSeconds();
        if (unix < 0) return false;
        var actual = unix / PeriodoSegundos;
        Span<byte> recibido = stackalloc byte[Digitos];
        Span<byte> esperado = stackalloc byte[Digitos];
        Encoding.ASCII.GetBytes(codigo!.AsSpan(), recibido);
        var repetido = false;
        try
        {
            for (long paso = Math.Max(0, actual - 1); paso <= actual + 1; paso++)
            {
                var valor = GenerarCodigo(clave, paso);
                Encoding.ASCII.GetBytes(valor.AsSpan(), esperado);
                if (!CryptographicOperations.FixedTimeEquals(recibido, esperado)) continue;
                if (ultimoPaso.HasValue && paso <= ultimoPaso.Value) repetido = true;
                else pasoAceptado = Math.Max(pasoAceptado, paso);
            }
            if (repetido) pasoAceptado = -1;
            return pasoAceptado >= 0;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(recibido);
            CryptographicOperations.ZeroMemory(esperado);
        }
    }
}
