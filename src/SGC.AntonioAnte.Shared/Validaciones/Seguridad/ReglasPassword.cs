using System.Collections.Generic;
using System.Linq;

namespace SGC.AntonioAnte.Shared.Validaciones.Seguridad;

// Refleja los requisitos ya comunicados en las páginas de activación y cambio.
// Identity en la API conserva la validación definitiva, incluida cualquier
// política adicional configurada allí.
public static class ReglasPassword
{
    public static IReadOnlyList<CriterioValidacion> Evaluar(string? password)
    {
        var v = password ?? string.Empty;
        return new CriterioValidacion[]
        {
            new("Entre 8 y 256 caracteres.", v.Length is >= 8 and <= 256),
            new("Una letra mayúscula (A-Z).", v.Any(c => c is >= 'A' and <= 'Z')),
            new("Una letra minúscula (a-z).", v.Any(c => c is >= 'a' and <= 'z')),
            new("Un número (0-9).", v.Any(c => c is >= '0' and <= '9')),
            new("Un carácter no alfanumérico.", v.Any(c => !(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9')))
        };
    }
}
