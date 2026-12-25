namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    internal sealed class ErrorAutenticacionHttp
    {
        public int StatusCode { get; init; }

        public string Codigo { get; init; } = string.Empty;

        public string Mensaje { get; init; } = string.Empty;

        public int SegundosRestantes { get; init; }

        public int? ReintentarEnSegundos { get; init; }
    }
}