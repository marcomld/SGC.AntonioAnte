using System;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;

public class DepartamentoDto
{
    public Guid Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public bool EstadoActivo { get; set; }
    public bool TieneFuncionariosActivos { get; set; }
    public string Version { get; set; } = string.Empty;
}
