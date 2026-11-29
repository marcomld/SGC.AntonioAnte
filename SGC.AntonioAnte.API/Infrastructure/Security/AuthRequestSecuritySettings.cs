namespace SGC.AntonioAnte.API.Infrastructure.Security
{
    public class AuthRequestSecuritySettings
    {
        public const string SectionName =
            "AuthRequestSecurity";

        public string[] AllowedOrigins { get; set; }
            = Array.Empty<string>();
    }
}
