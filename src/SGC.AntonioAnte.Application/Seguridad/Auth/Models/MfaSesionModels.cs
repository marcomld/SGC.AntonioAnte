using System;
using SGC.AntonioAnte.Application.Common.Interfaces;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models;

public sealed record InicioMfaResultado(string Credencial, string VinculoNavegador,
    DateTimeOffset ExpiraUtc, bool RequiereEnrolamiento)
{
    public override string ToString() => nameof(InicioMfaResultado);
}

public sealed record ConfiguracionMfaResultado(string ClaveManual, string UriOtpauth, DateTimeOffset ExpiraUtc)
{
    public override string ToString() => nameof(ConfiguracionMfaResultado);
}

// Capacidad interna de un solo uso, ligada al DbContext de la transacción.
// No se construye desde DTO ni desde Infrastructure/API.
public sealed class MfaSesionAcreditada
{
    private readonly IApplicationDbContext _context;
    private bool _usada;
    public Guid UsuarioId { get; }
    public string Sello { get; }
    public bool Recordarme { get; }

    internal MfaSesionAcreditada(IApplicationDbContext context, Guid usuarioId, string sello, bool recordarme)
    {
        _context = context; UsuarioId = usuarioId; Sello = sello; Recordarme = recordarme;
    }

    public bool IntentarConsumir(IApplicationDbContext context)
    {
        if (_usada || !ReferenceEquals(_context, context)) return false;
        _usada = true;
        return true;
    }
}
