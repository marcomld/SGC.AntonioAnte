namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public enum EstadoSesionCliente
    {
        NoInicializada = 0,

        Restaurando = 1,

        Autenticada = 2,

        Renovando = 3,

        NoAutenticada = 4,

        ConexionNoDisponible = 5,

        Cerrando = 6,

        RevocacionPendiente = 7
    }
}