using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands;

public sealed record PrepararMfaCommand(string Credencial, string VinculoNavegador)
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
    public MfaCommandsHandler(ISecurityTransactionExecutor executor, MfaDesafioService desafios,
        ISesionService sesiones)
    {
        _executor = executor; _desafios = desafios; _sesiones = sesiones;
    }

    public Task<ConfiguracionMfaResultado> Handle(PrepararMfaCommand request, CancellationToken ct)
    {
        var id = Identificar(request.Credencial);
        return _executor.ExecuteAsync(id, async (db, manager, token) =>
        {
            var usuario = await manager.FindByIdAsync(id.ToString()) ?? throw Invalido();
            var config = await _desafios.PrepararEnrolamientoAsync(db, manager, usuario,
                request.Credencial, request.VinculoNavegador, token);
            return new ConfiguracionMfaResultado(config.ClaveManual, config.UriOtpauth, config.ExpiraUtc);
        }, ct);
    }

    public async Task<MfaFinalizacionResultado> Handle(CompletarMfaCommand request, CancellationToken ct)
    {
        var id = Identificar(request.Credencial);
        var resultado = await _executor.ExecuteAsync<(ResultadoSesion? Sesion, ResultadoTotp Estado, string[]? Codigos)>(
            id, async (db, manager, token) =>
        {
            var usuario = await manager.FindByIdAsync(id.ToString()) ?? throw Invalido();
            var mfa = await _desafios.CompletarAsync(db, manager, usuario,
                request.Credencial, request.VinculoNavegador, request.Codigo, request.UsarCodigoRecuperacion, token);
            if (mfa.Resultado != ResultadoTotp.Valido)
                return (null, mfa.Resultado, null); // confirmar contador antes de error HTTP

            if (string.IsNullOrWhiteSpace(mfa.SelloActual))
                throw new InvalidOperationException("No se pudo acreditar el sello de seguridad.");
            var prueba = new MfaSesionAcreditada(db, id, mfa.SelloActual, mfa.Recordarme);
            var sesion = await _sesiones.PrepararSesionMfaAsync(db, prueba,
                request.RefreshTokenAnterior, token);
            return (sesion, mfa.Resultado, mfa.CodigosRecuperacion);
        }, ct);
        if (resultado.Sesion != null) return new MfaFinalizacionResultado(resultado.Sesion, resultado.Codigos);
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
