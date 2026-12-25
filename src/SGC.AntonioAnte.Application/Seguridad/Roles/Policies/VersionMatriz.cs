using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Policies;

public static class VersionMatriz
{
    // Identificador de revisión. No autoriza operaciones ni expone el sello de Identity.
    public static string Calcular(Guid id, string? sello, IEnumerable<string> directos,
        IEnumerable<string>? heredados = null)
    {
        static string Lista(IEnumerable<string> items) => string.Join("|", items
            .Where(PermisosDelegables.EsDelegable)
            .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal));
        var origen = $"{id:D}:{sello}:{Lista(directos)}:{Lista(heredados ?? Array.Empty<string>())}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(origen)));
    }

    public static void Exigir(string recibida, string actual)
    {
        if (!string.Equals(recibida, actual, StringComparison.Ordinal))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                "La matriz cambió. Cierre y vuelva a abrir la matriz para revisar los cambios antes de guardar.", 409);
    }
}
