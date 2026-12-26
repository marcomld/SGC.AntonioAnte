using System;
using System.Collections.Generic;
using System.Linq;

namespace SGC.AntonioAnte.Shared.Validaciones.Seguridad;

public sealed record CriterioValidacion(string Texto, bool Cumplido);

// Las reglas de formato se comparten entre interfaz, aplicación y consola.
// La disponibilidad no es una regla local: debe comprobarse en el servidor.
public static class ReglasNombreUsuario
{
    public const int LongitudMinima = 4;
    public const int LongitudMaxima = 40;

    private static bool Letra(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    private static bool Digito(char c) => c is >= '0' and <= '9';
    private static bool Separador(char c) => c is '.' or '_' or '-';

    public static IReadOnlyList<CriterioValidacion> Evaluar(string? valor)
    {
        var v = valor ?? string.Empty;
        return new CriterioValidacion[]
        {
            new($"Entre {LongitudMinima} y {LongitudMaxima} caracteres.", v.Length >= LongitudMinima && v.Length <= LongitudMaxima),
            new("Comienza con una letra.", v.Length > 0 && Letra(v[0])),
            new("Solo letras sin tildes, números, punto, guion y guion bajo.",
                v.Length > 0 && v.All(c => Letra(c) || Digito(c) || Separador(c))),
            new("Termina con una letra o un número.", v.Length > 0 && (Letra(v[^1]) || Digito(v[^1]))),
            new("No contiene separadores consecutivos.", v.Length > 0 &&
                !Enumerable.Range(1, Math.Max(0, v.Length - 1)).Any(i => Separador(v[i - 1]) && Separador(v[i])))
        };
    }

    public static bool EsValido(string? valor) => Evaluar(valor).All(c => c.Cumplido);

    // No normalizar entradas inválidas silenciosamente; el alta persistirá
    // el nombre válido en minúsculas, Identity calculará NormalizedUserName.
    public static string Canonico(string valor)
    {
        if (!EsValido(valor)) throw new ArgumentException("Nombre de usuario no válido.", nameof(valor));
        return valor.ToLowerInvariant();
    }

    public static bool EsIdentificacion(string? valor) =>
        valor is { Length: 10 } && valor.All(Digito);

    public static bool EsCuentaHeredada(string? usuario, string? identificacion) =>
        EsIdentificacion(identificacion) && string.Equals(usuario, identificacion, StringComparison.Ordinal);

    // Conserva compatibilidad con las cuentas existentes sin admitir nombres
    // numéricos personalizados ni alias conflictivos.
    public static bool EsNombrePersistidoValido(string? usuario, string? identificacion) =>
        EsValido(usuario) || EsCuentaHeredada(usuario, identificacion);
}
