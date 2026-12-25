using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using SGC.AntonioAnte.Application.Common.Interfaces;
using MediatR;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands;

public sealed record PrepararMfaCommand(string Credencial, string VinculoNavegador, string? AutorizacionExcepcional = null)
    : IRequest<ConfiguracionMfaResultado>
{
    public override string ToString() => nameof(PrepararMfaCommand);
}

public sealed record CompletarMfaCommand(string Credencial, string VinculoNavegador,
    string Codigo, string? RefreshTokenAnterior, bool UsarCodigoRecuperacion = false) : IRequest<MfaFinalizacionResultado>
{
    public override string ToString() => nameof(CompletarMfaCommand);
}

public sealed record CancelarMfaCommand(string Credencial, string VinculoNavegador) : IRequest<bool>
{
    public override string ToString() => nameof(CancelarMfaCommand);
}

public sealed class PrepararMfaCommandValidator : AbstractValidator<PrepararMfaCommand>
{
    public PrepararMfaCommandValidator()
    {
        RuleFor(x => x.Credencial).NotEmpty().Length(76);
        RuleFor(x => x.VinculoNavegador).NotEmpty().Length(43);
        RuleFor(x => x.AutorizacionExcepcional).MaximumLength(43);
    }
}
public sealed class CompletarMfaCommandValidator : AbstractValidator<CompletarMfaCommand>
{
    public CompletarMfaCommandValidator()
    {
        RuleFor(x => x.Credencial).NotEmpty().Length(76);
        RuleFor(x => x.VinculoNavegador).NotEmpty().Length(43);
        // Los códigos de formato inválido de tamaño acotado también consumen intento.
        RuleFor(x => x.Codigo).MaximumLength(64);
    }
}

public sealed class MfaCommandsHandler :
    IRequestHandler<PrepararMfaCommand, ConfiguracionMfaResultado>,
    IRequestHandler<CompletarMfaCommand, MfaFinalizacionResultado>, IRequestHandler<CancelarMfaCommand, bool>
{
    private readonly ISecurityTransactionExecutor _executor;
    private readonly MfaDesafioService _desafios;
    private readonly ISesionService _sesiones;
    private readonly IEmailService _email;
    public MfaCommandsHandler(ISecurityTransactionExecutor executor, MfaDesafioService desafios,
        ISesionService sesiones, IEmailService email)
    {
        _executor = executor; _desafios = desafios; _sesiones = sesiones; _email = email;
    }

    public async Task<ConfiguracionMfaResultado> Handle(PrepararMfaCommand request, CancellationToken ct)
    {
        var id = Identificar(request.Credencial);
        var config = await _executor.ExecuteAsync(id, async (db, manager, token) =>
        {
            var usuario = await manager.FindByIdAsync(id.ToString()) ?? throw Invalido();
            return request.AutorizacionExcepcional == null
                ? await _desafios.PrepararEnrolamientoAsync(db, manager, usuario,
                    request.Credencial, request.VinculoNavegador, token)
                : await _desafios.PrepararRecuperacionExcepcionalAsync(db, manager, usuario,
                    request.Credencial, request.VinculoNavegador, request.AutorizacionExcepcional, token);
        }, ct);
        if (config == null) throw new AuthException("MFA_CODIGO_INVALIDO",
            "La autorización de recuperación no es válida, expiró o agotó sus intentos.", 400);
        return new ConfiguracionMfaResultado(config.ClaveManual, config.UriOtpauth, config.ExpiraUtc);
    }

    public async Task<MfaFinalizacionResultado> Handle(CompletarMfaCommand request, CancellationToken ct)
    {
        var id = Identificar(request.Credencial);
        var resultado = await _executor.ExecuteAsync<(ResultadoSesion? Sesion, ResultadoTotp Estado, string[]? Codigos, string? EmailAviso)>(
            id, async (db, manager, token) =>
        {
            var usuario = await manager.FindByIdAsync(id.ToString()) ?? throw Invalido();
            var mfa = await _desafios.CompletarAsync(db, manager, usuario,
                request.Credencial, request.VinculoNavegador, request.Codigo, request.UsarCodigoRecuperacion, token);
            if (mfa.Resultado != ResultadoTotp.Valido)
                return (null, mfa.Resultado, null, null); // confirmar contador antes de error HTTP

            if (string.IsNullOrWhiteSpace(mfa.SelloActual))
                throw new InvalidOperationException("No se pudo acreditar el sello de seguridad.");
            var prueba = new MfaSesionAcreditada(db, id, mfa.SelloActual, mfa.Recordarme);
            var sesion = await _sesiones.PrepararSesionMfaAsync(db, prueba,
                request.RefreshTokenAnterior, token);
            return (sesion, mfa.Resultado, mfa.CodigosRecuperacion, mfa.RecuperacionExcepcional ? usuario.Email : null);
        }, ct);
        if (resultado.Sesion != null)
        {
            if (resultado.EmailAviso != null)
            {
                // Después del commit; si SMTP falla, no se deshace ni se repite la sesión.
                try
                {
                    await _email.EnviarCorreoAsync(resultado.EmailAviso, "Seguridad SGC - autenticador sustituido",
                        "<p>La recuperación excepcional de tu autenticador ha finalizado.</p><p>Si no reconoces esta operación, informa inmediatamente a Sistemas.</p>");
                }
                catch (Exception) { }
            }
            return new MfaFinalizacionResultado(resultado.Sesion, resultado.Codigos);
        }
        if (resultado.Estado is ResultadoTotp.IntentosAgotados or ResultadoTotp.Bloqueado)
            throw new AuthException("MFA_INTENTOS_AGOTADOS",
                "No se puede continuar. Vuelva a iniciar sesión cuando termine el bloqueo del autenticador.", 429);
        throw new AuthException("MFA_CODIGO_INVALIDO", "El código no es válido o ya fue utilizado.", 400);
    }

    public Task<bool> Handle(CancelarMfaCommand request, CancellationToken ct)
    {
        var id = Identificar(request.Credencial);
        return _executor.ExecuteAsync(id, async (db, manager, token) =>
        {
            var usuario = await manager.FindByIdAsync(id.ToString()) ?? throw Invalido();
            await _desafios.CancelarAsync(manager, usuario, request.Credencial, request.VinculoNavegador, token);
            return true;
        }, ct);
    }

    private static Guid Identificar(string credencial) =>
        MfaDesafioService.IntentarIdentificarUsuario(credencial, out var id) ? id : throw Invalido();

    private static AuthException Invalido() => new("MFA_DESAFIO_INVALIDO",
        "El proceso de inicio de sesión no es válido o ha expirado. Inicie nuevamente.", 401);
}
