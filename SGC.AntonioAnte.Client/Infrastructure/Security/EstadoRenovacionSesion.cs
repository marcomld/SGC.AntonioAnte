namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public enum EstadoRenovacionSesion
    {
        Exitosa,

        SesionInvalida,

        ConflictoConcurrencia,

        LimiteSolicitudes,

        ErrorTemporal,

        RespuestaInvalida,

        OperacionObsoleta,

        AccesoDenegado
    }
}