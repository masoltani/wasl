namespace Wasl.Domain;

/// <summary>Conversions entre euros saisis et centimes stockés.</summary>
public static class Money
{
    /// <summary>Plus grand total accepté : 1 000 000,00 €. Au-delà, c'est presque sûrement une faute de frappe.</summary>
    public const long MaxTotalCents = 100_000_000;

    private const decimal Saturation = 1_000_000_000_000m;

    /// <summary>Euros vers centimes, arrondi au centime le plus proche (0,005 devient 0,01). Les valeurs énormes sont plafonnées.</summary>
    public static long ToCents(decimal euros) =>
        (long)Math.Round(Math.Clamp(euros, -Saturation, Saturation) * 100m, MidpointRounding.AwayFromZero);

    /// <summary>Quantité à la française, sans zéros inutiles : « 2 », « 0,734 ».</summary>
    public static string FormatQuantity(decimal quantity) =>
        quantity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Texte à la française, sans dépendre de la culture du navigateur : « 1234,50 € ».</summary>
    public static string Format(long cents)
    {
        var sign = cents < 0 ? "-" : string.Empty;
        var absolute = Math.Abs(cents);
        return $"{sign}{absolute / 100},{absolute % 100:00} €";
    }
}
