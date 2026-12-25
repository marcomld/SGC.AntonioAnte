using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Services;

// Usa la tabla de tokens de Identity existente, en un espacio de nombres
// independiente del OTP de recuperación y de la verificación de correo.
public sealed class ActivacionCuentaService
{
    private const string Proveedor = "SGC.Activacion";
    private const string Nombre = "Invitacion.v1";
    public const string MensajeSolicitud = "Si el correo corresponde a una cuenta pendiente de activación, recibirá un enlace.";
    private readonly ISecurityTransactionExecutor _seguridad;
    private readonly IAuthorizationTransactionExecutor _autorizacion;
    private readonly UserManager<Usuario> _usuarios;
    private readonly ICurrentUserService _actual;
    private readonly IEmailService _correo;
    private readonly IInvalidacionRecuperacionService _invalidacion;
    private readonly IRevocacionSesionService _revocacion;
    private readonly ActivacionSettings _settings;
    private readonly IDataProtector _protector;

    private sealed record Invitacion(string Hash, string Correo, string Sello, DateTime EmitidoUtc, DateTime ExpiraUtc)
    {
        public override string ToString() => nameof(Invitacion);
    }
    private sealed record Envio(Guid Id, string Email, string Token)
    {
        public override string ToString() => nameof(Envio);
    }

    public ActivacionCuentaService(ISecurityTransactionExecutor seguridad,
        IAuthorizationTransactionExecutor autorizacion, UserManager<Usuario> usuarios,
        ICurrentUserService actual, IEmailService correo,
        IInvalidacionRecuperacionService invalidacion, IRevocacionSesionService revocacion,
        IOptions<ActivacionSettings> settings, IDataProtectionProvider protector)
    {
        _seguridad = seguridad; _autorizacion = autorizacion; _usuarios = usuarios;
        _actual = actual; _correo = correo; _invalidacion = invalidacion; _revocacion = revocacion;
        _settings = settings.Value;
        if (!_settings.EsValida()) throw new InvalidOperationException("Configuración de activación inválida.");
        _protector = protector.CreateProtector("SGC.Activacion.v1");
    }

    // Público: siempre se devuelve el mismo mensaje. Nunca se cambia el buzón ni el rol.
    // El primer SuperAdmin pendiente también puede solicitar un reenvío a su correo registrado.
    public async Task<bool> SolicitarPublicaAsync(string email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256) return false;
        var candidato = await _usuarios.FindByEmailAsync(email.Trim());
        if (candidato == null) return false;
        var secreto = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var envio = await _seguridad.ExecuteAsync<Envio?>(candidato.Id, async (db, manager, token) =>
        {
            var usuario = await manager.FindByEmailAsync(email.Trim());
            if (usuario == null || usuario.Id != candidato.Id) return null;
            return await PrepararAsync(db, manager, usuario, secreto, null, token);
        }, ct);
        return await EnviarAsync(envio, null, ct);
    }

    // El alta automática y el reenvío se distinguen por el permiso original.
    // El valor altaInicial solo lo establece el handler de creación (no es un campo HTTP).
    public async Task<OperacionResultadoDto> SolicitarAdministrativaAsync(Guid id, bool altaInicial, CancellationToken ct)
    {
        var secreto = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var preparado = await _autorizacion.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(db, manager, _actual, token);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor,
                altaInicial ? Permissions.Usuarios.Creacion : Permissions.Usuarios.ReenviarActivacion);
            var usuario = await manager.FindByIdAsync(id.ToString());
            if (usuario == null || usuario.Id == actor.Id ||
                await manager.IsInRoleAsync(usuario, "SuperAdmin") ||
                await manager.IsInRoleAsync(usuario, "AdminSistemas"))
                throw new AuthException(AuthErrorCodes.AccesoDenegado, "No se puede solicitar la activación de esa cuenta.", 403);

            return (Envio: await PrepararAsync(db, manager, usuario, secreto, actor.Id, token), Actor: actor.Id);
        }, ct);

        if (preparado.Envio == null)
            return OperacionResultadoDto.Fallo("La cuenta no está pendiente de activación o debe esperar antes de reenviar.");

        var enviado = await EnviarAsync(preparado.Envio, preparado.Actor, ct);
        return enviado
            ? OperacionResultadoDto.Exito("Solicitud de activación aceptada por el servicio de correo.", id)
            : OperacionResultadoDto.Fallo("No se pudo confirmar el envío. El funcionario permanece pendiente; podrá reenviar la invitación.");
    }

    private async Task<Envio?> PrepararAsync(IApplicationDbContext db, UserManager<Usuario> manager,
        Usuario u, string secreto, Guid? actorId, CancellationToken ct)
    {
        if (!await PendienteAsync(db, manager, u, ct)) return null;
        var ahora = DateTime.UtcNow;
        var previo = await LeerAsync(manager, u);
        if (previo != null && previo.EmitidoUtc.AddSeconds(_settings.ReenvioSegundos) > ahora)
            return null;

        var invitacion = new Invitacion(Hash(secreto), u.Email!, u.SecurityStamp!, ahora,
            ahora.AddHours(_settings.VigenciaHoras));
        Exigir(await manager.SetAuthenticationTokenAsync(u, Proveedor, Nombre,
            Protector(u.Id).Protect(JsonSerializer.Serialize(invitacion))));
        Auditar(db, actorId, u.Id, AuditActions.SolicitarActivacion,
            "Enlace de activación emitido. No implica envío ni entrega.");
        return new Envio(u.Id, u.Email!, secreto);
    }

    private async Task<bool> EnviarAsync(Envio? envio, Guid? actorId, CancellationToken ct)
    {
        if (envio == null) return false;
        ct.ThrowIfCancellationRequested();
        // Dominio configurado, nunca Host de la petición. Fragmento: el secreto
        // no viaja en el GET al servidor web ni se consume abriendo el enlace.
        var enlace = new Uri(new Uri(_settings.UrlCliente), "activar-cuenta").AbsoluteUri
            + "#u=" + envio.Id.ToString("D") + "&t=" + envio.Token;
        bool aceptado;
        try
        {
            await _correo.EnviarCorreoAsync(envio.Email, "Activación de cuenta — SGC Antonio Ante",
                "<p>Se ha registrado una cuenta a su nombre en el SGC Antonio Ante.</p>" +
                "<p>Complete su registro estableciendo su contraseña mediante el siguiente enlace:</p>" +
                "<p><a href=\"" + WebUtility.HtmlEncode(enlace) + "\">Activar mi cuenta</a></p>" +
                $"<p>El enlace tiene una vigencia de {_settings.VigenciaHoras} horas y un solo uso.</p>" +
                "<p>Si no esperaba este mensaje, comuníquese con la unidad de Sistemas.</p>");
            aceptado = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { aceptado = false; }

        // SMTP es externo a SQL. No se reenvía como parte de un reintento de EF.
        // Si la confirmación SMTP es incierta, la credencial puede seguir vigente:
        // respeta el intervalo de reenvío, sin invalidar una invitación más reciente.
        await _seguridad.ExecuteAsync(envio.Id, async (db, manager, token) =>
        {
            Auditar(db, actorId, envio.Id,
                aceptado ? AuditActions.EnvioActivacionAceptado : AuditActions.EnvioActivacionNoConfirmado,
                aceptado ? "El servicio SMTP aceptó el envío; no acredita entrega al buzón."
                         : "No se pudo confirmar el envío SMTP.");
            await Task.CompletedTask;
            return true;
        }, ct);
        return aceptado;
    }

    public Task<OperacionResultadoDto> CompletarAsync(Guid id, string tokenRecibido, string password, CancellationToken ct)
    {
        if (id == Guid.Empty || tokenRecibido == null || tokenRecibido.Length != 64 ||
            !tokenRecibido.All(Uri.IsHexDigit) || string.IsNullOrEmpty(password) || password.Length is < 8 or > 256)
            throw EnlaceInvalido();

        return _seguridad.ExecuteAsync(id, async (db, manager, token) =>
        {
            var u = await manager.FindByIdAsync(id.ToString());
            if (u == null || !await PendienteAsync(db, manager, u, token)) throw EnlaceInvalido();
            var invitacion = await LeerAsync(manager, u);
            if (invitacion == null || invitacion.ExpiraUtc <= DateTime.UtcNow ||
                !CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(invitacion.Hash), Convert.FromHexString(Hash(tokenRecibido))))
                throw EnlaceInvalido();

            // Ninguna credencial de activación puede cambiar una contraseña existente.
            // El correo solo se confirma si AddPassword y la transacción completa tienen éxito.
            u.EmailConfirmed = true;
            var resultado = await manager.AddPasswordAsync(u, password);
            if (!resultado.Succeeded)
            {
                if (resultado.Errors.Any(e => e.Code == "ConcurrencyFailure"))
                    throw new AuthException(AuthErrorCodes.ConflictoConcurrencia, "La cuenta cambió. Intente nuevamente.", 409);
                if (resultado.Errors.Any() && resultado.Errors.All(e => e.Code.StartsWith("Password", StringComparison.Ordinal)))
                    throw new AuthException("PASSWORD_NO_VALIDA", "La contraseña no cumple la política de seguridad.", 400);
                throw new InvalidOperationException("No se pudo establecer la primera contraseña.");
            }

            Exigir(await manager.RemoveAuthenticationTokenAsync(u, Proveedor, Nombre));
            var ahora = DateTime.UtcNow;
            await _invalidacion.PrepararInvalidacionAsync(db, u.Id, ahora, token);
            await _revocacion.PrepararRevocacionAsync(db, u.Id,
                MotivosRevocacionSesion.RecuperacionPassword, ahora, token);
            Auditar(db, null, u.Id, AuditActions.ActivarCredenciales,
                "Correo confirmado y primera contraseña establecida mediante enlace de un solo uso.");
            return OperacionResultadoDto.Exito("Cuenta activada correctamente. Inicie sesión con su cédula y contraseña.");
        }, ct);
    }

    private IDataProtector Protector(Guid id) => _protector.CreateProtector(id.ToString("D"));

    private async Task<Invitacion?> LeerAsync(UserManager<Usuario> manager, Usuario u)
    {
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, Nombre);
        if (string.IsNullOrEmpty(valor)) return null;
        try
        {
            var invitacion = JsonSerializer.Deserialize<Invitacion>(Protector(u.Id).Unprotect(valor));
            return invitacion != null && invitacion.Hash?.Length == 64 && invitacion.Hash.All(Uri.IsHexDigit) &&
                string.Equals(invitacion.Correo, u.Email, StringComparison.Ordinal) &&
                string.Equals(invitacion.Sello, u.SecurityStamp, StringComparison.Ordinal)
                ? invitacion : null;
        }
        catch (CryptographicException) { return null; }
        catch (JsonException) { return null; }
    }

    private static async Task<bool> PendienteAsync(IApplicationDbContext db, UserManager<Usuario> manager,
        Usuario u, CancellationToken ct) =>
        u.EstadoActivo && !u.EmailConfirmed && !string.IsNullOrWhiteSpace(u.Email) &&
        !string.IsNullOrWhiteSpace(u.SecurityStamp) && !await manager.HasPasswordAsync(u) &&
        !await manager.IsLockedOutAsync(u) && u.DepartamentoId.HasValue &&
        await db.Departamentos.AsNoTracking().AnyAsync(d => d.Id == u.DepartamentoId.Value && d.EstadoActivo, ct);

    private static string Hash(string secreto) =>
        Convert.ToHexString(SHA256.HashData(Convert.FromHexString(secreto)));

    private static AuthException EnlaceInvalido() => new("ACTIVACION_INVALIDA",
        "El enlace no es válido, ha expirado o la cuenta ya fue activada. Solicite otro enlace.", 400);

    private static void Exigir(IdentityResult resultado)
    {
        if (!resultado.Succeeded) throw new InvalidOperationException("No se pudo actualizar la activación.");
    }

    private void Auditar(IApplicationDbContext db, Guid? actor, Guid destino, string accion, string detalle)
        => db.Auditorias.Add(new Auditoria
        {
            UsuarioId = actor, EntidadId = destino.ToString(), Entidad = "Usuario",
            Accion = accion, DatosAdicionales = AuditDetail.Verificado(detalle),
            DireccionIp = _actual.IpAddress, Navegador = _actual.UserAgent, FechaCreacion = DateTime.UtcNow
        });
}
