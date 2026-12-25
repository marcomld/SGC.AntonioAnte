using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record ForgotPasswordCommand(
        string Email
    ) : IRequest<bool>
    {
        // Solo se establecen desde el comando administrativo interno.
        // No forman parte del ForgotPasswordDto de la API pública.
        public Guid? UsuarioEsperadoId { get; init; }

        public string? SecurityStampEsperado { get; init; }

        public bool InvitacionInicial { get; init; }

        public override string ToString() => nameof(ForgotPasswordCommand);
    }

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class ForgotPasswordCommandValidator
        : AbstractValidator<ForgotPasswordCommand>
    {
        public ForgotPasswordCommandValidator()
        {
            RuleFor(v => v.Email)
                .NotEmpty()
                .WithMessage(
                    "El correo electrónico es obligatorio.")
                .EmailAddress()
                .WithMessage(
                    "El formato del correo no es válido.")
                .MaximumLength(256)
                .WithMessage(
                    "El correo electrónico supera la longitud permitida.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class ForgotPasswordCommandHandler
        : IRequestHandler<ForgotPasswordCommand, bool>
    {
        private readonly UserManager<Usuario> _userManager;

        private readonly ISecurityTransactionExecutor
            _executor;

        private readonly ICurrentUserService
            _currentUserService;

        private readonly IEmailService _emailService;

        private readonly IDataProtector _protector;

        private readonly PasswordRecoverySettings _settings;

        public ForgotPasswordCommandHandler(
            UserManager<Usuario> userManager,
            ISecurityTransactionExecutor executor,
            ICurrentUserService currentUserService,
            IEmailService emailService,
            IDataProtectionProvider protectionProvider,
            IOptions<PasswordRecoverySettings> settings)
        {
            _userManager = userManager;
            _executor = executor;
            _currentUserService = currentUserService;
            _emailService = emailService;

            _settings = settings.Value;

            _protector = protectionProvider.CreateProtector(
                RecuperacionPasswordPolicy
                    .PropositoProteccionOtp);
        }

        public async Task<bool> Handle(
            ForgotPasswordCommand request,
            CancellationToken cancellationToken)
        {
            if (request.InvitacionInicial) return true; // La activación tiene su propio enlace.
            var email = request.Email.Trim();

            var esAdministrativa = request.UsuarioEsperadoId.HasValue;
            var actorAdministrativoId = esAdministrativa
                ? _currentUserService.UsuarioIdGuid
                : null;
            var sesionAdministrativaId = esAdministrativa
                ? _currentUserService.SesionId
                : null;

            // No aceptar una solicitud administrativa incompleta.
            if (esAdministrativa &&
                (!actorAdministrativoId.HasValue ||
                 actorAdministrativoId.Value == Guid.Empty ||
                 !sesionAdministrativaId.HasValue ||
                 sesionAdministrativaId.Value == Guid.Empty ||
                 request.UsuarioEsperadoId == Guid.Empty ||
                 request.UsuarioEsperadoId == actorAdministrativoId ||
                 string.IsNullOrWhiteSpace(request.SecurityStampEsperado)))
            {
                return true;
            }

            if (!esAdministrativa && (request.SecurityStampEsperado != null || request.InvitacionInicial))
                return true;

            // =============================================
            // 1. LOCALIZAR FUNCIONARIO
            // =============================================

            var usuarioLocalizado =
                await _userManager.FindByEmailAsync(email);

            if (usuarioLocalizado == null ||
                !usuarioLocalizado.EstadoActivo ||
                !await _userManager.HasPasswordAsync(usuarioLocalizado))
            {
                // Respuesta genérica.
                return true;
            }

            if (esAdministrativa &&
                !await EsDestinoAdministrativoValidoAsync(
                    request, usuarioLocalizado, _userManager))
            {
                return true;
            }

            var usuarioId = usuarioLocalizado.Id;

            // Mantener el actor y el recurso separados en auditoría.
            // La recuperación pública no prueba quién solicitó el código.
            Guid? actorAuditoriaId = actorAdministrativoId;

            // Generar valores estables fuera del bloque
            // transaccional reintentable.

            var codigoOtp =
                RecuperacionPasswordPolicy.GenerarOtp();

            var codigoProtegido = _protector
                .CreateProtector(usuarioId.ToString())
                .Protect(codigoOtp);

            // =============================================
            // 2. CREAR DESAFÍO TRANSACCIONALMENTE
            // =============================================

            var solicitud = await _executor
                .ExecuteAsync<ResultadoSolicitudOtp?>(
                    usuarioId,
                    async (context, userManager, ct) =>
                    {
                        var usuario = await userManager
                            .FindByEmailAsync(email);

                        if (usuario == null ||
                            usuario.Id != usuarioId ||
                            !usuario.EstadoActivo ||
                        !await userManager.HasPasswordAsync(usuario))
                        {
                            return null;
                        }

                        var ahora = DateTime.UtcNow;

                        // Revalidar el destino dentro de su bloqueo de seguridad.
                        // Un cambio de correo, stamp o privilegios no debe
                        // permitir que la solicitud administrativa continúe.
                        if (esAdministrativa)
                        {
                            if (!await EsDestinoAdministrativoValidoAsync(
                                    request, usuario, userManager))
                            {
                                return null;
                            }

                            // Revalidar también la autorización del solicitante.
                            var actor = await userManager.FindByIdAsync(
                                actorAdministrativoId!.Value.ToString());

                            var sesionActor = await context.SesionesUsuario
                                .AsNoTracking()
                                .SingleOrDefaultAsync(
                                    x => x.Id == sesionAdministrativaId!.Value &&
                                         x.UsuarioId == actorAdministrativoId.Value,
                                    ct);

                            if (actor == null || !actor.EstadoActivo || !actor.EmailConfirmed ||
                                string.IsNullOrWhiteSpace(actor.Email) || string.IsNullOrWhiteSpace(actor.SecurityStamp) ||
                                !await userManager.HasPasswordAsync(actor) || sesionActor == null ||
                                sesionActor.FechaRevocacion.HasValue ||
                                sesionActor.FechaExpiracion <= ahora ||
                                !string.Equals(sesionActor.SecurityStamp,
                                    actor.SecurityStamp, StringComparison.Ordinal) ||
                                (!await userManager.IsInRoleAsync(actor, "SuperAdmin") &&
                                 (!request.InvitacionInicial || !await userManager.IsInRoleAsync(actor, "AdminSistemas"))) ||
                                await userManager.IsLockedOutAsync(actor))
                            {
                                return null;
                            }
                            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(userManager, actor,
                                request.InvitacionInicial ? Permissions.Usuarios.ReenviarActivacion : Permissions.Usuarios.RecuperacionAdministrativa);
                        }

                        var securityStamp =
                            await userManager
                                .GetSecurityStampAsync(usuario);

                        var recuperacion = await context
                            .RecuperacionesPassword
                            .SingleOrDefaultAsync(
                                x => x.UsuarioId == usuarioId,
                                ct);

                        // Reconocer una posible confirmación
                        // anterior de esta misma operación.

                        if (recuperacion != null &&
                            recuperacion.CodigoOtpProtegido ==
                                codigoProtegido &&
                            recuperacion.SecurityStamp ==
                                securityStamp &&
                            !recuperacion.FechaUtilizacion.HasValue &&
                            !recuperacion.FechaValidacionOtp.HasValue &&
                            recuperacion.FechaExpiracionOtp > ahora)
                        {
                            return ConstruirResultado(
                                usuario,
                                codigoOtp,
                                codigoProtegido,
                                securityStamp,
                                recuperacion.FechaExpiracionOtp);
                        }

                        // Comprobar intervalo de reenvío.

                        if (recuperacion != null &&
                            recuperacion.FechaUltimoEnvio
                                .AddSeconds(
                                    _settings.ResendIntervalSeconds)
                                > ahora)
                        {
                            return null;
                        }

                        if (recuperacion == null)
                        {
                            recuperacion =
                                new RecuperacionPassword
                                {
                                    UsuarioId = usuarioId
                                };

                            context.RecuperacionesPassword
                                .Add(recuperacion);
                        }

                        // Preparar nuevo desafío.

                        recuperacion.CodigoOtpProtegido =
                            codigoProtegido;

                        recuperacion.FechaExpiracionOtp =
                            ahora.AddMinutes(
                                _settings.OtpExpirationMinutes);

                        recuperacion.FechaUltimoEnvio = ahora;

                        recuperacion.IntentosFallidos = 0;

                        recuperacion.FechaValidacionOtp = null;

                        recuperacion.FechaUtilizacion = null;

                        // Invalidar autorización anterior.

                        recuperacion.ResetTokenHash = null;

                        recuperacion.FechaExpiracionResetToken =
                            null;

                        recuperacion.SecurityStamp =
                            securityStamp;

                        RegistrarAuditoria(
                            context,
                            usuarioId,
                            actorAuditoriaId,
                            request.InvitacionInicial ? AuditActions.SolicitarActivacion :
                                AuditActions.SolicitarRecuperacionPassword,
                            (esAdministrativa
                                ? (request.InvitacionInicial ? "Activación inicial administrativa. " : "Recuperación administrativa. ")
                                : string.Empty) +
                            "Desafío OTP generado y almacenado. " +
                            "Pendiente de envío.");

                        return ConstruirResultado(
                            usuario,
                            codigoOtp,
                            codigoProtegido,
                            securityStamp,
                            recuperacion.FechaExpiracionOtp);
                    },
                    cancellationToken);

            // Usuario no autorizado, cambio de estado
            // o intervalo de reenvío todavía vigente.

            if (solicitud == null)
                return true;

            // =============================================
            // 3. ENVIAR CORREO FUERA DE LA TRANSACCIÓN
            // =============================================

            bool correoEnviado;

            try
            {
                var plantillaHtml =
                    ConstruirPlantillaCorreo(solicitud);

                await _emailService.EnviarCorreoAsync(
                    solicitud.Email,
                    "SGC Catastro - Código de Verificación Seguro",
                    plantillaHtml);

                correoEnviado = true;
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // No exponer excepciones SMTP al cliente.
                // No registrar credenciales ni contenido del correo.

                correoEnviado = false;
            }

            // =============================================
            // 4. REGISTRAR RESULTADO DEL ENVÍO
            // =============================================

            await _executor.ExecuteAsync(
                usuarioId,
                async (context, userManager, ct) =>
                {
                    var recuperacion = await context
                        .RecuperacionesPassword
                        .SingleOrDefaultAsync(
                            x => x.UsuarioId == usuarioId,
                            ct);

                    if (correoEnviado)
                    {
                        RegistrarAuditoria(
                            context,
                            usuarioId,
                            actorAuditoriaId,
                            AuditActions.OtpCorreoEnviado,
                            (request.InvitacionInicial ? "Activación inicial. " : "Recuperación. ") +
                            "Envío de correo OTP aceptado por el servicio de correo.");

                        return true;
                    }

                    // Si el correo falló, invalidar únicamente
                    // el desafío creado por esta solicitud.
                    //
                    // No afectar códigos posteriores ni
                    // autorizaciones OTP ya consumidas.

                    if (recuperacion != null &&
                        recuperacion.CodigoOtpProtegido ==
                            solicitud.CodigoOtpProtegido &&
                        recuperacion.SecurityStamp ==
                            solicitud.SecurityStamp &&
                        !recuperacion.FechaValidacionOtp.HasValue &&
                        !recuperacion.FechaUtilizacion.HasValue)
                    {
                        var ahora = DateTime.UtcNow;

                        recuperacion.CodigoOtpProtegido = null;

                        recuperacion.ResetTokenHash = null;

                        recuperacion.FechaExpiracionOtp = ahora;

                        recuperacion.FechaExpiracionResetToken =
                            null;

                        recuperacion.FechaUtilizacion = ahora;

                        // Conservar FechaUltimoEnvio.
                        // Evita abusos contra el servicio SMTP.
                    }

                    RegistrarAuditoria(
                        context,
                        usuarioId,
                        actorAuditoriaId,
                        AuditActions.OtpEnvioFallido,
                        "El servicio de correo informó " +
                        "un fallo durante el envío del OTP.");

                    return true;
                },
                cancellationToken);

            // Respuesta genérica incluso cuando SMTP falla.
            return true;
        }

        private static async Task<bool> EsDestinoAdministrativoValidoAsync(
            ForgotPasswordCommand request,
            Usuario usuario,
            UserManager<Usuario> userManager)
        {
            if (usuario.Id != request.UsuarioEsperadoId ||
                !usuario.EstadoActivo ||
                (!request.InvitacionInicial && !usuario.EmailConfirmed) ||
                string.IsNullOrWhiteSpace(usuario.Email) ||
                string.IsNullOrWhiteSpace(request.SecurityStampEsperado))
            {
                return false;
            }

            if (request.InvitacionInicial && await userManager.HasPasswordAsync(usuario))
                return false;

            var stamp = await userManager.GetSecurityStampAsync(usuario);

            if (!string.Equals(stamp, request.SecurityStampEsperado,
                    StringComparison.Ordinal))
            {
                return false;
            }

            return !await userManager.IsInRoleAsync(usuario, "SuperAdmin") &&
                   !await userManager.IsInRoleAsync(usuario, "AdminSistemas");
        }

        // =====================================================
        // 4. MODELO INTERNO
        // =====================================================

        private static ResultadoSolicitudOtp ConstruirResultado(
            Usuario usuario,
            string codigoOtp,
            string codigoProtegido,
            string securityStamp,
            DateTime fechaExpiracion)
        {
            return new ResultadoSolicitudOtp
            {
                UsuarioId = usuario.Id,

                Email = usuario.Email!,

                NombreCompleto =
                    $"{usuario.Nombres} {usuario.Apellidos}",

                CodigoOtp = codigoOtp,

                CodigoOtpProtegido = codigoProtegido,

                SecurityStamp = securityStamp,

                FechaExpiracion = fechaExpiracion
            };
        }

        // =====================================================
        // 5. AUDITORÍA
        // =====================================================

        private void RegistrarAuditoria(
            IApplicationDbContext context,
            Guid usuarioId,
            Guid? actorAuditoriaId,
            string accion,
            string detalle)
        {
            context.Auditorias.Add(new Auditoria
            {
                UsuarioId = actorAuditoriaId,

                Accion = accion,

                Entidad = "Usuario",

                EntidadId = usuarioId.ToString(),

                DatosAdicionales = AuditDetail.Verificado(detalle),

                DireccionIp =
                    _currentUserService.IpAddress,

                Navegador =
                    _currentUserService.UserAgent,

                FechaCreacion = DateTime.UtcNow
            });
        }

        // =====================================================
        // 6. PLANTILLA INSTITUCIONAL
        // =====================================================

        private string ConstruirPlantillaCorreo(
            ResultadoSolicitudOtp solicitud)
        {
            var nombre = WebUtility.HtmlEncode(
                solicitud.NombreCompleto);

            var codigo = WebUtility.HtmlEncode(
                solicitud.CodigoOtp);

            return $@"
            <div style='font-family:Arial,sans-serif;
                        max-width:600px;
                        margin:0 auto;
                        padding:20px;
                        border:1px solid #e2e8f0;
                        border-radius:8px;'>

                <div style='background:#0f172a;
                            padding:15px;
                            text-align:center;
                            border-radius:6px 6px 0 0;'>

                    <h2 style='color:#ffffff;
                               margin:0;
                               font-size:20px;'>

                        SGC - GAD Municipal Antonio Ante

                    </h2>
                </div>

                <div style='padding:20px;
                            color:#1e293b;
                            background:#fafafa;'>

                    <p>
                        Estimado/a funcionario/a
                        <strong>{nombre}</strong>,
                    </p>

                    <p>
                        Hemos recibido una solicitud para establecer o
                        restablecer la contraseña de su cuenta institucional.
                        Si es su primer acceso, utilice la opción de activación
                        o recuperación del sistema para validar este código.
                    </p>

                    <div style='text-align:center;
                                margin:30px 0;'>

                        <p>Su código de verificación es:</p>

                        <span style='background:#ffffff;
                                     border:2px dashed #2563eb;
                                     color:#2563eb;
                                     font-size:28px;
                                     font-weight:bold;
                                     padding:12px 35px;
                                     letter-spacing:6px;
                                     border-radius:6px;
                                     display:inline-block;'>

                            {codigo}

                        </span>
                    </div>

                    <p style='font-size:13px;color:#64748b;'>

                        Este código es de un solo uso
                        y tiene una vigencia máxima de

                        <strong>
                            {_settings.OtpExpirationMinutes}
                            minutos desde su generación.
                        </strong>

                    </p>

                    <p style='font-size:13px;color:#dc2626;'>

                        No comparta este código con ninguna
                        persona.

                        Si no solicitó la recuperación,
                        comuníquese con la Jefatura de Sistemas.

                    </p>

                    <hr style='border:0;
                               border-top:1px solid #e2e8f0;' />

                    <p style='font-size:11px;
                              color:#94a3b8;
                              text-align:center;'>

                        © {DateTime.UtcNow.Year}
                        Jefatura de Sistemas -
                        GAD Municipal Antonio Ante

                    </p>

                </div>
            </div>";
        }
    }
}
