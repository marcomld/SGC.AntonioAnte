using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Domain.Common.Attributes;
using System;
using System.Collections.Generic;

namespace SGC.AntonioAnte.Domain.Seguridad.Entities
{
    public class Usuario : IdentityUser<Guid>
    {
        public string Identificacion { get; set; } = string.Empty;

        public string Nombres { get; set; } = string.Empty;

        public string Apellidos { get; set; } = string.Empty;

        // Departamento al que pertenece el funcionario.
        [AuditDisplayName(
            nameof(Departamento),
            nameof(Entities.Departamento.Nombre))]
        public Guid? DepartamentoId { get; set; }

        public virtual Departamento? Departamento { get; set; }

        public bool EstadoActivo { get; set; } = true;

        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

        // Auditorías asociadas al usuario.
        public virtual ICollection<Auditoria> Auditorias { get; set; }
            = new List<Auditoria>();

        // Sesiones asociadas al usuario.
        public virtual ICollection<SesionUsuario> Sesiones { get; set; }
            = new List<SesionUsuario>();
    }
}