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
internal sealed record MfaDesafioResultado(ResultadoTotp Resultado, string? SelloActual, bool Recordarme)
{
    public override string ToString() => nameof(MfaDesafioResultado);
}
