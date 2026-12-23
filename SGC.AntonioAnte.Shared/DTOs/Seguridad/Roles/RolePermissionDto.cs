using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

public class RolePermissionDto
{
    [JsonRequired]
    public Guid RolId { get; set; }

    // Una lista explícitamente vacía retira las concesiones de esta matriz.
    [JsonRequired, Required(ErrorMessage = "Debe enviar la lista de permisos.")]
    public List<PermissionDto> Permisos { get; set; } = new();
}
