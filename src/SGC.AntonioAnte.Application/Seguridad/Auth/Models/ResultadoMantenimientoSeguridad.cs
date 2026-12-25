namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models
{
    public class ResultadoMantenimientoSeguridad
    {
        public int RefreshTokensEliminados { get; set; }

        public int SesionesEliminadas { get; set; }

        public int OtpInvalidados { get; set; }

        public int ResetTokensInvalidados { get; set; }

        public int RecuperacionesEliminadas { get; set; }

        public bool TieneCambios =>
            RefreshTokensEliminados > 0 ||
            SesionesEliminadas > 0 ||
            OtpInvalidados > 0 ||
            ResetTokensInvalidados > 0 ||
            RecuperacionesEliminadas > 0;
    }
}