using System;
using System.Collections.Generic;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

public sealed class MisPermisosDto
{
    public Guid UsuarioId { get; set; }
    public Guid SesionId { get; set; }
    public List<string> Permisos { get; set; } = new();
}
