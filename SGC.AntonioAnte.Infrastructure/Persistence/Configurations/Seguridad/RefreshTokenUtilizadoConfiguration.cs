using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGC.AntonioAnte.Domain.Seguridad.Entities;

namespace SGC.AntonioAnte.Infrastructure.Persistence.Configurations.Seguridad
{
    public class RefreshTokenUtilizadoConfiguration
        : IEntityTypeConfiguration<RefreshTokenUtilizado>
    {
        public void Configure(
            EntityTypeBuilder<RefreshTokenUtilizado> builder)
        {
            // Tabla y esquema.
            builder.ToTable(
                "RefreshTokensUtilizados",
                "Seguridad");

            // Llave primaria.
            builder.HasKey(x => x.Id);

            // Relación SesionUsuario - RefreshTokensUtilizados.
            builder.HasOne(x => x.Sesion)
                .WithMany(x => x.RefreshTokensUtilizados)
                .HasForeignKey(x => x.SesionId)
                .OnDelete(DeleteBehavior.Cascade);

            // Hash SHA-256 del token consumido.
            builder.Property(x => x.TokenHash)
                .HasMaxLength(64)
                .IsUnicode(false)
                .IsRequired();

            builder.Property(x => x.FechaUtilizacion)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.FechaExpiracion)
                .HasColumnType("datetime2")
                .IsRequired();

            // Evita registrar dos veces el mismo token consumido.
            builder.HasIndex(x => x.TokenHash)
                .IsUnique()
                .HasDatabaseName(
                    "UX_RefreshTokensUtilizados_TokenHash");

            // Historial de tokens por sesión.
            builder.HasIndex(x => new
            {
                x.SesionId,
                x.FechaUtilizacion
            })
            .HasDatabaseName(
                "IX_RefreshTokensUtilizados_Sesion_Fecha");

            // Limpieza periódica del historial expirado.
            builder.HasIndex(x => x.FechaExpiracion)
                .HasDatabaseName(
                    "IX_RefreshTokensUtilizados_FechaExpiracion");
        }
    }
}