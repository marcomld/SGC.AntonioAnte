using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Services;

// Invocación exclusiva del CLI autorizado; no registrar este servicio como IRequest
// ni incluirlo en un controlador. El titular acredita su contraseña y su buzón
// en el login normal, y confirma un nuevo TOTP antes de obtener una sesión.
public sealed class RecuperacionMfaPrivilegiadaLocal
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly IInvalidacionAutorizacionService _invalidacion;
    private readonly MfaDesafioService _desafios;
    private readonly MfaTotpService _totp;
    private readonly IEmailService _email;

    public RecuperacionMfaPrivilegiadaLocal(IAuthorizationTransactionExecutor executor,
        IInvalidacionAutorizacionService invalidacion, MfaDesafioService desafios,
        MfaTotpService totp, IEmailService email)
    {
        _executor = executor; _invalidacion = invalidacion; _desafios = desafios;
        _totp = totp; _email = email;
    }

    private sealed record Emision(string Email, string Codigo)
    {
        public override string ToString() => nameof(Emision);
    }

    // true significa aceptación SMTP, no entrega verificada. false significa
    // emisión comprometida pero envío no confirmado. Nunca retorna el secreto.
    public async Task<bool> EmitirAsync(Guid id, string correoEsperado, string motivo,
        string expediente, CancellationToken ct)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(correoEsperado) ||
            correoEsperado.Length > 256 ||
            motivo is not ("PERDIDA_DISPOSITIVO" or "ROBO_DISPOSITIVO" or "SIN_ACCESO_AUTENTICADOR") ||
            expediente == null || !Regex.IsMatch(expediente, @"\A[A-Za-z0-9][A-Za-z0-9/_-]{3,39}\z"))
            throw new AuthException(AuthErrorCodes.ValidacionFallida, "Los datos del expediente no son válidos.", 400);

        var emision = await _executor.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var u = await manager.FindByIdAsync(id.ToString("D"));
            if (u == null)
                throw new AuthException(AuthErrorCodes.AccesoDenegado, "La cuenta no está disponible.", 403);
            await _desafios.ExigirDestinoPrivilegiadoLocalAsync(manager, u, token);
            if (!string.Equals(u.Email, correoEsperado, StringComparison.Ordinal))
                throw new AuthException(AuthErrorCodes.ConflictoConcurrencia, "El correo no coincide con el registrado.", 409);

            await _desafios.ExigirReenvioDisponibleAsync(manager, u);
            await _totp.EliminarCambioAsync(manager, u);
            await _invalidacion.PrepararInvalidacionAsync(db, manager, u,
                MotivosRevocacionSesion.MfaRecuperacionExcepcional, token);
            var codigo = await _desafios.EmitirRecuperacionPrivilegiadaLocalAsync(manager, u, token);
            db.Auditorias.Add(new Auditoria
            {
                UsuarioId = null, Entidad = "Usuario", EntidadId = u.Id.ToString("D"),
                Accion = AuditActions.AdministracionPrivilegiadaLocal,
                DatosAdicionales = AuditDetail.Verificado(
                    $"Recuperación excepcional MFA local. Motivo: {motivo}; expediente: {expediente}."),
                DireccionIp = string.Empty, Navegador = string.Empty, FechaCreacion = DateTime.UtcNow
            });
            return new Emision(u.Email!, codigo);
        }, ct);

        try
        {
            await _email.EnviarCorreoAsync(emision.Email, "SGC Antonio Ante - autorización excepcional de autenticador",
                "<p>Se ha autorizado mediante el procedimiento local institucional una sustitución excepcional de tu autenticador.</p>" +
                "<p>Inicia sesión con tu cédula y contraseña en la dirección institucional habitual. En la verificación en dos pasos, elige Recuperación autorizada por Sistemas.</p>" +
                $"<p>Autorización de un solo uso (15 minutos): <strong>{emision.Codigo}</strong></p>" +
                "<p>No compartas esta autorización, tu contraseña ni códigos con nadie. Si no solicitaste el cambio, contacta de inmediato a Sistemas.</p>");
            return true;
        }
        catch (Exception) { return false; }
    }
}
