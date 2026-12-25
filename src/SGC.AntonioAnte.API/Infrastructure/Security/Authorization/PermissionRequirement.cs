using Microsoft.AspNetCore.Authorization;
using SGC.AntonioAnte.Shared.Constants;
using System;

namespace SGC.AntonioAnte.API.Infrastructure.Security.Authorization
{
    public sealed class PermissionRequirement
        : IAuthorizationRequirement
    {
        public string Permiso { get; }

        public PermissionRequirement(string permiso)
        {
            if (!Permissions.EsValido(
                    Permissions.ClaimType,
                    permiso))
            {
                throw new ArgumentException(
                    "El permiso requerido no pertenece " +
                    "al catálogo maestro.",
                    nameof(permiso));
            }

            Permiso = permiso;
        }
    }
}