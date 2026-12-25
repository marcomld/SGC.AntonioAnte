namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class ResultadoLogout
    {
        public bool CierreLocalCompletado { get; init; }

        public bool RevocacionConfirmada { get; init; }

        public int StatusCode { get; init; }

        public string Codigo { get; init; } = string.Empty;

        public string Mensaje { get; init; } = string.Empty;
    }
}