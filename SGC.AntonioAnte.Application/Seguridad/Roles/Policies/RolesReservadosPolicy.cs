using System;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Domain.Seguridad.Entities;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Policies
{
    public static class RolesReservadosPolicy
    {
        public const string SuperAdmin = "SuperAdmin";
        public const string AdminSistemas = "AdminSistemas";

        public static bool EsReservado(RoleManager<Rol> manager, string? nombre)
        {
            if (string.IsNullOrWhiteSpace(nombre)) return false;
            var normalizado = manager.NormalizeKey(nombre.Trim());
            return Coincide(manager, normalizado);
        }

        public static bool EsReservado(RoleManager<Rol> manager, Rol rol) =>
            EsReservado(manager, rol.Name) || Coincide(manager, rol.NormalizedName);

        private static bool Coincide(RoleManager<Rol> manager, string? normalizado) =>
            !string.IsNullOrEmpty(normalizado) &&
            (string.Equals(normalizado, manager.NormalizeKey(SuperAdmin), StringComparison.OrdinalIgnoreCase) ||
             string.Equals(normalizado, manager.NormalizeKey(AdminSistemas), StringComparison.OrdinalIgnoreCase));
    }
}
