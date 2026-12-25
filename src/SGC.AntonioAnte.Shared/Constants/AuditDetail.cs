using System;
using System.Linq;

namespace SGC.AntonioAnte.Shared.Constants;

// Solo para emisores revisados. No usar con JSON de solicitudes ni excepciones.
public static class AuditDetail
{
    public const string Prefijo = "SGC-AUDIT-V2: ";
    public static string Verificado(string texto) =>
        Prefijo + (texto.Length > 12000 ? "Detalle excede el límite de publicación." : Limitar(texto, 12000));

    public static string Limitar(string? texto, int max)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        var acotado = texto.Length > max ? texto.Substring(0, max) : texto;
        return new string(acotado.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
    }
}
