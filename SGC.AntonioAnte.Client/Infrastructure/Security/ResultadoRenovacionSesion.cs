namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class ResultadoRenovacionSesion
    {
        public EstadoRenovacionSesion Estado { get; init; }

        public int StatusCode { get; init; }

        public string Codigo { get; init; } = string.Empty;

        public string Mensaje { get; init; } = string.Empty;

        public int? ReintentarEnSegundos { get; init; }

        public bool Exitoso =>
            Estado == EstadoRenovacionSesion.Exitosa;
    }
}