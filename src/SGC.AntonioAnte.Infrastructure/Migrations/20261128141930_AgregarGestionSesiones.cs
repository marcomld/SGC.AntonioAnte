using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGC.AntonioAnte.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AgregarGestionSesiones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SesionesUsuario",
                schema: "Seguridad",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefreshTokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaExpiracion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaUltimaRenovacion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaRevocacion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoRevocacion = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    DireccionIp = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: false),
                    Navegador = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    Recordarme = table.Column<bool>(type: "bit", nullable: false),
                    SecurityStamp = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesUsuario", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SesionesUsuario_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "Seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RefreshTokensUtilizados",
                schema: "Seguridad",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SesionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    FechaUtilizacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaExpiracion = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefreshTokensUtilizados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefreshTokensUtilizados_SesionesUsuario_SesionId",
                        column: x => x.SesionId,
                        principalSchema: "Seguridad",
                        principalTable: "SesionesUsuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokensUtilizados_FechaExpiracion",
                schema: "Seguridad",
                table: "RefreshTokensUtilizados",
                column: "FechaExpiracion");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokensUtilizados_Sesion_Fecha",
                schema: "Seguridad",
                table: "RefreshTokensUtilizados",
                columns: new[] { "SesionId", "FechaUtilizacion" });

            migrationBuilder.CreateIndex(
                name: "UX_RefreshTokensUtilizados_TokenHash",
                schema: "Seguridad",
                table: "RefreshTokensUtilizados",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SesionesUsuario_FechaExpiracion",
                schema: "Seguridad",
                table: "SesionesUsuario",
                column: "FechaExpiracion");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesUsuario_Usuario_Estado_Expiracion",
                schema: "Seguridad",
                table: "SesionesUsuario",
                columns: new[] { "UsuarioId", "FechaRevocacion", "FechaExpiracion" });

            migrationBuilder.CreateIndex(
                name: "UX_SesionesUsuario_RefreshTokenHash",
                schema: "Seguridad",
                table: "SesionesUsuario",
                column: "RefreshTokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RefreshTokensUtilizados",
                schema: "Seguridad");

            migrationBuilder.DropTable(
                name: "SesionesUsuario",
                schema: "Seguridad");
        }
    }
}
