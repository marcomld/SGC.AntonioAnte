using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Seguridad.Roles.Policies;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class AdministracionAccesosService
        : IAdministracionAccesosService
    {
        private readonly IAuthorizationTransactionExecutor
            _executor;

        private readonly IInvalidacionAutorizacionService
            _invalidacionService;

        private readonly ICurrentUserService
            _currentUserService;

        public AdministracionAccesosService(
            IAuthorizationTransactionExecutor executor,
            IInvalidacionAutorizacionService invalidacionService,
            ICurrentUserService currentUserService)
        {
            _executor = executor;
            _invalidacionService = invalidacionService;
            _currentUserService = currentUserService;
        }

        // La creación comparte el control transaccional de las demás operaciones.
        public Task<OperacionResultadoDto> CrearRolAsync(string nombre, string descripcion,
            CancellationToken cancellationToken)
        {
            var id = Guid.NewGuid();
            return _executor.ExecuteAsync(async (context, userManager, roleManager, ct) =>
            {
                await ComprobarAdministradorAsync(context, userManager, ct);

                var nombreLimpio = nombre?.Trim();
                var descripcionLimpia = descripcion?.Trim();
                if (string.IsNullOrWhiteSpace(nombreLimpio) || nombreLimpio.Length > 50 ||
                    nombreLimpio.Any(char.IsControl) ||
                    string.IsNullOrWhiteSpace(descripcionLimpia) || descripcionLimpia.Length > 250)
                    return OperacionResultadoDto.Fallo("Ingrese un nombre y una descripción válidos.");

                if (RolesReservadosPolicy.EsReservado(roleManager, nombreLimpio))
                    throw AccesoDenegado("El nombre del rol está reservado.");

                // Reconocer una confirmación previa de la misma operación ante un reintento SQL.
                var existente = await roleManager.FindByNameAsync(nombreLimpio);
                if (existente != null)
                    return existente.Id == id
                        ? OperacionResultadoDto.Exito("Rol registrado correctamente.", id)
                        : OperacionResultadoDto.Fallo("El nombre del rol ya existe.");

                var nuevoRol = new Rol { Id = id, Name = nombreLimpio, Descripcion = descripcionLimpia };
                var resultado = await roleManager.CreateAsync(nuevoRol);
                if (!resultado.Succeeded && resultado.Errors.Any(e => e.Code == "DuplicateRoleName"))
                    return OperacionResultadoDto.Fallo("El nombre del rol ya existe.");
                ComprobarResultadoIdentity(resultado);

                // Se mantiene la auditoría automática de altas de roles del DbContext.
                return OperacionResultadoDto.Exito("Rol registrado correctamente.", id);
            }, cancellationToken);
        }

        // =====================================================
        // 1. ASIGNAR O DESASIGNAR ROL
        // =====================================================

        public Task<OperacionResultadoDto> CambiarRolUsuarioAsync(
            Guid usuarioId,
            string nombreRol,
            bool asignar,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await ComprobarAdministradorAsync(
                        context, userManager, ct);

                    var usuario = await ObtenerUsuarioAsync(
                        userManager, usuarioId);

                    await ProtegerUsuarioAsync(
                        userManager, usuario);

                    var rol = await roleManager
                        .FindByNameAsync(nombreRol.Trim());

                    if (rol == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El rol especificado no existe.");
                    }

                    ProtegerRol(roleManager, rol);

                    var nombre = rol.Name!;

                    var tieneRol = await userManager
                        .IsInRoleAsync(usuario, nombre);

                    if (tieneRol == asignar)
                    {
                        return OperacionResultadoDto.Exito(
                            "No se detectaron cambios en los roles.",
                            usuario.Id);
                    }

                    IdentityResult resultado;

                    if (asignar)
                    {
                        resultado = await userManager
                            .AddToRoleAsync(usuario, nombre);
                    }
                    else
                    {
                        resultado = await userManager
                            .RemoveFromRoleAsync(usuario, nombre);
                    }

                    ComprobarResultadoIdentity(resultado);

                    var sesionesRevocadas =
                        await _invalidacionService
                            .PrepararInvalidacionAsync(
                                context,
                                userManager,
                                usuario,
                                MotivosRevocacionSesion.CambioRoles,
                                ct);

                    RegistrarAuditoria(
                        context,
                        asignar
                            ? AuditActions.AsignarRolUsuario
                            : AuditActions.DesasignarRolUsuario,
                        "Usuario",
                        usuario.Id,
                        $"Rol: {nombre}. " +
                        $"Sesiones revocadas: {sesionesRevocadas}.");

                    return OperacionResultadoDto.Exito(
                        asignar
                            ? "Rol asignado correctamente."
                            : "Rol desasignado correctamente.",
                        usuario.Id,
                        new
                        {
                            SesionesRevocadas = sesionesRevocadas
                        });
                },
                cancellationToken);
        }

        // =====================================================
        // 2. ACTUALIZAR PERMISOS DIRECTOS DE USUARIO
        // =====================================================

        public Task<OperacionResultadoDto>
            ActualizarPermisosUsuarioAsync(
                Guid usuarioId,
                List<PermissionDto> permisos,
                string versionMatriz,
                CancellationToken cancellationToken)
        {
            var solicitados = ValidarPermisos(permisos);

            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await ComprobarAdministradorAsync(
                        context, userManager, ct);

                    var usuario = await ObtenerUsuarioAsync(
                        userManager, usuarioId);

                    await ProtegerUsuarioAsync(
                        userManager, usuario);

                    // Trabajar exclusivamente con claims
                    // pertenecientes a nuestro catálogo.

                    var claimsActuales =
                        await userManager.GetClaimsAsync(usuario);

                    var claimsPermisos = claimsActuales
                        .Where(x => Permissions.EsValido(x.Type, x.Value) &&
                            PermisosDelegables.EsDelegable(x.Value))
                        .ToList();

                    var actuales = claimsPermisos
                        .Select(x => x.Value)
                        .ToHashSet(StringComparer.Ordinal);

                    var heredados = await ObtenerHeredadosAsync(userManager, roleManager, usuario, ct);

                    VersionMatriz.Exigir(versionMatriz,
                        VersionMatriz.Calcular(usuario.Id, usuario.ConcurrencyStamp, actuales, heredados));

                    // No convertir automáticamente los permisos
                    // heredados en nuevas concesiones directas.
                    // Conservar concesiones directas existentes
                    // si permanecen seleccionadas.

                    var nuevos = solicitados
                        .Where(x =>
                            !heredados.Contains(x) ||
                            actuales.Contains(x))
                        .ToHashSet(StringComparer.Ordinal);

                    var agregados = nuevos
                        .Except(actuales)
                        .ToArray();

                    var removidos = actuales
                        .Except(nuevos)
                        .ToArray();

                    if (agregados.Length == 0 &&
                        removidos.Length == 0)
                    {
                        return OperacionResultadoDto.Exito(
                            "No se detectaron cambios en los permisos.",
                            usuario.Id);
                    }

                    // Aplicar únicamente el delta.

                    var claimsRemover = claimsPermisos
                        .Where(x => removidos.Contains(x.Value))
                        .ToList();

                    if (claimsRemover.Count > 0)
                    {
                        var resultado = await userManager
                            .RemoveClaimsAsync(
                                usuario, claimsRemover);

                        ComprobarResultadoIdentity(resultado);
                    }

                    if (agregados.Length > 0)
                    {
                        var resultado = await userManager
                            .AddClaimsAsync(
                                usuario,
                                agregados.Select(x =>
                                    new Claim(
                                        Permissions.ClaimType, x)));

                        ComprobarResultadoIdentity(resultado);
                    }

                    var sesionesRevocadas =
                        await _invalidacionService
                            .PrepararInvalidacionAsync(
                                context,
                                userManager,
                                usuario,
                                MotivosRevocacionSesion.CambioPermisos,
                                ct);

                    RegistrarAuditoria(
                        context,
                        AuditActions.ActualizarPermisosDirectosUsuario,
                        "Usuario",
                        usuario.Id,
                        ConstruirDetalle(
                            agregados,
                            removidos,
                            sesionesRevocadas));

                    return OperacionResultadoDto.Exito(
                        "Permisos del funcionario actualizados.",
                        usuario.Id,
                        new
                        {
                            Agregados = agregados.Length,
                            Removidos = removidos.Length,
                            SesionesRevocadas = sesionesRevocadas
                        });
                },
                cancellationToken);
        }

        // =====================================================
        // 3. ASIGNAR UN PERMISO DIRECTO
        // =====================================================

        public Task<OperacionResultadoDto>
            AsignarPermisoUsuarioAsync(
                Guid usuarioId,
                string tipoClaim,
                string valorClaim,
                CancellationToken cancellationToken)
        {
            if (tipoClaim != Permissions.ClaimType)
            {
                throw new AuthException(
                    AuthErrorCodes.ValidacionFallida,
                    "El tipo de claim no está permitido.",
                    400);
            }

            var permiso = valorClaim;

            ValidarPermisos(new List<PermissionDto>
            {
                new PermissionDto
                {
                    TipoClaim = tipoClaim,
                    ValorClaim = permiso
                }
            });

            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await ComprobarAdministradorAsync(
                        context, userManager, ct);

                    var usuario = await ObtenerUsuarioAsync(
                        userManager, usuarioId);

                    await ProtegerUsuarioAsync(
                        userManager, usuario);

                    var actuales =
                        await userManager.GetClaimsAsync(usuario);

                    if (actuales.Any(x =>
                        x.Type == Permissions.ClaimType &&
                        x.Value == permiso))
                    {
                        return OperacionResultadoDto.Exito(
                            "El permiso ya está asignado.",
                            usuario.Id);
                    }

                    if ((await ObtenerHeredadosAsync(userManager, roleManager, usuario, ct)).Contains(permiso))
                        return OperacionResultadoDto.Exito("El permiso ya se hereda por rol.", usuario.Id);

                    var resultado = await userManager
                        .AddClaimAsync(
                            usuario,
                            new Claim(
                                Permissions.ClaimType,
                                permiso));

                    ComprobarResultadoIdentity(resultado);

                    var sesionesRevocadas =
                        await _invalidacionService
                            .PrepararInvalidacionAsync(
                                context,
                                userManager,
                                usuario,
                                MotivosRevocacionSesion.CambioPermisos,
                                ct);

                    RegistrarAuditoria(
                        context,
                        AuditActions.AsignarPermisoUsuario,
                        "Usuario",
                        usuario.Id,
                        $"Permiso asignado: {permiso}. " +
                        $"Sesiones revocadas: {sesionesRevocadas}.");

                    return OperacionResultadoDto.Exito(
                        "Permiso asignado correctamente.",
                        usuario.Id,
                        new
                        {
                            SesionesRevocadas = sesionesRevocadas
                        });
                },
                cancellationToken);
        }

        // =====================================================
        // 4. ACTUALIZAR PERMISOS DE UN ROL
        // =====================================================

        public Task<OperacionResultadoDto>
            ActualizarPermisosRolAsync(
                Guid rolId,
                List<PermissionDto> permisos,
                string versionMatriz,
                CancellationToken cancellationToken)
        {
            var nuevos = ValidarPermisos(permisos);

            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await ComprobarAdministradorAsync(
                        context, userManager, ct);

                    var rol = await roleManager
                        .FindByIdAsync(rolId.ToString());

                    if (rol == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El rol especificado no existe.");
                    }

                    ProtegerRol(roleManager, rol);

                    if (PerfilInicial.EsBase(rol.Name) || PerfilInicial.EsBase(rol.NormalizedName))
                        throw AccesoDenegado("La matriz de FuncionarioBase es fija.");

                    var claimsActuales =
                        await roleManager.GetClaimsAsync(rol);

                    var claimsPermisos = claimsActuales
                        .Where(x => Permissions.EsValido(x.Type, x.Value) &&
                            PermisosDelegables.EsDelegable(x.Value))
                        .ToList();

                    var actuales = claimsPermisos
                        .Select(x => x.Value)
                        .ToHashSet(StringComparer.Ordinal);

                    VersionMatriz.Exigir(versionMatriz,
                        VersionMatriz.Calcular(rol.Id, rol.ConcurrencyStamp, actuales));

                    var agregados = nuevos
                        .Except(actuales)
                        .ToArray();

                    var removidos = actuales
                        .Except(nuevos)
                        .ToArray();

                    if (agregados.Length == 0 &&
                        removidos.Length == 0)
                    {
                        return OperacionResultadoDto.Exito(
                            "No se detectaron cambios en el rol.",
                            rol.Id);
                    }

                    var usuariosAfectados =
                        await userManager.GetUsersInRoleAsync(
                            rol.Name!);

                    // No modificar indirectamente las
                    // autorizaciones de cuentas privilegiadas.

                    foreach (var usuario in usuariosAfectados)
                    {
                        await ProtegerUsuarioAsync(
                            userManager, usuario);
                    }

                    foreach (var claim in claimsPermisos.Where(
                        x => removidos.Contains(x.Value)))
                    {
                        var resultado = await roleManager
                            .RemoveClaimAsync(rol, claim);

                        ComprobarResultadoIdentity(resultado);
                    }

                    foreach (var permiso in agregados)
                    {
                        var resultado = await roleManager
                            .AddClaimAsync(
                                rol,
                                new Claim(
                                    Permissions.ClaimType,
                                    permiso));

                        ComprobarResultadoIdentity(resultado);
                    }

                    var sesionesRevocadas = 0;

                    foreach (var usuario in usuariosAfectados
                        .OrderBy(x => x.Id))
                    {
                        sesionesRevocadas +=
                            await _invalidacionService
                                .PrepararInvalidacionAsync(
                                    context,
                                    userManager,
                                    usuario,
                                    MotivosRevocacionSesion.CambioPermisos,
                                    ct);
                    }

                    RegistrarAuditoria(
                        context,
                        AuditActions.ActualizarPermisosRol,
                        "Rol",
                        rol.Id,
                        ConstruirDetalle(
                            agregados,
                            removidos,
                            sesionesRevocadas));

                    return OperacionResultadoDto.Exito(
                        "Matriz de permisos actualizada.",
                        rol.Id,
                        new
                        {
                            UsuariosAfectados =
                                usuariosAfectados.Count,

                            SesionesRevocadas =
                                sesionesRevocadas
                        });
                },
                cancellationToken);
        }

        // =====================================================
        // 5. ACTUALIZAR ROL
        // =====================================================

        public Task<OperacionResultadoDto> ActualizarRolAsync(
            Guid rolId,
            string nombre,
            string descripcion,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await ComprobarAdministradorAsync(
                        context, userManager, ct);

                    var rol = await roleManager
                        .FindByIdAsync(rolId.ToString());

                    if (rol == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El rol especificado no existe.");
                    }

                    ProtegerRol(roleManager, rol);

                    var nuevoNombre = nombre?.Trim();

                    var nuevaDescripcion = descripcion?.Trim();
                    if (string.IsNullOrWhiteSpace(nuevoNombre) || nuevoNombre.Length > 50 ||
                        nuevoNombre.Any(char.IsControl) || string.IsNullOrWhiteSpace(nuevaDescripcion) ||
                        nuevaDescripcion.Length > 250)
                        return OperacionResultadoDto.Fallo("Ingrese un nombre y una descripción válidos.");

                    if (RolesReservadosPolicy.EsReservado(roleManager, nuevoNombre))
                    {
                        throw AccesoDenegado(
                            "El nombre del rol está reservado.");
                    }

                    var nombreAnterior = rol.Name!;

                    var cambioNombre = !string.Equals(
                        nombreAnterior,
                        nuevoNombre,
                        StringComparison.Ordinal);

                    if (cambioNombre && (PerfilInicial.EsBase(nombreAnterior) || PerfilInicial.EsBase(nuevoNombre)))
                        throw AccesoDenegado("No se puede cambiar el nombre del perfil inicial ni convertir otro rol en él.");

                    var cambioDescripcion =
                        rol.Descripcion != nuevaDescripcion;

                    if (!cambioNombre && !cambioDescripcion)
                    {
                        return OperacionResultadoDto.Exito(
                            "No se detectaron cambios en el rol.",
                            rol.Id);
                    }

                    var duplicado = await roleManager
                        .FindByNameAsync(nuevoNombre);

                    if (duplicado != null &&
                        duplicado.Id != rol.Id)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El nombre del rol ya existe.");
                    }

                    // Obtener integrantes utilizando el
                    // nombre anterior antes de modificarlo.

                    IList<Usuario> usuariosAfectados =
                        new List<Usuario>();

                    if (cambioNombre)
                    {
                        usuariosAfectados =
                            await userManager
                                .GetUsersInRoleAsync(nombreAnterior);

                        foreach (var usuario in usuariosAfectados)
                        {
                            await ProtegerUsuarioAsync(
                                userManager, usuario);
                        }
                    }

                    rol.Name = nuevoNombre;

                    rol.Descripcion = nuevaDescripcion;

                    var resultado =
                        await roleManager.UpdateAsync(rol);

                    ComprobarResultadoIdentity(resultado);

                    var sesionesRevocadas = 0;

                    foreach (var usuario in usuariosAfectados
                        .OrderBy(x => x.Id))
                    {
                        sesionesRevocadas +=
                            await _invalidacionService
                                .PrepararInvalidacionAsync(
                                    context,
                                    userManager,
                                    usuario,
                                    MotivosRevocacionSesion.CambioRoles,
                                    ct);
                    }

                    // La modificación del rol se registra
                    // también mediante la auditoría automática.

                    return OperacionResultadoDto.Exito(
                        "Rol actualizado correctamente.",
                        rol.Id,
                        new
                        {
                            CambioNombre = cambioNombre,

                            UsuariosAfectados =
                                usuariosAfectados.Count,

                            SesionesRevocadas =
                                sesionesRevocadas
                        });
                },
                cancellationToken);
        }

        // =====================================================
        // 6. ELIMINAR ROL SIN INTEGRANTES
        // =====================================================

        public Task<OperacionResultadoDto> EliminarRolAsync(
            Guid rolId,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await ComprobarAdministradorAsync(
                        context, userManager, ct);

                    var rol = await roleManager
                        .FindByIdAsync(rolId.ToString());

                    if (rol == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El rol especificado no existe.");
                    }

                    ProtegerRol(roleManager, rol);

                    if (PerfilInicial.EsBase(rol.Name) || PerfilInicial.EsBase(rol.NormalizedName))
                        throw AccesoDenegado("No se puede eliminar el perfil inicial del sistema.");

                    var usuarios =
                        await userManager.GetUsersInRoleAsync(
                            rol.Name!);

                    if (usuarios.Count > 0)
                    {
                        return OperacionResultadoDto.Fallo(
                            "No puede eliminar un rol que todavía " +
                            "tiene funcionarios asignados.");
                    }

                    var nombre = rol.Name;

                    var resultado =
                        await roleManager.DeleteAsync(rol);

                    ComprobarResultadoIdentity(resultado);

                    return OperacionResultadoDto.Exito(
                        $"Rol '{nombre}' eliminado correctamente.",
                        rolId);
                },
                cancellationToken);
        }

        // =====================================================
        // 7. VALIDACIÓN DE ADMINISTRADOR
        // =====================================================

        private async Task ComprobarAdministradorAsync(
            IApplicationDbContext context,
            UserManager<Usuario> userManager,
            CancellationToken cancellationToken)
        {
            var actorId =
                _currentUserService.UsuarioIdGuid;

            var sesionId =
                _currentUserService.SesionId;

            if (!actorId.HasValue || actorId.Value == Guid.Empty ||
                !sesionId.HasValue || sesionId.Value == Guid.Empty)
            {
                throw new AuthException(
                    AuthErrorCodes.TokenInvalido,
                    "No existe una identidad autenticada.",
                    401);
            }

            var actor = await userManager
                .FindByIdAsync(actorId.Value.ToString());

            if (actor == null || !actor.EstadoActivo || !actor.EmailConfirmed ||
                string.IsNullOrWhiteSpace(actor.Email) || string.IsNullOrWhiteSpace(actor.SecurityStamp) ||
                !await userManager.HasPasswordAsync(actor) || await userManager.IsLockedOutAsync(actor))
            {
                throw AccesoDenegado(
                    "La cuenta administrativa no está autorizada.");
            }

            var ahora = DateTime.UtcNow;

            var sesionValida = await context.SesionesUsuario
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == sesionId.Value &&
                    x.UsuarioId == actorId.Value &&
                    x.FechaRevocacion == null &&
                    x.FechaExpiracion > ahora &&
                    x.SecurityStamp == actor.SecurityStamp,
                    cancellationToken);

            if (!sesionValida)
            {
                throw new AuthException(
                    AuthErrorCodes.SesionRevocada,
                    "La sesión administrativa dejó de estar autorizada.",
                    401);
            }

            if (!await userManager.IsInRoleAsync(
                actor, RolesReservadosPolicy.SuperAdmin))
            {
                throw AccesoDenegado(
                    "Esta operación requiere autorización de SuperAdmin.");
            }
        }

        // =====================================================
        // 8. PROTECCIÓN DE USUARIOS Y ROLES
        // =====================================================

        private async Task ProtegerUsuarioAsync(
            UserManager<Usuario> userManager,
            Usuario usuario)
        {
            if (_currentUserService.UsuarioIdGuid == usuario.Id)
            {
                throw AccesoDenegado(
                    "No puede modificar sus propios privilegios.");
            }

            if (await userManager.IsInRoleAsync(
                    usuario, RolesReservadosPolicy.SuperAdmin) ||
                await userManager.IsInRoleAsync(
                    usuario, RolesReservadosPolicy.AdminSistemas))
            {
                throw AccesoDenegado(
                    "Las cuentas administrativas requieren " +
                    "un procedimiento específico.");
            }
        }

        private static void ProtegerRol(RoleManager<Rol> manager, Rol rol)
        {
            if (RolesReservadosPolicy.EsReservado(manager, rol))
                throw AccesoDenegado("No está permitido modificar un rol reservado.");
        }

        private static async Task<Usuario> ObtenerUsuarioAsync(
            UserManager<Usuario> userManager,
            Guid usuarioId)
        {
            var usuario = await userManager
                .FindByIdAsync(usuarioId.ToString());

            return usuario ?? throw new AuthException(
                AuthErrorCodes.ValidacionFallida,
                "El funcionario especificado no existe.",
                400);
        }

        // =====================================================
        // 9. VALIDACIÓN DE PERMISOS
        // =====================================================

        private static async Task<HashSet<string>> ObtenerHeredadosAsync(
            UserManager<Usuario> manager, RoleManager<Rol> roles, Usuario usuario, CancellationToken ct)
        {
            var valores = new HashSet<string>(StringComparer.Ordinal);
            foreach (var nombre in await manager.GetRolesAsync(usuario))
            {
                ct.ThrowIfCancellationRequested();
                var rol = await roles.FindByNameAsync(nombre);
                if (rol == null)
                    throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                        "Los roles cambiaron. Actualice la matriz.", 409);
                if (PermisosDelegables.EsRolFijo(rol.Name) || PermisosDelegables.EsRolFijo(rol.NormalizedName))
                    continue;
                foreach (var c in await roles.GetClaimsAsync(rol))
                    if (Permissions.EsValido(c.Type, c.Value) && PermisosDelegables.EsDelegable(c.Value))
                        valores.Add(c.Value);
            }
            return valores;
        }

        private static HashSet<string> ValidarPermisos(
            IEnumerable<PermissionDto> permisos)
        {
            if (permisos == null)
            {
                throw new AuthException(
                    AuthErrorCodes.ValidacionFallida,
                    "La lista de permisos es obligatoria.",
                    400);
            }

            var resultado = new HashSet<string>(
                StringComparer.Ordinal);

            foreach (var permiso in permisos)
            {
                if (permiso == null ||
                    !Permissions.EsValido(permiso.TipoClaim, permiso.ValorClaim))
                {
                    throw new AuthException(
                        AuthErrorCodes.ValidacionFallida,
                        "La solicitud contiene permisos no válidos.",
                        400);
                }

                if (!PermisosDelegables.EsDelegable(permiso.ValorClaim))
                    throw new AuthException(
                        AuthErrorCodes.ValidacionFallida,
                        "La solicitud contiene permisos reservados o no delegables.",
                        400);

                resultado.Add(permiso.ValorClaim);
            }

            return resultado;
        }

        // =====================================================
        // 10. RESULTADOS DE IDENTITY
        // =====================================================

        private static void ComprobarResultadoIdentity(
            IdentityResult resultado)
        {
            if (resultado.Succeeded)
                return;

            if (resultado.Errors.Any(x =>
                x.Code == "ConcurrencyFailure"))
            {
                throw new AuthException(
                    AuthErrorCodes.ConflictoConcurrencia,
                    "Los accesos fueron modificados " +
                    "por otra operación.",
                    409);
            }

            throw new InvalidOperationException(
                "No se pudo completar la modificación de accesos.");
        }

        private static AuthException AccesoDenegado(
            string mensaje)
        {
            return new AuthException(
                AuthErrorCodes.AccesoDenegado,
                mensaje,
                403);
        }

        // =====================================================
        // 11. AUDITORÍA
        // =====================================================

        private void RegistrarAuditoria(
            IApplicationDbContext context,
            string accion,
            string entidad,
            Guid entidadId,
            string detalle)
        {
            context.Auditorias.Add(new Auditoria
            {
                UsuarioId =
                    _currentUserService.UsuarioIdGuid,

                Accion = accion,

                Entidad = entidad,

                EntidadId = entidadId.ToString(),

                DatosAdicionales = AuditDetail.Verificado(detalle),

                DireccionIp =
                    _currentUserService.IpAddress,

                Navegador =
                    _currentUserService.UserAgent,

                FechaCreacion = DateTime.UtcNow
            });
        }

        private static string ConstruirDetalle(
            string[] agregados,
            string[] removidos,
            int sesionesRevocadas)
        {
            return
                $"Agregados: [{string.Join(", ", agregados)}]. " +
                $"Removidos: [{string.Join(", ", removidos)}]. " +
                $"Sesiones revocadas: {sesionesRevocadas}.";
        }
    }
}
