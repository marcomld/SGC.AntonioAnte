using System.ComponentModel.DataAnnotations;
namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    public class CambiarEstadoUsuarioDto
    {
        [Required(ErrorMessage = "Debe indicar el estado solicitado.")]
        public bool? EstadoActivo { get; set; }
    }
}
