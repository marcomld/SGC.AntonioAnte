using System;

namespace SGC.AntonioAnte.Shared.Constants;

// Subconjunto del catálogo que la fase 13.5 reconoce como concesiones ordinarias.
public static class PermisosDelegables
{
    public static bool EsDelegable(string? valor) =>
        Permissions.EsValido(Permissions.ClaimType, valor) &&
        (valor!.StartsWith("Catastro.", StringComparison.Ordinal) ||
         valor.StartsWith("VisorGIS.", StringComparison.Ordinal) ||
         valor.StartsWith("Avaluos.", StringComparison.Ordinal) ||
         valor == Permissions.Auditoria.Lectura ||
         valor == Permissions.Departamentos.Lectura);

    public static bool EsRolFijo(string? nombre) =>
        string.Equals(nombre?.Trim(), "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(nombre?.Trim(), "AdminSistemas", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(nombre?.Trim(), "FuncionarioBase", StringComparison.OrdinalIgnoreCase);

    public static bool EsAplicableAUsuario(string? valor, bool esPrincipal, bool esOperativo) =>
        EsDelegable(valor) &&
        !(esOperativo && !esPrincipal && valor == Permissions.Auditoria.Lectura);
}
