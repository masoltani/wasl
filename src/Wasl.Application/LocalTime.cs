using System.Globalization;

namespace Wasl.Application;

/// <summary>Affichage des dates stockées en UTC à l'heure de l'appareil, sans dépendre de la culture du navigateur.</summary>
public static class LocalTime
{
    public static DateTime ToLocal(DateTimeOffset utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(utc, zone).DateTime;

    /// <summary>Heure locale choisie par l'utilisateur vers UTC. Une heure inexistante ou ambiguë (changement d'heure) prend le décalage standard.</summary>
    public static DateTimeOffset ToUtc(DateTime localDateTime, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified)).ToUniversalTime();
    }

    private static readonly string[] MonthNames =
    [
        "janvier", "février", "mars", "avril", "mai", "juin",
        "juillet", "août", "septembre", "octobre", "novembre", "décembre",
    ];

    /// <summary>« décembre 2026 ».</summary>
    public static string FormatMonth(int year, int month) => $"{MonthNames[month - 1]} {year}";

    /// <summary>« 26/12/2026 11:30 ».</summary>
    public static string Format(DateTimeOffset utc, TimeZoneInfo zone) =>
        ToLocal(utc, zone).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
