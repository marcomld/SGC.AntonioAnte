using System;
using SGC.AntonioAnte.Shared.Validaciones.Seguridad;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Services;

// Infraestructura interna de 16.3.4. NO abre una ruta HTTP ni emite sesiones.
// Todas las operaciones deben invocarse desde el callback del ejecutor de seguridad
// por usuario (o autorización exclusiva), con el UserManager y DbContext DEL CALLBACK.
// El desafío de preautenticación se verificará/consumirá en ese mismo callback en 16.3.5.
// No anidar ejecutores ni invocar desde un controlador directamente.
public sealed class MfaTotpService
{
    private const string Proveedor = "SGC.Mfa";
    private const string Nombre = "Totp.v1";
    private const string Emisor = "SGC Antonio Ante";
    private const int MaxIntentos = 5;
    private static readonly TimeSpan VigenciaMaxima = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BloqueoFactor = TimeSpan.FromMinutes(5);

    private readonly IDataProtector _protector;
    private readonly IInvalidacionAutorizacionService _invalidacion;
    private readonly ICurrentUserService _actual;

    // Se guarda cifrado y autenticado en UsuarioTokens. El sello solo pertenece al
    // enrolamiento pendiente: cambiar contraseña/roles NO desactiva un TOTP activo.
    private sealed record EstadoPersistido(int Version, string Clave, bool Activo,
        Guid? Desafio, string? SelloPendiente, DateTimeOffset? CaducaUtc,
        long? UltimoPaso, int Fallos, DateTimeOffset? BloqueadoHastaUtc)
    {
        public override string ToString() => nameof(EstadoPersistido);
    }

    public MfaTotpService(IDataProtectionProvider proteccion,
        IInvalidacionAutorizacionService invalidacion, ICurrentUserService actual)
    {
        _protector = proteccion.CreateProtector("SGC.Mfa.Totp.v1");
        _invalidacion = invalidacion;
        _actual = actual;
    }

    internal async Task<EstadoTotpCuenta> ConsultarEstadoAsync(UserManager<Usuario> manager, Usuario u,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = await LeerAsync(manager, u);
        return estado == null ? EstadoTotpCuenta.SinConfigurar :
            estado.Activo ? EstadoTotpCuenta.Activo : EstadoTotpCuenta.Pendiente;
    }

    internal async Task<EnrolamientoTotp> PrepararEnrolamientoAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, MfaPruebaPrimaria prueba, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ahora = DateTimeOffset.UtcNow;
        await ExigirPruebaAsync(manager, u, prueba, ahora);
        var anterior = await LeerAsync(manager, u);
        if (anterior?.Activo == true)
            throw new AuthException("MFA_YA_ACTIVO", "El autenticador ya está configurado.", 409);
        if (anterior != null && anterior.Desafio == prueba.DesafioId)
        {
            if (!PendienteValido(anterior, prueba, ahora) || anterior.Fallos >= MaxIntentos)
                throw new AuthException("MFA_ENROLAMIENTO_VENCIDO",
                    "Vuelva a iniciar el proceso de autenticación.", 409);
            return ConstruirEnrolamiento(u, anterior);
        }

        // Una nueva prueba primaria válida sustituye SOLO una inscripción pendiente.
        // Nunca se sobrescribe el secreto activo por volver a iniciar sesión.
        var caduca = prueba.ExpiraUtc < ahora.Add(VigenciaMaxima)
            ? prueba.ExpiraUtc : ahora.Add(VigenciaMaxima);
        var clave = RandomNumberGenerator.GetBytes(TotpPolicy.BytesClave);
        try
        {
            var estado = new EstadoPersistido(1, Convert.ToBase64String(clave), false,
                prueba.DesafioId, prueba.SecurityStamp, caduca, null, 0, null);
            await GuardarAsync(manager, u, estado);
            Auditar(db, u.Id, AuditActions.MfaEnrolamientoIniciado, "Enrolamiento TOTP pendiente.");
            return ConstruirEnrolamiento(u, estado);
        }
        finally { CryptographicOperations.ZeroMemory(clave); }
    }

    internal async Task<ResultadoTotp> ConfirmarEnrolamientoAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, MfaPruebaPrimaria prueba, string? codigo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ahora = DateTimeOffset.UtcNow;
        await ExigirPruebaAsync(manager, u, prueba, ahora);
        var estado = await LeerAsync(manager, u);
        if (estado == null || !PendienteValido(estado, prueba, ahora))
            throw new AuthException("MFA_ENROLAMIENTO_VENCIDO", "Vuelva a iniciar el proceso de autenticación.", 409);
        if (estado.Fallos >= MaxIntentos) return ResultadoTotp.IntentosAgotados;

        if (!Validar(estado, codigo, ahora, out var paso))
        {
            var fallos = estado.Fallos + 1;
            await GuardarAsync(manager, u, estado with { Fallos = fallos });
            Auditar(db, u.Id, fallos >= MaxIntentos ? AuditActions.MfaIntentosAgotados : AuditActions.MfaCodigoRechazado,
                "El código de enrolamiento no fue aceptado.");
            // Retornar, no lanzar: se deben confirmar contador y auditoría.
            return fallos >= MaxIntentos ? ResultadoTotp.IntentosAgotados : ResultadoTotp.Invalido;
        }

        var activo = estado with { Activo = true, Desafio = null, SelloPendiente = null,
            CaducaUtc = null, UltimoPaso = paso, Fallos = 0, BloqueadoHastaUtc = null };
        await GuardarAsync(manager, u, activo);
        ExigirIdentity(await manager.SetTwoFactorEnabledAsync(u, true));
        // Las sesiones anteriores no acreditan la nueva configuración del factor.
        // Revoca sesiones, recuperaciones y actualiza sello en la misma transacción.
        await _invalidacion.PrepararInvalidacionAsync(db, manager, u,
            MotivosRevocacionSesion.MfaActivado, ct);
        Auditar(db, u.Id, AuditActions.MfaActivado, "Autenticador TOTP confirmado.");
        // El futuro handler debe emitir la sesión únicamente después del commit y
        // usar el sello actualizado, no el que tenía la prueba anterior.
        return ResultadoTotp.Valido;
    }

    internal async Task<ResultadoTotp> VerificarAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, MfaPruebaPrimaria prueba, string? codigo, CancellationToken ct,
        MfaRecuperacionService? recuperacion = null)
    {
        ct.ThrowIfCancellationRequested();
        var ahora = DateTimeOffset.UtcNow;
        await ExigirPruebaAsync(manager, u, prueba, ahora);
        var estado = await LeerAsync(manager, u);
        if (estado?.Activo != true)
            throw new AuthException("MFA_NO_CONFIGURADO", "El autenticador no está configurado.", 409);

        if (estado.BloqueadoHastaUtc.HasValue && estado.BloqueadoHastaUtc.Value > ahora)
            return ResultadoTotp.Bloqueado;
        var previos = estado.BloqueadoHastaUtc.HasValue ? 0 : estado.Fallos;

        long paso = estado.UltimoPaso!.Value;
        var valido = recuperacion == null
            ? Validar(estado, codigo, ahora, out paso)
            : await recuperacion.ConsumirAsync(db, manager, u, codigo, ct);
        if (!valido)
        {
            var fallos = previos + 1;
            var agotado = fallos >= MaxIntentos;
            await GuardarAsync(manager, u, estado with { Fallos = fallos,
                BloqueadoHastaUtc = agotado ? ahora.Add(BloqueoFactor) : null });
            Auditar(db, u.Id, agotado ? AuditActions.MfaIntentosAgotados : AuditActions.MfaCodigoRechazado,
                "El código de segundo factor no fue aceptado.");
            return agotado ? ResultadoTotp.IntentosAgotados : ResultadoTotp.Invalido;
        }

        // Consumo monotónico persistente. La prueba/challenge también deberá
        // consumirse bajo el mismo bloqueo en 16.3.5. No autenticar aquí.
        await GuardarAsync(manager, u, estado with {
            UltimoPaso = paso, Fallos = 0, BloqueadoHastaUtc = null });
        if (recuperacion == null)
            Auditar(db, u.Id, AuditActions.MfaVerificado, "Factor TOTP acreditado.");
        return ResultadoTotp.Valido;
    }

    // El secreto nuevo se guarda separado del factor activo. Nunca deshabilitar
    // el factor anterior mientras la sustitución está pendiente.
    private const string NombreCambio = "Cambio.v1";
    private sealed record CambioPendiente(Guid SesionId, EstadoPersistido Estado)
    {
        public override string ToString() => nameof(CambioPendiente);
    }

    private IDataProtector ProtectorCambio(Guid id) =>
        _protector.CreateProtector("Cambio.v1").CreateProtector(id.ToString("D"));

    internal async Task<EnrolamientoTotp> PrepararCambioAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, Guid sid, MfaPruebaPrimaria prueba, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ahora = DateTimeOffset.UtcNow;
        await ExigirPruebaAsync(manager, u, prueba, ahora);
        if (sid == Guid.Empty || (await LeerAsync(manager, u))?.Activo != true) throw EstadoInconsistente();
        var clave = RandomNumberGenerator.GetBytes(TotpPolicy.BytesClave);
        try
        {
            var estado = new EstadoPersistido(1, Convert.ToBase64String(clave), false, prueba.DesafioId,
                prueba.SecurityStamp, prueba.ExpiraUtc, null, 0, null);
            await GuardarCambioAsync(manager, u, new CambioPendiente(sid, estado));
            Auditar(db, u.Id, AuditActions.MfaCambioIniciado, "Sustitución del autenticador pendiente.", u.Id);
            return ConstruirEnrolamiento(u, estado);
        }
        finally { CryptographicOperations.ZeroMemory(clave); }
    }

    internal async Task<ResultadoTotp> ConfirmarCambioAsync(IApplicationDbContext db,
        UserManager<Usuario> manager, Usuario u, Guid sid, Guid cambioId, string codigo,
        MfaRecuperacionService recuperacion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ahora = DateTimeOffset.UtcNow;
        var activoAnterior = await LeerAsync(manager, u);
        if (activoAnterior?.Activo != true) throw EstadoInconsistente();
        if (activoAnterior.BloqueadoHastaUtc.HasValue && activoAnterior.BloqueadoHastaUtc > ahora)
            return ResultadoTotp.Bloqueado;
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, NombreCambio);
        CambioPendiente? pendiente;
        try
        {
            pendiente = valor == null ? null :
                JsonSerializer.Deserialize<CambioPendiente>(ProtectorCambio(u.Id).Unprotect(valor));
        }
        catch (CryptographicException) { throw CambioInvalido(); }
        catch (JsonException) { throw CambioInvalido(); }
        var estado = pendiente?.Estado;
        if (pendiente == null || estado == null || pendiente.SesionId != sid || sid == Guid.Empty ||
            cambioId == Guid.Empty || estado.Version != 1 || estado.Activo ||
            estado.Desafio != cambioId || !estado.CaducaUtc.HasValue || estado.CaducaUtc <= ahora ||
            estado.CaducaUtc > ahora.Add(VigenciaMaxima) ||
            !string.Equals(estado.SelloPendiente, u.SecurityStamp, StringComparison.Ordinal) ||
            estado.UltimoPaso != null || estado.BloqueadoHastaUtc != null ||
            estado.Fallos < 0 || estado.Fallos > MaxIntentos ||
            estado.Clave == null || estado.Clave.Length != 28)
            throw CambioInvalido();

        await ExigirPruebaAsync(manager, u, new MfaPruebaPrimaria(u.Id, cambioId,
            estado.SelloPendiente!, estado.CaducaUtc.Value), ahora);
        if (estado.Fallos >= MaxIntentos) return ResultadoTotp.IntentosAgotados;
        if (!Validar(estado, codigo, ahora, out var paso))
        {
            var fallos = estado.Fallos + 1;
            await GuardarCambioAsync(manager, u, pendiente with { Estado = estado with { Fallos = fallos } });
            Auditar(db, u.Id, fallos >= MaxIntentos ? AuditActions.MfaIntentosAgotados : AuditActions.MfaCodigoRechazado,
                "Código del nuevo autenticador no aceptado.");
            return fallos >= MaxIntentos ? ResultadoTotp.IntentosAgotados : ResultadoTotp.Invalido;
        }

        // Intercambio atómico: conservar TwoFactorEnabled=true, invalidar
        // los códigos anteriores, revocar sesiones y cambiar sello.
        await GuardarAsync(manager, u, estado with { Activo = true, Desafio = null, SelloPendiente = null,
            CaducaUtc = null, UltimoPaso = paso, Fallos = 0, BloqueadoHastaUtc = null });
        await EliminarCambioAsync(manager, u);
        await recuperacion.InvalidarLoteAsync(manager, u, ct);
        await _invalidacion.PrepararInvalidacionAsync(db, manager, u, MotivosRevocacionSesion.MfaCambioAutenticador, ct);
        Auditar(db, u.Id, AuditActions.MfaCambioConfirmado, "Autenticador sustituido; lote anterior y sesiones invalidados.", u.Id);
        return ResultadoTotp.Valido;
    }

    internal async Task CancelarCambioAsync(IApplicationDbContext db, UserManager<Usuario> manager,
        Usuario u, Guid sid, Guid cambioId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, NombreCambio);
        if (valor == null) return;
        CambioPendiente? pendiente;
        try { pendiente = JsonSerializer.Deserialize<CambioPendiente>(ProtectorCambio(u.Id).Unprotect(valor)); }
        catch (CryptographicException) { throw CambioInvalido(); }
        catch (JsonException) { throw CambioInvalido(); }
        if (pendiente?.Estado == null || pendiente.SesionId != sid || pendiente.Estado.Desafio != cambioId ||
            !string.Equals(pendiente.Estado.SelloPendiente, u.SecurityStamp, StringComparison.Ordinal))
            throw CambioInvalido();
        await EliminarCambioAsync(manager, u);
        Auditar(db, u.Id, AuditActions.MfaCambioCancelado, "Sustitución del autenticador cancelada.", u.Id);
    }

    internal async Task EliminarCambioAsync(UserManager<Usuario> manager, Usuario u)
    {
        ExigirIdentity(await manager.RemoveAuthenticationTokenAsync(u, Proveedor, NombreCambio));
    }

    private async Task GuardarCambioAsync(UserManager<Usuario> manager, Usuario u, CambioPendiente pendiente) =>
        ExigirIdentity(await manager.SetAuthenticationTokenAsync(u, Proveedor, NombreCambio,
            ProtectorCambio(u.Id).Protect(JsonSerializer.Serialize(pendiente))));

    private static AuthException CambioInvalido() => new("MFA_CAMBIO_INVALIDO",
        "La sustitución ya no está autorizada. Inicie el proceso nuevamente.", 409);

    private static async Task ExigirPruebaAsync(UserManager<Usuario> manager, Usuario u,
        MfaPruebaPrimaria prueba, DateTimeOffset ahora)
    {
        if (u.Id == Guid.Empty || prueba.UsuarioId != u.Id || prueba.DesafioId == Guid.Empty ||
            prueba.ExpiraUtc <= ahora || prueba.ExpiraUtc > ahora.Add(VigenciaMaxima) ||
            !u.EstadoActivo || !u.EmailConfirmed || string.IsNullOrWhiteSpace(u.Email) ||
            string.IsNullOrWhiteSpace(u.SecurityStamp) ||
            !string.Equals(u.SecurityStamp, prueba.SecurityStamp, StringComparison.Ordinal) ||
            !await manager.HasPasswordAsync(u) || await manager.IsLockedOutAsync(u))
            throw new AuthException(AuthErrorCodes.CredencialesInvalidas, "Vuelva a iniciar sesión.", 401);
    }

    private static bool PendienteValido(EstadoPersistido estado, MfaPruebaPrimaria prueba, DateTimeOffset ahora) =>
        !estado.Activo && estado.Desafio == prueba.DesafioId &&
        string.Equals(estado.SelloPendiente, prueba.SecurityStamp, StringComparison.Ordinal) &&
        estado.CaducaUtc.HasValue && estado.CaducaUtc > ahora;

    private static bool Validar(EstadoPersistido estado, string? codigo, DateTimeOffset ahora, out long paso)
    {
        var clave = Convert.FromBase64String(estado.Clave);
        try { return TotpPolicy.IntentarValidar(clave, codigo, ahora, estado.UltimoPaso, out paso); }
        finally { CryptographicOperations.ZeroMemory(clave); }
    }

    private static EnrolamientoTotp ConstruirEnrolamiento(Usuario u, EstadoPersistido estado)
    {
        if (estado.Activo || !estado.CaducaUtc.HasValue) throw EstadoInconsistente();
        var clave = Convert.FromBase64String(estado.Clave);
        try
        {
            var base32 = TotpPolicy.Base32(clave);
            var emisor = Uri.EscapeDataString(Emisor);
            // La etiqueta se muestra únicamente en el autenticador del titular.
            var cuenta = Uri.EscapeDataString(EtiquetaAutenticador(u));
            var uri = $"otpauth://totp/{emisor}:{cuenta}?secret={base32}&issuer={emisor}&algorithm=SHA1&digits=6&period=30";
            return new EnrolamientoTotp(base32, uri, estado.CaducaUtc.Value);
        }
        finally { CryptographicOperations.ZeroMemory(clave); }
    }

    internal static string EtiquetaAutenticador(Usuario u)
    {
        // Las cuentas nuevas tendrán un nombre estable. Mientras tanto,
        // identificar las heredadas sin mostrar correo ni cédula completa.
        if (ReglasNombreUsuario.EsValido(u.UserName)) return u.UserName!;
        var nombre = new string(($"{u.Nombres} {u.Apellidos}").Where(c => !char.IsControl(c) && c != ':').ToArray()).Trim();
        if (nombre.Length > 60) nombre = nombre[..60].TrimEnd();
        if (string.IsNullOrWhiteSpace(nombre)) nombre = "Funcionario";
        var referencia = ReglasNombreUsuario.EsIdentificacion(u.Identificacion)
            ? u.Identificacion[^4..] : u.Id.ToString("N")[^8..];
        return $"{nombre} ({referencia})";
    }

    private IDataProtector Protector(Guid id) => _protector.CreateProtector(id.ToString("D"));

    private async Task<EstadoPersistido?> LeerAsync(UserManager<Usuario> manager, Usuario u)
    {
        var valor = await manager.GetAuthenticationTokenAsync(u, Proveedor, Nombre);
        var habilitado = await manager.GetTwoFactorEnabledAsync(u);
        if (valor == null)
        {
            if (habilitado) throw EstadoInconsistente();
            return null;
        }

        EstadoPersistido? estado;
        try
        {
            estado = JsonSerializer.Deserialize<EstadoPersistido>(Protector(u.Id).Unprotect(valor));
            if (estado == null || estado.Version != 1 || estado.Activo != habilitado ||
                estado.Clave == null || estado.Clave.Length != 28 ||
                estado.Fallos < 0 || estado.Fallos > MaxIntentos)
                throw EstadoInconsistente();

            var clave = Convert.FromBase64String(estado.Clave);
            try
            {
                if (clave.Length != TotpPolicy.BytesClave) throw EstadoInconsistente();
            }
            finally { CryptographicOperations.ZeroMemory(clave); }

            var coherente = estado.Activo
                ? estado.Desafio == null && estado.SelloPendiente == null && estado.CaducaUtc == null &&
                  estado.UltimoPaso.HasValue && estado.UltimoPaso.Value >= 0 &&
                  ((estado.Fallos == MaxIntentos) == estado.BloqueadoHastaUtc.HasValue)
                : estado.Desafio.HasValue && estado.Desafio != Guid.Empty &&
                  !string.IsNullOrWhiteSpace(estado.SelloPendiente) && estado.CaducaUtc.HasValue &&
                  estado.UltimoPaso == null && estado.BloqueadoHastaUtc == null;
            if (!coherente) throw EstadoInconsistente();
        }
        catch (CryptographicException) { throw EstadoInconsistente(); }
        catch (JsonException) { throw EstadoInconsistente(); }
        catch (FormatException) { throw EstadoInconsistente(); }

        return estado;
    }

    private async Task GuardarAsync(UserManager<Usuario> manager, Usuario u, EstadoPersistido estado)
    {
        var valor = Protector(u.Id).Protect(JsonSerializer.Serialize(estado));
        ExigirIdentity(await manager.SetAuthenticationTokenAsync(u, Proveedor, Nombre, valor));
    }

    private static void ExigirIdentity(IdentityResult resultado)
    {
        if (resultado.Succeeded) return;
        if (resultado.Errors.Any(e => e.Code == "ConcurrencyFailure"))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                "La configuración de seguridad cambió. Intente nuevamente.", 409);
        throw new InvalidOperationException("No se pudo actualizar la configuración del autenticador.");
    }

    private static AuthException EstadoInconsistente() => new("MFA_ESTADO_NO_DISPONIBLE",
        "No se pudo validar la configuración del autenticador. Contacte a Sistemas.", 409);

    private void Auditar(IApplicationDbContext db, Guid usuarioId, string accion, string descripcion, Guid? actor = null)
        => db.Auditorias.Add(new Auditoria
        {
            UsuarioId = actor, // null en preautenticación; actor en gestión personal.
            Entidad = "Usuario", EntidadId = usuarioId.ToString("D"), Accion = accion,
            DatosAdicionales = AuditDetail.Verificado(descripcion),
            DireccionIp = _actual.IpAddress, Navegador = _actual.UserAgent, FechaCreacion = DateTime.UtcNow
        });
}
