using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Roles.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Infrastructure.Persistence.Seeders;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.Validaciones.Seguridad;
using System;
using System.Linq;
using System.Security.Claims;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad;

public enum OperacionPrivilegiadaLocal
{
    Designar, Retirar, Desactivar, Reactivar, RevocarSesiones
}

public sealed record DiagnosticoPrivilegiado(
    int MiembrosSuperAdmin, int SuperAdminElegibles,
    int MiembrosAdminSistemas, int AdminSistemasElegibles, int ClaimsReservados);

public sealed record ResultadoPrivilegiado(bool Cambio, int SesionesRevocadas);

public sealed record ResultadoDepuracionClaimsGis(int ClaimsRetirados, int UsuariosAfectados, int SesionesRevocadas);

// Exclusivamente para el comando interactivo de mantenimiento local.
// No registrar en DI ni publicar como endpoint o IRequest.
public sealed class AdministracionPrivilegiadaLocal
{
    private const string SuperAdmin = RolesReservadosPolicy.SuperAdmin;
    private const string AdminSistemas = RolesReservadosPolicy.AdminSistemas;
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly IInvalidacionAutorizacionService _invalidacion;

    public AdministracionPrivilegiadaLocal(IAuthorizationTransactionExecutor executor,
        IInvalidacionAutorizacionService invalidacion)
    {
        _executor = executor;
        _invalidacion = invalidacion;
    }

    public Task<DiagnosticoPrivilegiado> DiagnosticarAsync(CancellationToken ct)
        => _executor.ExecuteAsync(async (context, usuarios, roles, token) =>
        {
            await context.BloquearGestionDepartamentosAsync(token);
            var historicos = await ComprobarRolesAsync(roles, token);
            var principales = await usuarios.GetUsersInRoleAsync(SuperAdmin);
            var operativos = await usuarios.GetUsersInRoleAsync(AdminSistemas);
            int elegiblesPrincipales = 0, elegiblesOperativos = 0;
            foreach (var u in principales)
                if (await EsElegibleAsync(context, usuarios, u, false, token))
                    elegiblesPrincipales++;
            foreach (var u in operativos)
                if (await EsElegibleAsync(context, usuarios, u, false, token))
                    elegiblesOperativos++;
            return new DiagnosticoPrivilegiado(principales.Count, elegiblesPrincipales,
                operativos.Count, elegiblesOperativos, historicos);
        }, ct);

    // Únicamente la excepción histórica revisada: los cuatro permisos GIS
    // del rol AdminSistemas. Ante cualquier otro conjunto, no modificar nada.
    private static readonly string[] ClaimsGisHistoricos =
    {
        Permissions.VisorGIS.Lectura,
        Permissions.VisorGIS.Creacion,
        Permissions.VisorGIS.Edicion,
        Permissions.VisorGIS.Eliminacion
    };

    internal static bool EsConjuntoGisHistoricoExacto(IList<Claim> claims)
        => claims.Count == ClaimsGisHistoricos.Length &&
           claims.All(c => string.Equals(c.Type, Permissions.ClaimType, StringComparison.Ordinal)) &&
           ClaimsGisHistoricos.ToHashSet(StringComparer.Ordinal)
               .SetEquals(claims.Select(c => c.Value));

    public Task<ResultadoDepuracionClaimsGis> DepurarClaimsGisHistoricosAsync(
        string expediente, CancellationToken ct)
    {
        ExigirExpediente(expediente);
        return _executor.ExecuteAsync(async (context, usuarios, roles, token) =>
        {
            await context.BloquearGestionDepartamentosAsync(token);
            var historicos = await ComprobarRolesAsync(roles, token);
            if (historicos == 0)
                return new ResultadoDepuracionClaimsGis(0, 0, 0);

            var rol = await roles.FindByNameAsync(AdminSistemas)
                ?? throw new InicializacionSeguridadException("No existe el rol AdminSistemas.");
            var claims = await roles.GetClaimsAsync(rol);
            // El conteo total incluye SuperAdmin. La comprobación exacta impide
            // eliminar claims adicionales, desconocidos, duplicados o variantes.
            if (historicos != ClaimsGisHistoricos.Length || !EsConjuntoGisHistoricoExacto(claims))
                throw new InicializacionSeguridadException("El catálogo no coincide con los cuatro claims GIS revisados. No se modificó.");

            var afectados = await usuarios.GetUsersInRoleAsync(AdminSistemas);
            foreach (var claim in claims)
            {
                token.ThrowIfCancellationRequested();
                ExigirExito(await roles.RemoveClaimAsync(rol, claim));
            }

            if (await ComprobarRolesAsync(roles, token) != 0)
                throw new InicializacionSeguridadException("No se confirmó la depuración completa. Se revierte la operación.");

            var revocadas = 0;
            foreach (var usuario in afectados.OrderBy(u => u.Id))
            {
                token.ThrowIfCancellationRequested();
                revocadas += await _invalidacion.PrepararInvalidacionAsync(
                    context, usuarios, usuario, MotivosRevocacionSesion.CambioPermisos, token);
            }

            token.ThrowIfCancellationRequested();
            context.Auditorias.Add(new Auditoria
            {
                UsuarioId = null, Entidad = "Rol", EntidadId = rol.Id.ToString("D"),
                Accion = AuditActions.AdministracionPrivilegiadaLocal,
                DatosAdicionales = AuditDetail.Verificado(
                    $"Depuración local GIS histórica de AdminSistemas. Expediente: {expediente}. " +
                    $"Claims retirados: {string.Join(", ", ClaimsGisHistoricos)}. " +
                    $"Usuarios afectados: {afectados.Count}. Sesiones revocadas: {revocadas}."),
                DireccionIp = string.Empty, Navegador = string.Empty, FechaCreacion = DateTime.UtcNow
            });

            return new ResultadoDepuracionClaimsGis(claims.Count, afectados.Count, revocadas);
        }, ct);
    }

    private static void ExigirExpediente(string expediente)
    {
        if (string.IsNullOrWhiteSpace(expediente) || expediente.Length > 64 ||
            expediente.Any(c => !(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'
                or '.' or '_' or '/' or '-')))
            throw new InicializacionSeguridadException("Utilice un identificador de expediente válido (1–64 caracteres, sin datos personales).");
    }

    public Task<ResultadoPrivilegiado> EjecutarAsync(OperacionPrivilegiadaLocal operacion,
        Guid usuarioId, string? rolObjetivo, string expediente, CancellationToken ct)
    {
        if (!Enum.IsDefined(operacion) || usuarioId == Guid.Empty ||
            (operacion == OperacionPrivilegiadaLocal.Designar
                ? rolObjetivo != SuperAdmin && rolObjetivo != AdminSistemas
                : rolObjetivo != null))
            throw new InicializacionSeguridadException("Operación o destino inválido.");

        ExigirExpediente(expediente);

        return _executor.ExecuteAsync(async (context, usuarios, roles, token) =>
        {
            // Autorización exclusiva primero (ejecutor), después departamentos.
            await context.BloquearGestionDepartamentosAsync(token);
            var historicos = await ComprobarRolesAsync(roles, token);
            var usuario = await usuarios.FindByIdAsync(usuarioId.ToString())
                ?? throw new InicializacionSeguridadException("El funcionario no existe.");
            var antes = await RolesPrivilegiadosAsync(usuarios, usuario);
            var eraActivo = usuario.EstadoActivo;
            var motivo = MotivosRevocacionSesion.CambioRoles;

            if (operacion != OperacionPrivilegiadaLocal.Designar && antes.Length == 0)
                throw new InicializacionSeguridadException("El funcionario no pertenece a un rol reservado.");

            // No retirar ni desactivar un SuperAdmin sin otro candidato utilizable.
            // La comprobación se hace en la misma transacción que el cambio.
            if (antes.Contains(SuperAdmin, StringComparer.Ordinal) &&
                (operacion == OperacionPrivilegiadaLocal.Retirar ||
                 (operacion == OperacionPrivilegiadaLocal.Desactivar && eraActivo) ||
                 (operacion == OperacionPrivilegiadaLocal.Designar && rolObjetivo == AdminSistemas)))
                await ExigirOtroSuperAdminAsync(context, usuarios, usuario.Id, token);

            switch (operacion)
            {
                case OperacionPrivilegiadaLocal.Designar:
                    if (antes.Length == 1 && antes[0] == rolObjetivo)
                        return new ResultadoPrivilegiado(false, 0);
                    // No propagar privilegios desde un catálogo heredado inconsistente.
                    if (historicos != 0)
                        throw new InicializacionSeguridadException("Hay claims históricos de roles reservados. Revise el catálogo antes de designar.");
                    if (!await EsElegibleAsync(context, usuarios, usuario, false, token))
                        throw new InicializacionSeguridadException("La cuenta no cumple los requisitos de designación.");
                    // Una designación a AdminSistemas no sirve para restablecer la
                    // administración principal si no queda otro SuperAdmin elegible.
                    if (rolObjetivo == AdminSistemas)
                        await ExigirOtroSuperAdminAsync(context, usuarios, usuario.Id, token);

                    foreach (var rol in antes.Where(r => r != rolObjetivo))
                        ExigirExito(await usuarios.RemoveFromRoleAsync(usuario, rol));
                    if (!antes.Contains(rolObjetivo!, StringComparer.Ordinal))
                        ExigirExito(await usuarios.AddToRoleAsync(usuario, rolObjetivo!));
                    break;

                case OperacionPrivilegiadaLocal.Retirar:
                    foreach (var rol in antes)
                        ExigirExito(await usuarios.RemoveFromRoleAsync(usuario, rol));
                    break;

                case OperacionPrivilegiadaLocal.Desactivar:
                    if (!eraActivo) return new ResultadoPrivilegiado(false, 0);
                    usuario.EstadoActivo = false;
                    motivo = MotivosRevocacionSesion.UsuarioDesactivado;
                    break;

                case OperacionPrivilegiadaLocal.Reactivar:
                    if (eraActivo) return new ResultadoPrivilegiado(false, 0);
                    if (historicos != 0 ||
                        !await EsElegibleAsync(context, usuarios, usuario, true, token))
                        throw new InicializacionSeguridadException("La cuenta o el catálogo no cumplen los requisitos de reactivación.");
                    usuario.EstadoActivo = true;
                    motivo = MotivosRevocacionSesion.RevocacionAdministrativa;
                    break;

                case OperacionPrivilegiadaLocal.RevocarSesiones:
                    // Contención de incidentes incluso para el último SuperAdmin.
                    // No altera roles, contraseña, correo ni estado de la cuenta.
                    motivo = MotivosRevocacionSesion.RevocacionAdministrativa;
                    break;
            }

            // Actualiza también EstadoActivo si cambió, mediante UserManager
            // en el mismo contexto/transacción. Invalida OTP/reset y sesiones.
            int revocadas = await _invalidacion.PrepararInvalidacionAsync(
                context, usuarios, usuario, motivo, token);
            var despues = await RolesPrivilegiadosAsync(usuarios, usuario);
            token.ThrowIfCancellationRequested();
            context.Auditorias.Add(new Auditoria
            {
                UsuarioId = null, // No fingir un actor web; expediente institucional.
                Accion = AuditActions.AdministracionPrivilegiadaLocal,
                Entidad = "Usuario", EntidadId = usuario.Id.ToString(),
                DatosAdicionales = AuditDetail.Verificado(
                    $"Operación local: {operacion}. Expediente: {expediente}. " +
                    $"Roles reservados: {MostrarRoles(antes)} -> {MostrarRoles(despues)}. " +
                    $"Estado activo: {eraActivo} -> {usuario.EstadoActivo}. Sesiones revocadas: {revocadas}."),
                DireccionIp = string.Empty, Navegador = string.Empty,
                FechaCreacion = DateTime.UtcNow
            });
            return new ResultadoPrivilegiado(true, revocadas);
        }, ct);
    }

    private static async Task<string[]> RolesPrivilegiadosAsync(UserManager<Usuario> usuarios, Usuario usuario)
    {
        var resultado = new List<string>();
        if (await usuarios.IsInRoleAsync(usuario, SuperAdmin)) resultado.Add(SuperAdmin);
        if (await usuarios.IsInRoleAsync(usuario, AdminSistemas)) resultado.Add(AdminSistemas);
        return resultado.ToArray();
    }

    private static string MostrarRoles(string[] roles) => roles.Length == 0 ? "ninguno" : string.Join(", ", roles);

    private static async Task<int> ComprobarRolesAsync(RoleManager<Rol> roles, CancellationToken ct)
    {
        var catalogo = await roles.Roles.AsNoTracking().Select(r => new { r.Id, r.Name, r.NormalizedName }).ToListAsync(ct);
        int historicos = 0;
        foreach (var nombre in new[] { SuperAdmin, AdminSistemas })
        {
            ct.ThrowIfCancellationRequested();
            var normalizado = roles.NormalizeKey(nombre);
            var candidatos = catalogo.Where(r =>
                string.Equals(r.Name?.Trim(), nombre, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.NormalizedName?.Trim(), normalizado, StringComparison.OrdinalIgnoreCase)).ToList();
            var rol = await roles.FindByNameAsync(nombre);
            if (rol == null || candidatos.Count != 1 || candidatos[0].Id != rol.Id ||
                !string.Equals(rol.Name, nombre, StringComparison.Ordinal) ||
                !string.Equals(rol.NormalizedName, normalizado, StringComparison.Ordinal))
                throw new InicializacionSeguridadException("Roles reservados ausentes o inconsistentes. Revise la inicialización.");
            historicos += (await roles.GetClaimsAsync(rol)).Count;
        }
        return historicos;
    }

    private static async Task ExigirOtroSuperAdminAsync(IApplicationDbContext context,
        UserManager<Usuario> usuarios, Guid excluido, CancellationToken ct)
    {
        foreach (var otro in await usuarios.GetUsersInRoleAsync(SuperAdmin))
        {
            ct.ThrowIfCancellationRequested();
            if (otro.Id != excluido && await EsElegibleAsync(context, usuarios, otro, false, ct))
                return;
        }
        throw new InicializacionSeguridadException("No existe otro SuperAdmin elegible. Se impidió la operación.");
    }

    // Estimación conservadora, no equivale a probar contraseña, MFA o acceso al buzón.
    private static async Task<bool> EsElegibleAsync(IApplicationDbContext context,
        UserManager<Usuario> usuarios, Usuario u, bool permitirInactivo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if ((!permitirInactivo && !u.EstadoActivo) || !u.EmailConfirmed ||
            string.IsNullOrWhiteSpace(u.Email) || string.IsNullOrWhiteSpace(u.SecurityStamp) ||
            string.IsNullOrWhiteSpace(u.Identificacion) || string.IsNullOrWhiteSpace(u.UserName) ||
            !u.DepartamentoId.HasValue || string.IsNullOrWhiteSpace(u.PasswordHash) || !await usuarios.HasPasswordAsync(u) ||
            await usuarios.IsLockedOutAsync(u))
            return false;

        if (!ReglasNombreUsuario.EsIdentificacion(u.Identificacion) ||
            !ReglasNombreUsuario.EsNombrePersistidoValido(u.UserName, u.Identificacion))
            return false;
        var nombre = usuarios.NormalizeName(u.UserName);
        var correo = usuarios.NormalizeEmail(u.Email);
        if (string.IsNullOrWhiteSpace(nombre) || string.IsNullOrWhiteSpace(correo) ||
            !string.Equals(u.NormalizedUserName, nombre, StringComparison.Ordinal) ||
            !string.Equals(u.NormalizedEmail, correo, StringComparison.Ordinal))
            return false;

        if (await usuarios.Users.AsNoTracking().CountAsync(x => x.NormalizedUserName == nombre, ct) != 1 ||
            await usuarios.Users.AsNoTracking().CountAsync(x => x.NormalizedEmail == correo, ct) != 1 ||
            await usuarios.Users.AsNoTracking().CountAsync(x => x.Identificacion == u.Identificacion, ct) != 1)
            return false;

        return await context.Departamentos.AsNoTracking().AnyAsync(
            d => d.Id == u.DepartamentoId.Value && d.EstadoActivo, ct);
    }

    private static void ExigirExito(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
            throw new InicializacionSeguridadException("Identity rechazó la operación. No se confirmó el cambio.");
    }
}
