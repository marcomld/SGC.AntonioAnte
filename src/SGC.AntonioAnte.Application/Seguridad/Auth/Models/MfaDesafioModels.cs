using System;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models;

// No son contratos HTTP. El enlace de navegador se entrega exclusivamente
// como cookie HttpOnly desde la futura capa API, nunca en el JSON.
internal sealed record MfaDesafioEmitido(string Credencial, string VinculoNavegador,
    DateTimeOffset ExpiraUtc, bool RequiereEnrolamiento)
{
    public override string ToString() => nameof(MfaDesafioEmitido);
}

// Válido únicamente dentro del callback transaccional que consumió el desafío.
// No es una credencial de sesión, no serializar, no aceptar desde el cliente.
internal sealed record MfaDesafioResultado(ResultadoTotp Resultado, string? SelloActual, bool Recordarme, string[]? CodigosRecuperacion = null, bool RecuperacionExcepcional = false)
{
    public override string ToString() => nameof(MfaDesafioResultado);
}

// Resultado interno de finalizacion; solo el endpoint MFA puede exponer el lote.
public sealed record MfaFinalizacionResultado(ResultadoSesion Sesion, string[]? CodigosRecuperacion)
{
    public override string ToString() => nameof(MfaFinalizacionResultado);
}
