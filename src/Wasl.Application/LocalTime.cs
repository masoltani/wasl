using System.Globalization;

namespace Wasl.Application;

/// <summary>Affichage des dates stockées en UTC à l'heure de l'appareil, sans dépendre de la culture du navigateur.</summary>
public static class LocalTime
{
    public static DateTime ToLocal(DateTimeOffset utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(utc, zone).DateTime;

    /// <summary>« 26/12/2026 11:30 ».</summary>
    public static string Format(DateTimeOffset utc, TimeZoneInfo zone) =>
        ToLocal(utc, zone).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
