using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth
{
    public class LoginDto
    {
        [Required(
            ErrorMessage = "La cédula o el nombre de usuario es obligatorio.")]
        [StringLength(
            50,
            ErrorMessage = "La cédula o el nombre de usuario no puede superar los 50 caracteres.")]
        public string Identificacion { get; set; } = string.Empty;

        [Required(
            ErrorMessage = "La contraseña es obligatoria.")]
        [StringLength(
            256,
            ErrorMessage = "La contraseña supera la longitud permitida.")]
        public string Password { get; set; } = string.Empty;

        public bool Recordarme { get; set; }
    }
}
