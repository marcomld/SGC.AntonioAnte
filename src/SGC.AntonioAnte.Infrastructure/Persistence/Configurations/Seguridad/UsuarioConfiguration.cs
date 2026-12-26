using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGC.AntonioAnte.Domain.Seguridad.Entities;

namespace SGC.AntonioAnte.Infrastructure.Persistence.Configurations.Seguridad
{
    public class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
    {
        public void Configure(EntityTypeBuilder<Usuario> builder)
        {
            builder.ToTable("Usuarios", "Seguridad");

            builder.Property(u => u.Identificacion)
                .HasMaxLength(20)
                .IsRequired();

            builder.Property(u => u.Nombres)
                .HasMaxLength(150)
                .IsRequired();

            builder.Property(u => u.Apellidos)
                .HasMaxLength(150)
                .IsRequired();

            builder.Property(u => u.FechaCreacion)
                .IsRequired();

            // Identificación única.
            builder.HasIndex(u => u.Identificacion)
                .IsUnique()
                .HasDatabaseName("UX_Usuarios_Identificacion");

            // Nombre de usuario único.
            builder.HasIndex(u => u.NormalizedUserName)
                .IsUnique()
                .HasDatabaseName("UserNameIndex")
                .HasFilter("[NormalizedUserName] IS NOT NULL");

            // Correo electrónico único.
            builder.HasIndex(u => u.NormalizedEmail)
                .IsUnique()
                .HasDatabaseName("EmailIndex")
                .HasFilter("[NormalizedEmail] IS NOT NULL");

            // Relación Usuario - Departamento.
            builder.HasOne(u => u.Departamento)
                .WithMany(d => d.Usuarios)
                .HasForeignKey(u => u.DepartamentoId)
                .OnDelete(DeleteBehavior.SetNull);
        }
    }
}