using System.Globalization;
using System.Text.Json;

namespace Wasl.Application;

/// <summary>Point de vigilance sur une extraction lisible mais douteuse. Ne provoque pas de relance : la relecture de l'utilisateur tranche.</summary>
public enum ExtractionWarning
{
    NoTotal,
    NoLines,

    /// <summary>Total TTC différent de la somme des lignes à plus de 2 centimes (RG-02), remise globale comprise.</summary>
    LinesDifferFromTotal,

    /// <summary>Total TTC différent de la somme des paiements à plus de 2 centimes.</summary>
    PaymentsDifferFromTotal,

    /// <summary>HT + TVA différent du TTC à plus de 2 centimes.</summary>
    TaxDiffersFromTotal,

    /// <summary>Au moins une ligne n'a pas de nom ou pas de prix.</summary>
    IncompleteLines,
}

/// <summary>Résultat de la lecture de la réponse de l'IA : soit un ticket, soit la liste des problèmes à renvoyer à l'IA.</summary>
public sealed record ExtractionParseResult(
    ExtractedReceipt? Receipt,
    IReadOnlyList<string> Problems,
    IReadOnlyList<ExtractionWarning> Warnings)
{
    public bool IsValid => Receipt is not null;
}

/// <summary>
/// Lecture stricte de la réponse de l'IA : JSON valide, aucun champ inconnu, types respectés, valeurs plausibles.
/// Les problèmes sont écrits pour être renvoyés tels quels à l'IA lors de la relance (donc en français, sans donnée du ticket).
/// </summary>
public static class ExtractionParser
{
    internal const long Tolerance = 2;

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
        AllowTrailingCommas = true,
    };

    public static ExtractionParseResult Parse(string? responseText)
    {
        var json = ExtractJson(responseText);
        if (json is null)
        {
            return Failed("La réponse ne contient pas d'objet JSON.");
        }

        ExtractedReceipt? receipt;
        try
        {
            receipt = JsonSerializer.Deserialize<ExtractedReceipt>(json, Options);
        }
        catch (JsonException exception)
        {
            return Failed("Le JSON est invalide ou ne respecte pas le schéma : " + exception.Message);
        }

        if (receipt is null)
        {
            return Failed("La réponse ne contient pas d'objet JSON.");
        }

        var problems = Validate(receipt);
        return problems.Count > 0
            ? new ExtractionParseResult(null, problems, [])
            : new ExtractionParseResult(receipt, [], Check(receipt));
    }

    /// <summary>Isole l'objet JSON : tolère une balise de code ou une phrase autour, que certains modèles ajoutent malgré la consigne.</summary>
    internal static string? ExtractJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }

    private static ExtractionParseResult Failed(string problem) => new(null, [problem], []);

    private static List<string> Validate(ExtractedReceipt receipt)
    {
        var problems = new List<string>();

        if (receipt.Header is null)
        {
            problems.Add("Le champ \"ticket\" est absent.");
        }

        if (receipt.Items is null)
        {
            problems.Add("Le champ \"lignes\" est absent (mets une liste vide s'il n'y a aucune ligne).");
        }

        if (receipt.Payments is null)
        {
            problems.Add("Le champ \"paiements\" est absent (mets une liste vide s'il n'y en a aucun).");
        }

        if (receipt.Header is { } header)
        {
            if (header.PurchasedAt is { } date && !IsIsoDate(date))
            {
                problems.Add("\"date_achat\" doit être une date ISO 8601, par exemple 2026-12-05T17:42:00+01:00, ou null.");
            }

            CheckAmounts(problems, "ticket", header.TotalCents, header.TotalExcludingTaxCents, header.TaxCents, header.TotalDiscountCents, header.LoyaltyBalanceCents);
        }

        for (var index = 0; index < (receipt.Items?.Count ?? 0); index++)
        {
            var item = receipt.Items![index];
            if (item is null)
            {
                problems.Add($"La ligne {index + 1} est vide.");
                continue;
            }

            CheckAmounts(problems, $"ligne {index + 1}", item.UnitPriceCents, item.DiscountCents, item.LoyaltyGainCents);
            if (item.Quantity is <= 0)
            {
                problems.Add($"ligne {index + 1} : \"quantite\" doit être positive.");
            }

            if (item.Confidence is < 0 or > 1)
            {
                problems.Add($"ligne {index + 1} : \"confiance\" doit être entre 0 et 1.");
            }
        }

        for (var index = 0; index < (receipt.Payments?.Count ?? 0); index++)
        {
            var payment = receipt.Payments![index];
            if (payment is null)
            {
                problems.Add($"Le paiement {index + 1} est vide.");
                continue;
            }

            CheckAmounts(problems, $"paiement {index + 1}", payment.AmountCents);
        }

        return problems;
    }

    private static void CheckAmounts(List<string> problems, string where, params long?[] amounts)
    {
        if (amounts.Any(amount => amount < 0))
        {
            problems.Add($"{where} : les montants (en centimes) ne peuvent pas être négatifs ; une remise s'écrit en positif.");
        }
    }

    private static bool IsIsoDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out _)
        && value.Length >= 10 && value[4] == '-' && value[7] == '-';

    private static List<ExtractionWarning> Check(ExtractedReceipt receipt)
    {
        var warnings = new List<ExtractionWarning>();
        var header = receipt.Header!;
        var items = receipt.Items!.Where(item => item is not null).ToList();
        var payments = receipt.Payments!.Where(payment => payment is not null).ToList();

        if (items.Count == 0)
        {
            warnings.Add(ExtractionWarning.NoLines);
        }

        if (items.Any(item => string.IsNullOrWhiteSpace(item.TechnicalName) || item.LineTotalCents is null))
        {
            warnings.Add(ExtractionWarning.IncompleteLines);
        }

        if (header.TotalCents is not { } total)
        {
            warnings.Add(ExtractionWarning.NoTotal);
            return warnings;
        }

        if (items.Count > 0 && items.All(item => item.LineTotalCents is not null))
        {
            var lines = items.Sum(item => item.LineTotalCents!.Value);
            var discount = header.TotalDiscountCents ?? 0;
            if (Math.Abs(lines - total) > Tolerance && Math.Abs(lines - discount - total) > Tolerance)
            {
                warnings.Add(ExtractionWarning.LinesDifferFromTotal);
            }
        }

        if (payments.Count > 0 && payments.All(payment => payment.AmountCents is not null)
            && Math.Abs(payments.Sum(payment => payment.AmountCents!.Value) - total) > Tolerance)
        {
            warnings.Add(ExtractionWarning.PaymentsDifferFromTotal);
        }

        if (header.TotalExcludingTaxCents is { } excludingTax && header.TaxCents is { } tax
            && Math.Abs(excludingTax + tax - total) > Tolerance)
        {
            warnings.Add(ExtractionWarning.TaxDiffersFromTotal);
        }

        return warnings;
    }
}
