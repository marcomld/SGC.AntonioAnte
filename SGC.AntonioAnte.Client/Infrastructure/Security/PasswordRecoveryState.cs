using System;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class PasswordRecoveryState
    {
        public const int IntervaloReenvioSegundos = 120;

        public string? Email { get; private set; }
        public string? ResetToken { get; private set; }
        public DateTimeOffset? FechaExpiracion { get; private set; }
        public DateTimeOffset? ReenvioDisponibleDesde { get; private set; }

        public bool TieneSolicitud => !string.IsNullOrWhiteSpace(Email);

        public bool TieneAutorizacion => TieneSolicitud &&
            !string.IsNullOrWhiteSpace(ResetToken) &&
            FechaExpiracion.HasValue && FechaExpiracion.Value > DateTimeOffset.UtcNow;

        public int SegundosParaReenvio => ReenvioDisponibleDesde.HasValue
            ? (int)Math.Max(0, Math.Ceiling((ReenvioDisponibleDesde.Value - DateTimeOffset.UtcNow).TotalSeconds))
            : 0;

        public void IniciarSolicitud(string email)
        {
            Limpiar();
            Email = email.Trim();
            ReenvioDisponibleDesde = DateTimeOffset.UtcNow.AddSeconds(IntervaloReenvioSegundos);
        }

        public void Autorizar(string email, string resetToken, int expiraEnSegundos)
        {
            if (!TieneSolicitud || !string.Equals(Email, email, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(resetToken) || expiraEnSegundos <= 0)
                throw new InvalidOperationException("La recuperación no es válida.");

            ResetToken = resetToken;
            FechaExpiracion = DateTimeOffset.UtcNow.AddSeconds(expiraEnSegundos);
        }

        public void LimpiarAutorizacion()
        {
            ResetToken = null;
            FechaExpiracion = null;
        }

        public void Limpiar()
        {
            Email = null;
            LimpiarAutorizacion();
            ReenvioDisponibleDesde = null;
        }
    }
}
