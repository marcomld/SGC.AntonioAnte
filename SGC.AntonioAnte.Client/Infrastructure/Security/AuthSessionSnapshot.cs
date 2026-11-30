using System;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class AuthSessionSnapshot
    {
        public string AccessToken { get; }

        public Guid SesionId { get; }

        public Guid UsuarioId { get; }

        public DateTimeOffset FechaExpiracionAccessToken { get; }

        public DateTimeOffset FechaExpiracionSesion { get; }

        public bool Recordarme { get; }

        internal AuthSessionSnapshot(
            string accessToken,
            Guid sesionId,
            Guid usuarioId,
            DateTimeOffset fechaExpiracionAccessToken,
            DateTimeOffset fechaExpiracionSesion,
            bool recordarme)
        {
            AccessToken = accessToken;

            SesionId = sesionId;

            UsuarioId = usuarioId;

            FechaExpiracionAccessToken =
                fechaExpiracionAccessToken;

            FechaExpiracionSesion =
                fechaExpiracionSesion;

            Recordarme = recordarme;
        }

        public bool EsSesionVigente(
            DateTimeOffset ahoraUtc)
        {
            return FechaExpiracionSesion > ahoraUtc;
        }

        public bool EsAccessTokenVigente(
            DateTimeOffset ahoraUtc)
        {
            return EsSesionVigente(ahoraUtc) &&
                   FechaExpiracionAccessToken > ahoraUtc;
        }

        public bool RequiereRenovacion(
            DateTimeOffset ahoraUtc,
            TimeSpan margen)
        {
            return EsSesionVigente(ahoraUtc) &&
                   FechaExpiracionAccessToken
                       <= ahoraUtc.Add(margen);
        }
    }
}