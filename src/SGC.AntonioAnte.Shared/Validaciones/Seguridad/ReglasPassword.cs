using System.Collections.Generic;
using System.Linq;

namespace SGC.AntonioAnte.Shared.Validaciones.Seguridad;

// Refleja los requisitos ya comunicados en las páginas de activación y cambio.
// Identity en la API conserva la validación definitiva, incluida cualquier
// política adicional configurada allí.
public static class ReglasPassword
{
    public static bool EsValida(string? password) => password is { Length: <= 256 } && Evaluar(password).All(c => c.Cumplido);

    public static IReadOnlyList<CriterioValidacion> Evaluar(string? password)
    {
        var v = password ?? string.Empty;
        return new CriterioValidacion[]
        {
            new("Al menos 8 caracteres.", v.Length >= 8),
            new("Una letra mayúscula (A-Z).", v.Any(c => c is >= 'A' and <= 'Z')),
            new("Una letra minúscula (a-z).", v.Any(c => c is >= 'a' and <= 'z')),
            new("Un número (0-9).", v.Any(c => c is >= '0' and <= '9')),
            new("Un carácter no alfanumérico.", v.Any(c => !(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9')))
        };
    }
}
