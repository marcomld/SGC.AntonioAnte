using System;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models;

// Contratos internos del módulo. No son DTO HTTP. El futuro handler MFA
// construirá esta prueba exclusivamente tras validar el desafío de preautenticación
// persistido, en la misma transacción que consume el TOTP.
internal sealed record MfaPruebaPrimaria(Guid UsuarioId, Guid DesafioId,
    string SecurityStamp, DateTimeOffset ExpiraUtc)
{
    public override string ToString() => nameof(MfaPruebaPrimaria);
}

internal enum EstadoTotpCuenta
{
    SinConfigurar,
    Pendiente,
    Activo
}

internal enum ResultadoTotp
{
    Valido,
    Invalido,
    IntentosAgotados,
    Bloqueado
}

// Secreto SOLO para el titular durante el enrolamiento. No registrar, serializar
// en telemetría, devolver desde consultas administrativas o guardar en navegador.
internal sealed record EnrolamientoTotp(string ClaveManual, string UriOtpauth,
    DateTimeOffset ExpiraUtc)
{
    public override string ToString() => nameof(EnrolamientoTotp);
}
