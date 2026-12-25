using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGC.AntonioAnte.Domain.Seguridad.Entities;

namespace SGC.AntonioAnte.Infrastructure.Persistence.Configurations.Seguridad
{
    public class SesionUsuarioConfiguration
        : IEntityTypeConfiguration<SesionUsuario>
    {
        public void Configure(EntityTypeBuilder<SesionUsuario> builder)
        {
            // Tabla y esquema.
            builder.ToTable("SesionesUsuario", "Seguridad");

            // Llave primaria.
            builder.HasKey(x => x.Id);

            // Relación Usuario - Sesiones.
            builder.HasOne(x => x.Usuario)
                .WithMany(x => x.Sesiones)
                .HasForeignKey(x => x.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);

            // Hash SHA-256 del Refresh Token vigente.
            builder.Property(x => x.RefreshTokenHash)
                .HasMaxLength(64)
                .IsUnicode(false)
                .IsRequired();

            // Fechas del ciclo de vida.
            builder.Property(x => x.FechaCreacion)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.FechaExpiracion)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.FechaUltimaRenovacion)
                .HasColumnType("datetime2");

            builder.Property(x => x.FechaRevocacion)
                .HasColumnType("datetime2");

            builder.Property(x => x.MotivoRevocacion)
                .HasMaxLength(100)
                .IsUnicode(false);

            // Información del dispositivo.
            builder.Property(x => x.DireccionIp)
                .HasMaxLength(45)
                .IsUnicode(false)
                .IsRequired();

            builder.Property(x => x.Navegador)
                .HasMaxLength(512)
                .IsRequired();

            builder.Property(x => x.Recordarme)
                .IsRequired();

            // Estado de seguridad del usuario.
            builder.Property(x => x.SecurityStamp)
                .HasMaxLength(256)
                .IsRequired();

            // Control de concurrencia.
            builder.Property(x => x.RowVersion)
                .IsRowVersion();

            // Índice único para localizar el Refresh Token vigente.
            builder.HasIndex(x => x.RefreshTokenHash)
                .IsUnique()
                .HasDatabaseName(
                    "UX_SesionesUsuario_RefreshTokenHash");

            // Índice para consultar las sesiones de cada usuario.
            builder.HasIndex(x => new
            {
                x.UsuarioId,
                x.FechaRevocacion,
                x.FechaExpiracion
            })
            .HasDatabaseName(
                "IX_SesionesUsuario_Usuario_Estado_Expiracion");

            // Índice para limpieza de sesiones expiradas.
            builder.HasIndex(x => x.FechaExpiracion)
                .HasDatabaseName(
                    "IX_SesionesUsuario_FechaExpiracion");
        }
    }
}