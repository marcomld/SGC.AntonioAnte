using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Shared.Validaciones.Seguridad;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Roles.Policies;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Persistence.Seeders;

// Datos introducidos solamente en una consola local autorizada.
// No contiene contraseñas ni permite elegir un rol privilegiado arbitrario.
public sealed class DatosPrimerSuperAdmin
{
    public string NombreUsuario { get; init; } = string.Empty;
    public string Identificacion { get; init; } = string.Empty;
    public string Nombres { get; init; } = string.Empty;
    public string Apellidos { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Departamento { get; init; } = string.Empty;
}

// Mensajes controlados de requisitos, sin detalles de excepciones externas.
public sealed class InicializacionSeguridadException : Exception
{
    public InicializacionSeguridadException(string mensaje) : base(mensaje) { }
}

public sealed record ResultadoInicializacionSeguridad(
    int RolesCreados, int ClaimsReservadosHistoricos,
    int MiembrosSuperAdmin, bool PrimerSuperAdminCreado);

// Solo invocación explícita del operador desde la consola de la API.
// No registrar como endpoint, hosted service ni comando MediatR.
public sealed class SeguridadSeeder
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private static readonly (string Nombre, string Descripcion)[] RolesIniciales =
    {
        (RolesReservadosPolicy.SuperAdmin, "Administración principal de seguridad."),
        (RolesReservadosPolicy.AdminSistemas, "Administración operativa de seguridad."),
        (PerfilInicial.Nombre, "Perfil inicial de funcionarios sin permisos asignados.")
    };

    public SeguridadSeeder(IAuthorizationTransactionExecutor executor) => _executor = executor;

    // En una instalación existente no toca usuarios, membresías ni descripciones.
    public Task<ResultadoInicializacionSeguridad> InicializarRolesAsync(CancellationToken ct)
        => _executor.ExecuteAsync(async (context, usuarios, roles, token) =>
        {
            var (creados, historicos) = await GarantizarRolesAsync(roles, token);
            var miembros = await usuarios.GetUsersInRoleAsync(RolesReservadosPolicy.SuperAdmin);
            if (creados > 0)
                Auditar(context, AuditActions.InicializarRolesSeguridad, "Rol", null,
                    $"Roles fijos creados: {creados}. No se cambiaron membresías.");
            return new ResultadoInicializacionSeguridad(creados, historicos, miembros.Count, false);
        }, ct);

    // No es un procedimiento de recuperación de cuentas existentes.
    public Task<ResultadoInicializacionSeguridad> CrearPrimerSuperAdminAsync(
        DatosPrimerSuperAdmin datos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var identificacion = datos.Identificacion.Trim();
        var nombres = datos.Nombres.Trim();
        var apellidos = datos.Apellidos.Trim();
        var email = datos.Email.Trim();
        var nombreDepartamento = datos.Departamento.Trim();
        var usuarioId = Guid.NewGuid();
        var departamentoNuevoId = Guid.NewGuid();

        // Reutilizar las reglas funcionales de identificación y datos del alta.
        // Guid provisional no vacío: la relación real se valida bajo bloqueo.
        var validacion = new CreateUsuarioCommandValidator().Validate(
            new CreateUsuarioCommand(identificacion, nombres, apellidos, email,
                departamentoNuevoId, RolesReservadosPolicy.SuperAdmin, datos.NombreUsuario));
        if (!validacion.IsValid || nombreDepartamento.Length is < 1 or > 100 ||
            nombreDepartamento.Any(char.IsControl) || nombres.Any(char.IsControl) ||
            apellidos.Any(char.IsControl) || email.Any(char.IsControl))
            throw new InicializacionSeguridadException("Datos de inicialización inválidos. Revise la identificación, nombres, usuario, correo y departamento.");

        return _executor.ExecuteAsync(async (context, usuarios, roles, token) =>
        {
            // Mismo orden de coordinación que el alta ordinaria:
            // autorización exclusiva (ejecutor) y después departamentos.
            await context.BloquearGestionDepartamentosAsync(token);

            if (await usuarios.Users.AsNoTracking().AnyAsync(token))
                throw new InicializacionSeguridadException(
                    "La inicialización de la primera cuenta requiere una instalación sin funcionarios.");

            var (creados, historicos) = await GarantizarRolesAsync(roles, token);

            // Una base de primera instalación no debe contener residuos de privilegios.
            if (historicos != 0)
                throw new InicializacionSeguridadException("Existen claims históricos en roles reservados. Requiere revisión antes de provisionar.");

            var nombreNorm = nombreDepartamento.ToUpperInvariant();
            var coincidencias = await context.Departamentos
                .Where(d => d.Nombre.Trim().ToUpper() == nombreNorm)
                .Take(2).ToListAsync(token);

            if (coincidencias.Count > 1)
                throw new InicializacionSeguridadException("El nombre del departamento es ambiguo.");

            Departamento departamento;
            if (coincidencias.Count == 1)
            {
                departamento = coincidencias[0];
                if (!departamento.EstadoActivo)
                    throw new InicializacionSeguridadException("El departamento seleccionado está inactivo.");
            }
            else
            {
                // Solo primera instalación sin catálogo: crear el departamento real
                // indicado por el operador, nunca uno ficticio por defecto.
                if (await context.Departamentos.AsNoTracking().AnyAsync(token))
                    throw new InicializacionSeguridadException("Indique un departamento existente y activo.");

                departamento = new Departamento
                {
                    Id = departamentoNuevoId, Nombre = nombreDepartamento,
                    Descripcion = null, EstadoActivo = true, FechaCreacion = DateTime.UtcNow
                };
                context.Departamentos.Add(departamento);
                await context.SaveChangesAsync(token);
            }

            var nuevo = new Usuario
            {
                Id = usuarioId,
                Identificacion = identificacion,
                UserName = ReglasNombreUsuario.Canonico(datos.NombreUsuario),
                Nombres = nombres,
                Apellidos = apellidos,
                Email = email,
                EmailConfirmed = false,
                DepartamentoId = departamento.Id,
                EstadoActivo = true,
                FechaCreacion = DateTime.UtcNow
            };

            // No crear contraseña temporal, no confirmar correo por configuración.
            // El titular la establecerá por el flujo OTP existente.
            ExigirExito(await usuarios.CreateAsync(nuevo));
            ExigirExito(await usuarios.AddToRoleAsync(nuevo, RolesReservadosPolicy.SuperAdmin));
            token.ThrowIfCancellationRequested();

            if (creados > 0)
                Auditar(context, AuditActions.InicializarRolesSeguridad, "Rol", null,
                    $"Roles fijos creados: {creados}.");

            Auditar(context, AuditActions.ProvisionarSuperAdminInicial, "Usuario", usuarioId,
                "Primera cuenta SuperAdmin provisionada por consola local, sin contraseña y pendiente de verificación de correo.");

            return new ResultadoInicializacionSeguridad(creados, 0, 1, true);
        }, ct);
    }

    private static async Task<(int Creados, int Historicos)> GarantizarRolesAsync(
        RoleManager<Rol> roles, CancellationToken ct)
    {
        var catalogo = await roles.Roles.AsNoTracking()
            .Select(x => new { x.Id, x.Name, x.NormalizedName }).ToListAsync(ct);
        int creados = 0, historicos = 0;

        foreach (var (nombre, descripcion) in RolesIniciales)
        {
            ct.ThrowIfCancellationRequested();
            var normalizado = roles.NormalizeKey(nombre);
            var candidatos = catalogo.Where(x =>
                string.Equals(x.Name?.Trim(), nombre, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(x.NormalizedName?.Trim(), normalizado, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var rol = await roles.FindByNameAsync(nombre);

            // La autorización fija usa nombres canónicos y comparación exacta.
            // No apropiarse de perfiles con alias, collation ambigua o normalización inconsistente.
            if (candidatos.Count > 1 || (candidatos.Count == 1 && rol?.Id != candidatos[0].Id) ||
                (rol != null && (!string.Equals(rol.Name, nombre, StringComparison.Ordinal) ||
                                 !string.Equals(rol.NormalizedName, normalizado, StringComparison.Ordinal))))
                throw new InicializacionSeguridadException("Hay un rol fijo con nombre o normalización inconsistente. Requiere revisión manual.");

            if (rol == null)
            {
                rol = new Rol { Id = Guid.NewGuid(), Name = nombre, Descripcion = descripcion };
                ExigirExito(await roles.CreateAsync(rol));
                creados++;
            }

            var claims = await roles.GetClaimsAsync(rol);
            if (PerfilInicial.EsBase(nombre) && claims.Count != 0)
                throw new InicializacionSeguridadException("FuncionarioBase debe estar libre de claims. No se eliminaron concesiones automáticamente.");
            // Los roles fijos no necesitan claims de permisos: la matriz está en código.
            // No borrar claims históricos sin análisis y autorización.
            historicos += claims.Count;
        }
        return (creados, historicos);
    }

    private static void ExigirExito(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
            throw new InicializacionSeguridadException("Identity rechazó la inicialización. No se confirmó la operación.");
    }

    private static void Auditar(IApplicationDbContext context, string accion, string entidad, Guid? destino, string detalle)
    {
        context.Auditorias.Add(new Auditoria
        {
            UsuarioId = null, Accion = accion, Entidad = entidad, EntidadId = destino?.ToString(),
            DatosAdicionales = AuditDetail.Verificado(detalle),
            DireccionIp = string.Empty, Navegador = string.Empty, FechaCreacion = DateTime.UtcNow
        });
    }
}
