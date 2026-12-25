using System;

namespace SGC.AntonioAnte.Shared.Constants;

public static class AuditCalendar
{
    // Calendario institucional de Antonio Ante (Ecuador continental).
    public static DateTime InicioUtc(DateTime fecha) =>
        DateTime.SpecifyKind(fecha.Date.AddHours(5), DateTimeKind.Utc);

    public static DateTime HoraMunicipal(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).AddHours(-5);
}
