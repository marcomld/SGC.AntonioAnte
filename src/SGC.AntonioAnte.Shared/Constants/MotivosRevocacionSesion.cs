namespace SGC.AntonioAnte.Shared.Constants;

public static class MotivosRevocacionSesion
{
    public const string Logout = "LOGOUT";
    public const string LimiteSesiones = "LIMITE_SESIONES";
    public const string RecuperacionPassword = "RECUPERACION_PASSWORD";
    public const string CambioPassword = "CAMBIO_PASSWORD";
    public const string RestablecimientoAdministrativo = "RESTABLECIMIENTO_ADMINISTRATIVO";
    public const string UsuarioDesactivado = "USUARIO_DESACTIVADO";
    public const string CambioCorreo = "CAMBIO_CORREO";
    public const string MfaRecuperacionExcepcional = "MFA_RECUPERACION_EXCEPCIONAL";
    public const string MfaCambioAutenticador = "MFA_CAMBIO_AUTENTICADOR";
    public const string MfaRenovacionCodigos = "MFA_RENOVACION_CODIGOS";
    public const string MfaActivado = "MFA_ACTIVADO";
    public const string MfaRequerido = "MFA_REQUERIDO";
    public const string CorreoNoVerificado = "CORREO_NO_VERIFICADO";
    public const string CambioDepartamento = "CAMBIO_DEPARTAMENTO";
    public const string CambioRoles = "CAMBIO_ROLES";
    public const string CambioPermisos = "CAMBIO_PERMISOS";
    public const string ReutilizacionRefreshToken = "REUTILIZACION_REFRESH_TOKEN";
    public const string SecurityStampModificado = "SECURITY_STAMP_MODIFICADO";
    public const string RevocacionAdministrativa = "REVOCACION_ADMINISTRATIVA";
    public const string SesionReemplazada = "SESION_REEMPLAZADA";

    // Solo mensajes conocidos pueden aparecer en un detalle publicado.
    // No altera el motivo persistido ni el comportamiento de la revocación.
    public static string ParaAuditoria(string? motivo) => motivo switch
    {
        Logout or
        LimiteSesiones or
        RecuperacionPassword or
        CambioPassword or
        RestablecimientoAdministrativo or
        UsuarioDesactivado or
        CambioCorreo or
        CorreoNoVerificado or
        MfaRecuperacionExcepcional or
        MfaCambioAutenticador or
        MfaRenovacionCodigos or
        MfaActivado or
        MfaRequerido or
        CambioDepartamento or
        CambioRoles or
        CambioPermisos or
        ReutilizacionRefreshToken or
        SecurityStampModificado or
        RevocacionAdministrativa or
        SesionReemplazada => motivo!,
        _ => "MOTIVO_NO_CATALOGADO"
    };
}
