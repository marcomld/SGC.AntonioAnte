using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    public sealed record ConsultarMiCorreoQuery : IRequest<EstadoCorreoDto>;
    // null identifica la acción personal. El controlador nunca acepta un id para confirmar.
    public sealed record SolicitarVerificacionCorreoCommand(Guid? DestinoId) : IRequest<OperacionResultadoDto>;
    public sealed record ConfirmarMiCorreoCommand(string Codigo) : IRequest<OperacionResultadoDto>
    {
        public override string ToString() => nameof(ConfirmarMiCorreoCommand);
    }

    public sealed class VerificacionCorreoHandler :
        IRequestHandler<ConsultarMiCorreoQuery, EstadoCorreoDto>,
        IRequestHandler<SolicitarVerificacionCorreoCommand, OperacionResultadoDto>,
        IRequestHandler<ConfirmarMiCorreoCommand, OperacionResultadoDto>
    {
        private const string Proveedor = "SGC.Correo";
        private const string Nombre = "Verificacion.v1";
        private const int MaxIntentos = 5;
        private readonly ISecurityTransactionExecutor _executor;
        private readonly ICurrentUserService _actual;
        private readonly IEmailService _correo;
        private readonly IDataProtectionProvider _proteccion;
        private readonly PasswordRecoverySettings _opciones;

        public VerificacionCorreoHandler(ISecurityTransactionExecutor executor,
            ICurrentUserService actual, IEmailService correo, IDataProtectionProvider proteccion,
            IOptions<PasswordRecoverySettings> opciones)
        {
            _executor = executor;
            _actual = actual;
            _correo = correo;
            _proteccion = proteccion;
            _opciones = opciones.Value;
        }

        private sealed record Desafio(Guid Id, string Codigo, DateTime EnviadoUtc, int Fallos, Guid UltimoIntento)
        {
            public string? Correo { get; init; }
            public string? Sello { get; init; }
            public override string ToString() => nameof(Desafio);
        }

        private Guid ActorId => _actual.UsuarioIdGuid is Guid id && id != Guid.Empty
            ? id : throw new AuthException("TOKEN_INVALIDO", "Inicie sesión nuevamente.", 401);

        public Task<EstadoCorreoDto> Handle(ConsultarMiCorreoQuery request, CancellationToken ct)
            => _executor.ExecuteAsync(ActorId, async (db, manager, token) =>
            {
                var u = await TitularAsync(db, manager, token);
                return new EstadoCorreoDto { Email = u.Email ?? string.Empty, EmailConfirmed = u.EmailConfirmed };
            }, ct);

        public async Task<OperacionResultadoDto> Handle(SolicitarVerificacionCorreoCommand request, CancellationToken ct)
        {
            var actorId = ActorId;
            var destinoId = request.DestinoId ?? actorId;
            if (destinoId == Guid.Empty)
                return OperacionResultadoDto.Fallo("Seleccione un funcionario.");
            var nuevo = new Desafio(Guid.NewGuid(), RecuperacionPasswordPolicy.GenerarOtp(),
                DateTime.UtcNow, 0, Guid.Empty);

            var destino = await _executor.ExecuteAsync(destinoId, async (db, manager, token) =>
            {
                Usuario u;
                if (request.DestinoId.HasValue)
                {
                    var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(db, manager, _actual, token);
                    await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, Permissions.Usuarios.SolicitarVerificacion);
                    u = await manager.FindByIdAsync(destinoId.ToString())
                        ?? throw new AuthException("USUARIO_NO_DISPONIBLE", "Funcionario no encontrado.", 404);
                    if (actor.Id == u.Id || await manager.IsInRoleAsync(u, "SuperAdmin") ||
                        await manager.IsInRoleAsync(u, "AdminSistemas"))
                        throw new AuthException("ACCESO_DENEGADO",
                            "Las cuentas administrativas deben usar Verificar mi correo desde su propio perfil.", 403);
                }
                else u = await TitularAsync(db, manager, token);

                if (!u.EstadoActivo || string.IsNullOrWhiteSpace(u.Email) || string.IsNullOrWhiteSpace(u.SecurityStamp))
                    throw new AuthException("CUENTA_NO_DISPONIBLE", "Revise el estado y el correo del funcionario.", 400);
                if (!await manager.HasPasswordAsync(u))
                    throw new AuthException("ACTIVACION_PENDIENTE", "Primero complete la activación inicial.", 400);
                if (u.EmailConfirmed)
                    throw new AuthException("CORREO_CONFIRMADO", "El correo ya está verificado. Actualice el listado.", 409);

                var anterior = await LeerAsync(manager, u);
                if (anterior?.Id == nuevo.Id) return u.Email!;
                if (anterior != null && anterior.EnviadoUtc.AddSeconds(_opciones.ResendIntervalSeconds) > DateTime.UtcNow)
                    throw new AuthException("REENVIO_PENDIENTE",
                        "Ya se solicitó un código. Revise el último correo o espere antes de reenviar.", 429);

                await GuardarAsync(manager, u, nuevo);
                Auditar(db, u.Id, AuditActions.SolicitarVerificacionCorreo, request.DestinoId.HasValue
                    ? "Solicitud administrativa de verificación de correo." : "Solicitud personal de verificación de correo.");
                await db.SaveChangesAsync(token);
                return u.Email!;
            }, ct);

            // El envío se hace una sola vez, fuera de la sección reintentable de SQL Server.
            try
            {
                await _correo.EnviarCorreoAsync(destino, "SGC Antonio Ante | Verificación de correo",
                    "<div style='font-family:Arial,sans-serif;color:#172554'>" +
                    "<h2>Verifique su correo institucional</h2>" +
                    "<p>Inicie sesión en el SGC con su contraseña habitual. Abra el menú de su nombre " +
                    "y elija <b>Verificar mi correo</b>. Ingrese este código sin solicitar otro.</p>" +
                    "<p style='font-size:26px;letter-spacing:5px'><b>" + WebUtility.HtmlEncode(nuevo.Codigo) + "</b></p>" +
                    $"<p>Vigencia de {_opciones.OtpExpirationMinutes} minutos. Este código solo verifica su correo.</p>" +
                    "<p>No lo comparta con nadie. Si desconoce la solicitud, contacte a Sistemas.</p></div>");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                await _executor.ExecuteAsync(destinoId, async (db, manager, token) =>
                {
                    var u = await manager.FindByIdAsync(destinoId.ToString());
                    if (u != null && (await LeerAsync(manager, u))?.Id == nuevo.Id)
                        await GuardarAsync(manager, u, nuevo with { Codigo = string.Empty, Fallos = MaxIntentos });
                    Auditar(db, destinoId, AuditActions.ErrorEnvioVerificacion, "El servicio de correo no confirmó el envío.");
                    await db.SaveChangesAsync(token);
                    return true;
                }, ct);
                return OperacionResultadoDto.Fallo("No se pudo enviar el código. Espere el intervalo de reenvío e inténtelo nuevamente.");
            }
            // Registrar aceptación por SMTP, no entrega al buzón ni verificación del titular.
            await _executor.ExecuteAsync(destinoId, (db, manager, token) =>
            {
                Auditar(db, destinoId, AuditActions.EnvioVerificacionAceptado,
                    "El servicio de correo aceptó el envío de verificación.");
                return Task.FromResult(true);
            }, ct);
            return OperacionResultadoDto.Exito("Código enviado. El titular debe ingresarlo en Verificar mi correo.", destinoId);
        }

        public Task<OperacionResultadoDto> Handle(ConfirmarMiCorreoCommand request, CancellationToken ct)
        {
            var intento = Guid.NewGuid();
            return _executor.ExecuteAsync(ActorId, async (db, manager, token) =>
            {
                var u = await TitularAsync(db, manager, token);
                if (u.EmailConfirmed) return OperacionResultadoDto.Fallo("El correo ya está verificado.");
                if (request.Codigo == null || request.Codigo.Length != 6 ||
                    !System.Text.RegularExpressions.Regex.IsMatch(request.Codigo, @"\A[0-9]{6}\z"))
                    return OperacionResultadoDto.Fallo("Ingrese los seis dígitos del código.");

                var d = await LeerAsync(manager, u);
                if (d == null || d.Fallos >= MaxIntentos ||
                    d.EnviadoUtc.AddMinutes(_opciones.OtpExpirationMinutes) <= DateTime.UtcNow)
                    return OperacionResultadoDto.Fallo("No hay un código vigente. Solicite uno nuevo.");

                if (!RecuperacionPasswordPolicy.CompararSeguro(d.Codigo, request.Codigo))
                {
                    if (d.UltimoIntento != intento)
                    {
                        var fallos = d.Fallos + 1;
                        await GuardarAsync(manager, u, d with { Fallos = fallos, UltimoIntento = intento,
                            Codigo = fallos >= MaxIntentos ? string.Empty : d.Codigo });
                        Auditar(db, u.Id, fallos >= MaxIntentos
                            ? AuditActions.VerificacionCorreoIntentosAgotados
                            : AuditActions.VerificacionCorreoFallida,
                            fallos >= MaxIntentos ? "Se agotaron los intentos de verificación." : "Código incorrecto.");
                        await db.SaveChangesAsync(token);
                        d = d with { Fallos = fallos };
                    }
                    return OperacionResultadoDto.Fallo(d.Fallos >= MaxIntentos
                        ? "Se agotaron los intentos. Solicite otro código." : "Código incorrecto. Revise el último correo.");
                }

                // La sesión corresponde al titular y el desafío está vinculado al buzón actual.
                u.EmailConfirmed = true;
                Comprobar(await manager.UpdateAsync(u));
                Comprobar(await manager.RemoveAuthenticationTokenAsync(u, Proveedor, Nombre));
                Auditar(db, u.Id, AuditActions.VerificarCorreo, "El titular verificó su correo institucional.");
                await db.SaveChangesAsync(token);
                return OperacionResultadoDto.Exito("Correo verificado correctamente.", u.Id);
            }, ct);
        }

        private async Task<Usuario> TitularAsync(IApplicationDbContext db, UserManager<Usuario> manager, CancellationToken ct)
        {
            var id = ActorId;
            var sid = _actual.SesionId;
            var u = await manager.FindByIdAsync(id.ToString());
            var ahora = DateTime.UtcNow;
            if (u == null || !sid.HasValue || !u.EstadoActivo || string.IsNullOrWhiteSpace(u.SecurityStamp) ||
                !await manager.HasPasswordAsync(u) || await manager.IsLockedOutAsync(u) ||
                !await db.SesionesUsuario.AsNoTracking().AnyAsync(s => s.Id == sid.Value &&
                    s.UsuarioId == id && s.FechaRevocacion == null && s.FechaExpiracion > ahora &&
                    s.SecurityStamp == u.SecurityStamp, ct))
                throw new AuthException("SESION_REVOCADA", "La sesión no está disponible.", 401);
            return u;
        }

        // Se usa una entrada propia en UsuarioTokens, independiente de recuperación y sesiones.
        private IDataProtector Protector(Usuario u) => _proteccion.CreateProtector(
            "SGC.VerificacionCorreo.v1", u.Id.ToString("N"));

        private async Task<Desafio?> LeerAsync(UserManager<Usuario> manager, Usuario u)
        {
            if (string.IsNullOrWhiteSpace(u.Email) || string.IsNullOrWhiteSpace(u.SecurityStamp)) return null;
            var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, Nombre);
            if (string.IsNullOrEmpty(valor)) return null;
            try
            {
                var d = JsonSerializer.Deserialize<Desafio>(Protector(u).Unprotect(valor));
                return d != null && d.Correo == u.Email && d.Sello == u.SecurityStamp ? d : null;
            }
            catch (CryptographicException) { return null; }
            catch (JsonException) { return null; }
        }

        private async Task GuardarAsync(UserManager<Usuario> manager, Usuario u, Desafio d)
        {
            var valor = Protector(u).Protect(JsonSerializer.Serialize(
                d with { Correo = u.Email, Sello = u.SecurityStamp }));
            Comprobar(await manager.SetAuthenticationTokenAsync(u, Proveedor, Nombre, valor));
        }

        private static void Comprobar(IdentityResult resultado)
        {
            if (!resultado.Succeeded)
                throw new AuthException("CONFLICTO_CONCURRENCIA", "No se pudo guardar el cambio. Actualice e intente nuevamente.", 409);
        }

        private void Auditar(IApplicationDbContext db, Guid id, string accion, string detalle)
            => db.Auditorias.Add(new Auditoria
            {
                UsuarioId = ActorId, Entidad = "Usuario", EntidadId = id.ToString(),
                Accion = accion, DatosAdicionales = AuditDetail.Verificado(detalle), FechaCreacion = DateTime.UtcNow,
                DireccionIp = _actual.IpAddress, Navegador = _actual.UserAgent
            });
    }
}
