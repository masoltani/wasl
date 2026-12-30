using System.Globalization;

namespace Wasl.Application;

/// <summary>
/// Texte d'un champ <c>datetime-local</c> du navigateur. Le format est fixé par la norme HTML (« 2026-12-30T14:05 »,
/// avec des secondes ou non selon le navigateur), jamais par la langue de l'appareil : on le lit donc à part, sans culture.
/// </summary>
public static class LocalDateTimeInput
{
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mm",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-dd HH:mm:ss",
    ];

    /// <summary>Valeur à donner au champ, à la minute.</summary>
    public static string Format(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Lit le texte du champ ; les secondes éventuelles sont ignorées (un achat se date à la minute). Faux si le texte est vide ou illisible.</summary>
    public static bool TryParse(string? text, out DateTime value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)
            || !DateTime.TryParseExact(text.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        value = new DateTime(parsed.Year, parsed.Month, parsed.Day, parsed.Hour, parsed.Minute, 0, DateTimeKind.Unspecified);
        return true;
    }
}
