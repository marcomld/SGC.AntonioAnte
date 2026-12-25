using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

public class PermisosDirectosDto
{
    [JsonRequired, Required(ErrorMessage = "Actualice la matriz antes de guardar."), StringLength(64, MinimumLength = 64)]
    public string VersionMatriz { get; set; } = string.Empty;

    [JsonRequired]
    public Guid UsuarioId { get; set; }

    // Una lista explícitamente vacía retira las concesiones de esta matriz.
    [JsonRequired, Required(ErrorMessage = "Debe enviar la lista de permisos.")]
    public List<PermissionDto> Permisos { get; set; } = new();
}
