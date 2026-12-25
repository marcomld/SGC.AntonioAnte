using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class SesionService : ISesionService
    {
        private readonly ApplicationDbContext _context;
        private readonly ITokenService _tokenService;
        private readonly ISesionTransactionExecutor _executor;
        private readonly ICurrentUserService _currentUserService;
        private readonly SessionSettings _settings;
        private readonly IRevocacionSesionService _revocacionService;

        public SesionService(
            ApplicationDbContext context,
            ITokenService tokenService,
            ISesionTransactionExecutor executor,
            ICurrentUserService currentUserService,
            IOptions<SessionSettings> settings,
            IRevocacionSesionService revocacionService)
        {
            _context = context;
            _tokenService = tokenService;
            _executor = executor;
            _currentUserService = currentUserService;
            _settings = settings.Value;
            _revocacionService = revocacionService;
        }

        // =====================================================
        // 1. CREACIÓN DE SESIÓN
        // =====================================================

        private const string ProveedorSesionMfa = "SGC.MfaSesion";
        private const string ValorSesionMfa = "TOTP.v1";

        public async Task<ResultadoSesion> PrepararSesionMfaAsync(
            IApplicationDbContext context, MfaSesionAcreditada prueba,
            string? refreshTokenAnterior, CancellationToken ct)
        {
            if (context is not ApplicationDbContext db ||
                db.Database.CurrentTransaction == null ||
                !prueba.IntentarConsumir(context))
                throw new InvalidOperationException("La sesión requiere acreditar MFA en la transacción vigente.");

            var usuarioId = prueba.UsuarioId;
            var securityStampVerificado = prueba.Sello;
            var recordarme = prueba.Recordarme;
            var sesionId = Guid.NewGuid();
            var refreshToken = _tokenService.GenerarRefreshToken();
            var refreshTokenHash = _tokenService.CalcularHashRefreshToken(refreshToken);
            var revocacionPorLimite = false;
            var ahora = DateTime.UtcNow;

            var usuario = await db.Users
                .SingleOrDefaultAsync(
                    x => x.Id == usuarioId,
                    ct);

            if (usuario == null ||
                !usuario.EstadoActivo ||
                !usuario.TwoFactorEnabled ||
                !usuario.EmailConfirmed ||
                string.IsNullOrWhiteSpace(usuario.Email) ||
                string.IsNullOrWhiteSpace(usuario.PasswordHash) ||
                string.IsNullOrWhiteSpace(usuario.SecurityStamp) ||
                usuario.SecurityStamp !=
                    securityStampVerificado ||
                (usuario.LockoutEnabled &&
                 usuario.LockoutEnd.HasValue &&
                 usuario.LockoutEnd.Value >
                    DateTimeOffset.UtcNow))
            {
                throw new AuthException(
                    AuthErrorCodes.CredencialesInvalidas,
                    "No se pudo autorizar el inicio de sesión.");
            }

            var sesionesActivas = await db.SesionesUsuario
                .Where(x =>
                    x.UsuarioId == usuarioId &&
                    x.FechaRevocacion == null &&
                    x.FechaExpiracion > ahora &&
                    x.SecurityStamp ==
                        usuario.SecurityStamp)
                .OrderBy(x => x.FechaCreacion)
                .ThenBy(x => x.Id)
                .ToListAsync(ct);

            // Las sesiones históricas no acreditan MFA; no cuentan al límite.
            var idsMarcados = await db.Set<IdentityUserToken<Guid>>()
                .Where(t => t.UserId == usuarioId && t.LoginProvider == ProveedorSesionMfa &&
                            t.Value == ValorSesionMfa)
                .Select(t => t.Name).ToListAsync(ct);
            var marcas = new HashSet<string>(idsMarcados, StringComparer.Ordinal);
            foreach (var anterior in sesionesActivas.Where(x => !marcas.Contains(x.Id.ToString("D"))).ToList())
            {
                Revocar(db, anterior, MotivosRevocacionSesion.MfaRequerido, ahora, usuarioId);
                sesionesActivas.Remove(anterior);
            }

            // Reemplazar una sesión previa del mismo
            // navegador, si pertenece a este usuario.
            if (!string.IsNullOrWhiteSpace(
                    refreshTokenAnterior) &&
                refreshTokenAnterior.Length == 43)
            {
                var hashAnterior =
                    _tokenService.CalcularHashRefreshToken(
                        refreshTokenAnterior);

                var sesionAnterior =
                    sesionesActivas.FirstOrDefault(x =>
                        _tokenService.CompararHashes(
                            x.RefreshTokenHash,
                            hashAnterior));

                if (sesionAnterior != null)
                {
                    Revocar(
                        db,
                        sesionAnterior,
                        MotivosRevocacionSesion
                            .SesionReemplazada,
                        ahora, usuarioId);

                    sesionesActivas.Remove(
                        sesionAnterior);
                }
            }

            if (sesionesActivas.Count >=
                _settings.MaxActiveSessions)
            {
                if (!_settings.RevokeOldestSession)
                {
                    throw new AuthException(
                        AuthErrorCodes.LimiteSesiones,
                        "Se alcanzó el límite de sesiones activas.",
                        409);
                }

                var cantidadRevocar =
                    sesionesActivas.Count -
                    _settings.MaxActiveSessions + 1;

                foreach (var sesionAnterior in
                    sesionesActivas.Take(cantidadRevocar))
                {
                    Revocar(
                        db,
                        sesionAnterior,
                        MotivosRevocacionSesion.LimiteSesiones,
                        ahora, usuarioId);

                    revocacionPorLimite = true;
                }
            }

            var nuevaSesion = new SesionUsuario
            {
                Id = sesionId,

                UsuarioId = usuarioId,

                RefreshTokenHash = refreshTokenHash,

                FechaCreacion = ahora,

                FechaExpiracion = recordarme
                    ? ahora.AddDays(_settings.RememberMeDays)
                    : ahora.AddHours(_settings.NormalSessionHours),

                Recordarme = recordarme,

                SecurityStamp =
                    usuario.SecurityStamp ?? string.Empty,

                DireccionIp = Limitar(
                    _currentUserService.IpAddress,
                    45),

                Navegador = Limitar(
                    _currentUserService.UserAgent,
                    512)
            };

            db.SesionesUsuario.Add(nuevaSesion);
            db.Set<IdentityUserToken<Guid>>().Add(new IdentityUserToken<Guid>
            {
                UserId = usuarioId, LoginProvider = ProveedorSesionMfa,
                Name = sesionId.ToString("D"), Value = ValorSesionMfa
            });

            RegistrarAuditoria(
                db,
                usuarioId,
                AuditActions.SesionCreada,
                nuevaSesion.Id,
                "Nueva sesión de autenticación creada.",
                ahora, usuarioId);

            RegistrarAuditoria(
                db,
                usuarioId,
                AuditActions.LoginExitoso,
                nuevaSesion.Id,
                "Inicio de sesión autorizado.",
                ahora, usuarioId);

            return await ConstruirResultadoAsync(
                db,
                usuario,
                nuevaSesion,
                refreshToken,
                revocacionPorLimite,
                ct);
        }

        // =====================================================
        // 2. RENOVACIÓN DE SESIÓN
        // =====================================================

        public async Task<ResultadoSesion> RenovarSesionAsync(
            string refreshToken,
            CancellationToken cancellationToken)
        {
            ValidarFormatoRefreshToken(refreshToken);

            var hashRecibido =
                _tokenService.CalcularHashRefreshToken(
                    refreshToken);

            var localizacion = await LocalizarTokenAsync(
                hashRecibido,
                cancellationToken);

            if (localizacion == null)
                throw SesionInvalida();

            // Generación fuera del bloque reintentable.
            var nuevoRefreshToken =
                _tokenService.GenerarRefreshToken();

            var nuevoHash =
                _tokenService.CalcularHashRefreshToken(
                    nuevoRefreshToken);

            var historialId = Guid.NewGuid();

            // Los errores que requieren persistir una revocación
            // se devuelven como resultado de la transacción.
            var resultado = await _executor.ExecuteAsync<
                (ResultadoSesion? Sesion, AuthException? Error)>(
                localizacion.Value.UsuarioId,
                async (db, ct) =>
                {
                    var ahora = DateTime.UtcNow;

                    var sesion = await db.SesionesUsuario
                        .Include(x => x.Usuario)
                        .SingleOrDefaultAsync(
                            x => x.Id ==
                                localizacion.Value.SesionId,
                            ct);

                    if (sesion == null)
                        return (null, SesionInvalida());

                    try
                    {
                        if (!sesion.Usuario.TwoFactorEnabled ||
                            !await TieneMarcaMfaAsync(db, sesion.UsuarioId, sesion.Id, ct))
                        {
                            if (!sesion.FechaRevocacion.HasValue && sesion.FechaExpiracion > ahora)
                                Revocar(db, sesion, MotivosRevocacionSesion.MfaRequerido, ahora, null);
                            throw new AuthException(AuthErrorCodes.SesionRevocada,
                                "La sesión requiere autenticación de doble factor.", 401);
                        }
                        ComprobarVigencia(
                            sesion,
                            sesion.Usuario,
                            ahora);
                    }
                    catch (AuthException ex)
                    {
                        // Sesiones históricas sin correo confirmado: no rotar ni emitir JWT.
                        // Persistir la revocación dentro del bloqueo si aún estaban vigentes.
                        if ((!sesion.Usuario.EmailConfirmed || string.IsNullOrWhiteSpace(sesion.Usuario.Email)) &&
                            !sesion.FechaRevocacion.HasValue && sesion.FechaExpiracion > ahora)
                        {
                            Revocar(db, sesion, MotivosRevocacionSesion.CorreoNoVerificado, ahora, null);
                        }
                        RegistrarAuditoria(db, sesion.UsuarioId, AuditActions.RefreshRechazado,
                            sesion.Id, "Renovación rechazada: sesión sin vigencia o autorización.", ahora, null);
                        return (null, ex);
                    }

                    // Recuperar el resultado de una rotación
                    // que pudo haberse confirmado anteriormente.
                    var rotacionConfirmada =
                        await db.RefreshTokensUtilizados
                            .AnyAsync(x =>
                                x.Id == historialId &&
                                x.SesionId == sesion.Id &&
                                x.TokenHash == hashRecibido,
                                ct);

                    if (rotacionConfirmada &&
                        _tokenService.CompararHashes(
                            sesion.RefreshTokenHash,
                            nuevoHash))
                    {
                        var resultadoPrevio =
                            await ConstruirResultadoAsync(
                                db,
                                sesion.Usuario,
                                sesion,
                                nuevoRefreshToken,
                                false,
                                ct);

                        return (resultadoPrevio, null);
                    }

                    if (!_tokenService.CompararHashes(
                            sesion.RefreshTokenHash,
                            hashRecibido))
                    {
                        var tokenUtilizado =
                            await db.RefreshTokensUtilizados
                                .SingleOrDefaultAsync(x =>
                                    x.SesionId == sesion.Id &&
                                    x.TokenHash == hashRecibido,
                                    ct);

                        if (tokenUtilizado == null)
                            return (null, SesionInvalida());

                        var segundosTranscurridos =
                            (ahora -
                             tokenUtilizado.FechaUtilizacion)
                            .TotalSeconds;

                        // No emitir un nuevo token si el anterior
                        // ya fue consumido.
                        if (segundosTranscurridos >= 0 &&
                            segundosTranscurridos <=
                                _settings.RefreshConcurrencySeconds)
                        {
                            return (
                                null,
                                new AuthException(
                                    AuthErrorCodes
                                        .RenovacionConcurrente,
                                    "Otra solicitud renovó la sesión.",
                                    409));
                        }

                        // Reutilización fuera de la ventana:
                        // revocar únicamente la sesión afectada.
                        Revocar(
                            db,
                            sesion,
                            MotivosRevocacionSesion
                                .ReutilizacionRefreshToken,
                            ahora, null);

                        RegistrarAuditoria(
                            db,
                            sesion.UsuarioId,
                            AuditActions.RefreshTokenReutilizado,
                            sesion.Id,
                            "Reutilización detectada de una " +
                            "credencial de renovación consumida.",
                            ahora, null);

                        return (
                            null,
                            new AuthException(
                                AuthErrorCodes
                                    .RefreshTokenReutilizado,
                                "La sesión fue revocada por seguridad.",
                                401));
                    }

                    db.RefreshTokensUtilizados.Add(
                        new RefreshTokenUtilizado
                        {
                            Id = historialId,

                            SesionId = sesion.Id,

                            TokenHash =
                                sesion.RefreshTokenHash,

                            FechaUtilizacion = ahora,

                            FechaExpiracion =
                                sesion.FechaExpiracion
                        });

                    // Rotar sin ampliar la expiración absoluta.
                    sesion.RefreshTokenHash = nuevoHash;

                    sesion.FechaUltimaRenovacion = ahora;

                    var nuevaCredencial =
                        await ConstruirResultadoAsync(
                            db,
                            sesion.Usuario,
                            sesion,
                            nuevoRefreshToken,
                            false,
                            ct);

                    return (nuevaCredencial, null);
                },
                cancellationToken);

            // Lanzar después de confirmar la transacción:
            // una revocación no debe quedar revertida.
            if (resultado.Error != null)
                throw resultado.Error;

            return resultado.Sesion
                ?? throw SesionInvalida();
        }

        // =====================================================
        // 3. VALIDACIÓN DE SESIÓN
        // =====================================================

        public async Task<bool> ValidarSesionAsync(
            Guid usuarioId,
            Guid sesionId,
            CancellationToken cancellationToken)
        {
            var ahora = DateTime.UtcNow;
            var nombreMarca = sesionId.ToString("D");
            var marcas = _context.Set<IdentityUserToken<Guid>>();

            return await _context.SesionesUsuario
                .AsNoTracking()
                .AnyAsync(x =>
                    x.Id == sesionId &&
                    x.UsuarioId == usuarioId &&
                    x.FechaRevocacion == null &&
                    x.FechaExpiracion > ahora &&
                    x.Usuario.EstadoActivo &&
                    x.Usuario.TwoFactorEnabled &&
                    marcas.Any(t =>
                        t.UserId == usuarioId && t.LoginProvider == ProveedorSesionMfa &&
                        t.Name == nombreMarca && t.Value == ValorSesionMfa) &&
                    x.Usuario.EmailConfirmed &&
                    !string.IsNullOrWhiteSpace(x.Usuario.Email) &&
                    !string.IsNullOrWhiteSpace(x.Usuario.PasswordHash) &&
                    !string.IsNullOrWhiteSpace(x.Usuario.SecurityStamp) &&
                    x.SecurityStamp == x.Usuario.SecurityStamp,
                    cancellationToken);
        }

        // =====================================================
        // 4. REVOCACIÓN INDIVIDUAL
        // =====================================================

        public Task<bool> RevocarSesionAsync(
            Guid usuarioId,
            Guid sesionId,
            string motivo,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(
                usuarioId,
                async (db, ct) =>
                {
                    var sesion = await db.SesionesUsuario
                        .SingleOrDefaultAsync(x =>
                            x.Id == sesionId &&
                            x.UsuarioId == usuarioId,
                            ct);

                    if (sesion == null)
                        return false;

                    if (sesion.FechaRevocacion.HasValue)
                        return true;

                    var ahora = DateTime.UtcNow;

                    Revocar(db, sesion, motivo, ahora, _currentUserService.UsuarioIdGuid);

                    if (motivo == MotivosRevocacionSesion.Logout)
                    {
                        RegistrarAuditoria(
                            db,
                            usuarioId,
                            AuditActions.Logout,
                            sesion.Id,
                            "Cierre de sesión manual.",
                            ahora, _currentUserService.UsuarioIdGuid);
                    }

                    return true;
                },
                cancellationToken);
        }

        // =====================================================
        // 5. REVOCACIÓN MEDIANTE REFRESH TOKEN
        // =====================================================

        public async Task<bool> RevocarSesionPorRefreshTokenAsync(
            string refreshToken,
            string motivo,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(refreshToken) ||
                refreshToken.Length != 43)
            {
                return false;
            }

            var hash =
                _tokenService.CalcularHashRefreshToken(
                    refreshToken);

            var localizacion = await LocalizarTokenAsync(
                hash,
                cancellationToken);

            if (localizacion == null)
                return false;

            return await _executor.ExecuteAsync(
                localizacion.Value.UsuarioId,
                async (db, ct) =>
                {
                    var sesion = await db.SesionesUsuario
                        .SingleOrDefaultAsync(
                            x => x.Id ==
                                localizacion.Value.SesionId,
                            ct);

                    if (sesion == null)
                        return false;

                    if (sesion.FechaRevocacion.HasValue)
                        return true;

                    // Un token histórico no puede autorizar
                    // por sí mismo un cierre de sesión.
                    if (!_tokenService.CompararHashes(
                            sesion.RefreshTokenHash,
                            hash))
                    {
                        return false;
                    }

                    var ahora = DateTime.UtcNow;

                    Revocar(db, sesion, motivo, ahora, sesion.UsuarioId);

                    if (motivo == MotivosRevocacionSesion.Logout)
                    {
                        RegistrarAuditoria(
                            db,
                            sesion.UsuarioId,
                            AuditActions.Logout,
                            sesion.Id,
                            "Cierre de sesión mediante " +
                            "credencial de renovación.",
                            ahora, sesion.UsuarioId);
                    }

                    return true;
                },
                cancellationToken);
        }

        // =====================================================
        // 6. REVOCACIÓN GLOBAL
        // =====================================================

        public Task<int> RevocarTodasLasSesionesAsync(
            Guid usuarioId,
            string motivo,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(
                usuarioId,
                (db, ct) =>
                    _revocacionService.PrepararRevocacionAsync(
                        db,
                        usuarioId,
                        motivo,
                        DateTime.UtcNow,
                        ct),
                cancellationToken);
        }

        // =====================================================
        // 7. MÉTODOS AUXILIARES
        // =====================================================

        private async Task<
            (Guid SesionId, Guid UsuarioId)?>
            LocalizarTokenAsync(
                string hash,
                CancellationToken cancellationToken)
        {
            var actual = await _context.SesionesUsuario
                .AsNoTracking()
                .Where(x => x.RefreshTokenHash == hash)
                .Select(x => new
                {
                    SesionId = x.Id,
                    x.UsuarioId
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (actual != null)
            {
                return (actual.SesionId, actual.UsuarioId);
            }

            var historico = await _context
                .RefreshTokensUtilizados
                .AsNoTracking()
                .Where(x => x.TokenHash == hash)
                .Select(x => new
                {
                    x.SesionId,
                    x.Sesion.UsuarioId
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (historico != null)
            {
                return (
                    historico.SesionId,
                    historico.UsuarioId);
            }

            return null;
        }

        private async Task<ResultadoSesion>
            ConstruirResultadoAsync(
                ApplicationDbContext db,
                Usuario usuario,
                SesionUsuario sesion,
                string refreshToken,
                bool sesionAnteriorRevocada,
                CancellationToken cancellationToken)
        {
            var roles = await (
                from usuarioRol in db.UserRoles
                join rol in db.Roles
                    on usuarioRol.RoleId equals rol.Id
                where usuarioRol.UserId == usuario.Id
                select rol.Name!
            ).ToListAsync(cancellationToken);

            var accessToken =
                _tokenService.GenerarAccessToken(
                    usuario,
                    sesion.Id,
                    roles,
                    sesion.FechaExpiracion);

            return new ResultadoSesion
            {
                SesionId = sesion.Id,

                UsuarioId = usuario.Id,

                AccessToken = accessToken.Token,

                RefreshToken = refreshToken,

                FechaExpiracionAccessToken =
                    accessToken.FechaExpiracion,

                FechaExpiracionSesion =
                    sesion.FechaExpiracion,

                Recordarme = sesion.Recordarme,

                SesionAnteriorRevocada =
                    sesionAnteriorRevocada
            };
        }

        private static Task<bool> TieneMarcaMfaAsync(ApplicationDbContext db, Guid usuarioId,
            Guid sesionId, CancellationToken ct)
        {
            var nombre = sesionId.ToString("D");
            return db.Set<IdentityUserToken<Guid>>().AsNoTracking().AnyAsync(t =>
                t.UserId == usuarioId && t.LoginProvider == ProveedorSesionMfa &&
                t.Name == nombre && t.Value == ValorSesionMfa, ct);
        }

        private static void ComprobarVigencia(
            SesionUsuario sesion,
            Usuario usuario,
            DateTime ahora)
        {
            if (sesion.FechaRevocacion.HasValue)
            {
                throw new AuthException(
                    AuthErrorCodes.SesionRevocada,
                    "La sesión ya no está activa.");
            }

            if (sesion.FechaExpiracion <= ahora)
            {
                throw new AuthException(
                    AuthErrorCodes.SesionExpirada,
                    "La sesión ha expirado.");
            }

            if (!usuario.EstadoActivo ||
                !usuario.EmailConfirmed ||
                string.IsNullOrWhiteSpace(usuario.Email) ||
                string.IsNullOrWhiteSpace(usuario.PasswordHash) ||
                string.IsNullOrWhiteSpace(usuario.SecurityStamp) ||
                sesion.SecurityStamp != usuario.SecurityStamp)
            {
                throw new AuthException(
                    AuthErrorCodes.SesionRevocada,
                    "La sesión dejó de estar autorizada.");
            }
        }

        private void Revocar(
            ApplicationDbContext db,
            SesionUsuario sesion,
            string motivo,
            DateTime ahora,
            Guid? actorId)
        {
            if (sesion.FechaRevocacion.HasValue)
                return;

            sesion.Revocar(motivo, ahora);

            var accion =
                motivo == MotivosRevocacionSesion.LimiteSesiones
                    ? AuditActions.SesionRevocadaPorLimite
                    : AuditActions.SesionRevocada;

            RegistrarAuditoria(
                db,
                sesion.UsuarioId,
                accion,
                sesion.Id,
                $"Motivo de revocación: {MotivosRevocacionSesion.ParaAuditoria(motivo)}.",
                ahora, actorId);
        }

        private void RegistrarAuditoria(
            ApplicationDbContext db,
            Guid usuarioId,
            string accion,
            Guid sesionId,
            string detalle,
            DateTime ahora,
            Guid? actorId)
        {
            db.Auditorias.Add(new Auditoria
            {
                UsuarioId = actorId,

                Accion = accion,

                Entidad = "SesionUsuario",

                EntidadId = sesionId.ToString(),

                DatosAdicionales = AuditDetail.Verificado($"Funcionario afectado: {usuarioId:D}. {detalle}"),

                DireccionIp =
                    _currentUserService.IpAddress,

                Navegador =
                    _currentUserService.UserAgent,

                FechaCreacion = ahora
            });
        }

        private static void ValidarFormatoRefreshToken(
            string refreshToken)
        {
            if (string.IsNullOrWhiteSpace(refreshToken) ||
                refreshToken.Length != 43)
            {
                throw SesionInvalida();
            }

            foreach (var caracter in refreshToken)
            {
                var permitido =
                    (caracter >= 'a' && caracter <= 'z') ||
                    (caracter >= 'A' && caracter <= 'Z') ||
                    (caracter >= '0' && caracter <= '9') ||
                    caracter == '-' ||
                    caracter == '_';

                if (!permitido)
                    throw SesionInvalida();
            }
        }

        private static AuthException SesionInvalida()
        {
            return new AuthException(
                AuthErrorCodes.RefreshTokenInvalido,
                "La sesión no es válida. Inicie sesión nuevamente.");
        }

        private static string Limitar(
            string? valor,
            int longitud)
        {
            valor ??= string.Empty;

            return valor.Length <= longitud
                ? valor
                : valor.Substring(0, longitud);
        }
    }
}