using System;

namespace SGC.AntonioAnte.Shared.Constants;

public static class PerfilInicial
{
    public const string Nombre = "FuncionarioBase";
    public static bool EsBase(string? nombre) =>
        string.Equals(nombre?.Trim(), Nombre, StringComparison.OrdinalIgnoreCase);
}
