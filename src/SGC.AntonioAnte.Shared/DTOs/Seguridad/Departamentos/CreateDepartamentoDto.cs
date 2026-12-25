using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;

public class CreateDepartamentoDto
{
    [Required(ErrorMessage = "El nombre del departamento es obligatorio.")]
    [StringLength(100, ErrorMessage = "El nombre no puede exceder los 100 caracteres.")]
    public string Nombre { get; set; } = string.Empty;

    [StringLength(250, ErrorMessage = "La descripción no puede exceder los 250 caracteres.")]
    public string? Descripcion { get; set; }

    // No se exige en un alta. Se exige para modificar un registro existente.
    [StringLength(64, MinimumLength = 64, ErrorMessage = "Actualice la lista antes de editar.")]
    public string? Version { get; set; }
}
