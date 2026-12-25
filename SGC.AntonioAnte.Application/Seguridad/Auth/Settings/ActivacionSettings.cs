using System;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Settings;

public sealed class ActivacionSettings
{
    public const string SectionName = "ActivacionSettings";
    public string UrlCliente { get; set; } = string.Empty;
    public int VigenciaHoras { get; set; } = 24;
    public int ReenvioSegundos { get; set; } = 120;

    public bool EsValida() =>
        VigenciaHoras is >= 1 and <= 72 && ReenvioSegundos is >= 60 and <= 3600 &&
        Uri.TryCreate(UrlCliente, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath == "/" &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment);
}
