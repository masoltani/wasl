using System.Globalization;

namespace Wasl.Application;

/// <summary>Résultat de la comparaison d'une extraction avec la saisie de référence faite à la main (US-013).</summary>
public sealed record TicketComparison(
    bool StoreExact,
    bool DateExact,
    bool TotalsExact,
    bool PaymentsExact,
    int LinesExpected,
    int LinesReturned,
    int LinesExact,
    IReadOnlyList<string> Differences)
{
    /// <summary>Toutes les lignes attendues sont lues exactement, et aucune n'est en trop.</summary>
    public bool AllLinesExact => LinesExact == LinesExpected && LinesExact == LinesReturned;

    /// <summary>Le ticket n'aurait demandé aucune correction à l'utilisateur.</summary>
    public bool NeedsNoCorrection => StoreExact && DateExact && TotalsExact && PaymentsExact && AllLinesExact;
}

/// <summary>
/// Compare ce que l'IA a lu à la saisie correcte. Une ligne est exacte quand son nom (accents, casse et espaces ignorés),
/// sa quantité, son prix unitaire et sa remise (absente = 0) sont identiques ; l'ordre des lignes ne compte pas.
/// Les totaux sont exacts quand TTC, HT, TVA, remise totale et solde de fidélité sont identiques (absent = absent ;
/// pour la remise totale, absent = 0). Les paiements sont exacts quand les montants sont identiques, sans tenir compte
/// du nom du moyen de paiement (« CB » ou « Carte bancaire »). La date est comparée à la minute, heure imprimée sans décalage.
/// </summary>
public static class ExtractionComparer
{
    public static TicketComparison Compare(ExtractedReceipt expected, ExtractedReceipt actual)
    {
        var differences = new List<string>();
        var expectedHeader = expected.Header ?? new ExtractedHeader();
        var actualHeader = actual.Header ?? new ExtractedHeader();

        var store = TextSearch.Normalize(expectedHeader.Store) == TextSearch.Normalize(actualHeader.Store);
        if (!store)
        {
            differences.Add($"enseigne : attendu « {expectedHeader.Store} », lu « {actualHeader.Store} »");
        }

        var date = SameMinute(expectedHeader.PurchasedAt, actualHeader.PurchasedAt);
        if (!date)
        {
            differences.Add($"date : attendu {expectedHeader.PurchasedAt ?? "(vide)"}, lu {actualHeader.PurchasedAt ?? "(vide)"}");
        }

        var totals = CompareTotals(expectedHeader, actualHeader, differences);
        var payments = ComparePayments(expected.Payments ?? [], actual.Payments ?? [], differences);
        var (expectedCount, returnedCount, exact) = CompareLines(expected.Items ?? [], actual.Items ?? [], differences);

        return new TicketComparison(store, date, totals, payments, expectedCount, returnedCount, exact, differences);
    }

    /// <summary>Comparaison quand l'extraction a échoué : rien n'a été lu, donc rien n'est exact.</summary>
    public static TicketComparison CompareFailed(ExtractedReceipt expected) =>
        Compare(expected, new ExtractedReceipt { Header = new ExtractedHeader(), Items = [], Payments = [] });

    private static bool CompareTotals(ExtractedHeader expected, ExtractedHeader actual, List<string> differences)
    {
        var ok = true;
        ok &= SameAmount("total TTC", expected.TotalCents, actual.TotalCents, differences);
        ok &= SameAmount("total HT", expected.TotalExcludingTaxCents, actual.TotalExcludingTaxCents, differences);
        ok &= SameAmount("TVA", expected.TaxCents, actual.TaxCents, differences);
        ok &= SameAmount("remise totale", expected.TotalDiscountCents ?? 0, actual.TotalDiscountCents ?? 0, differences);
        ok &= SameAmount("solde de fidélité", expected.LoyaltyBalanceCents, actual.LoyaltyBalanceCents, differences);
        return ok;
    }

    private static bool SameAmount(string label, long? expected, long? actual, List<string> differences)
    {
        if (expected == actual)
        {
            return true;
        }

        differences.Add($"{label} : attendu {Show(expected)}, lu {Show(actual)}");
        return false;
    }

    private static string Show(long? cents) => cents?.ToString(CultureInfo.InvariantCulture) ?? "(vide)";

    private static bool ComparePayments(List<ExtractedPayment> expected, List<ExtractedPayment> actual, List<string> differences)
    {
        var wanted = expected.Select(payment => payment.AmountCents).OrderBy(amount => amount).ToList();
        var read = actual.Select(payment => payment.AmountCents).OrderBy(amount => amount).ToList();
        if (wanted.SequenceEqual(read))
        {
            return true;
        }

        differences.Add($"paiements : attendu [{string.Join("; ", wanted.Select(Show))}], lu [{string.Join("; ", read.Select(Show))}]");
        return false;
    }

    private static (int Expected, int Returned, int Exact) CompareLines(List<ExtractedItem> expected, List<ExtractedItem> actual, List<string> differences)
    {
        var unused = actual.ToList();
        var exact = 0;
        foreach (var wanted in expected)
        {
            var match = unused.FirstOrDefault(candidate => SameLine(wanted, candidate));
            if (match is not null)
            {
                unused.Remove(match);
                exact++;
            }
            else
            {
                differences.Add($"ligne attendue sans correspondance exacte : {Describe(wanted)}");
            }
        }

        foreach (var extra in unused)
        {
            differences.Add($"ligne lue en trop ou inexacte : {Describe(extra)}");
        }

        return (expected.Count, actual.Count, exact);
    }

    private static bool SameLine(ExtractedItem expected, ExtractedItem actual) =>
        TextSearch.Normalize(expected.TechnicalName) == TextSearch.Normalize(actual.TechnicalName)
        && expected.Quantity == actual.Quantity
        && expected.UnitPriceCents == actual.UnitPriceCents
        && (expected.DiscountCents ?? 0) == (actual.DiscountCents ?? 0);

    private static string Describe(ExtractedItem item) =>
        $"{item.TechnicalName} × {item.Quantity?.ToString(CultureInfo.InvariantCulture) ?? "?"} à {Show(item.UnitPriceCents)} (remise {Show(item.DiscountCents ?? 0)})";

    private static bool SameMinute(string? expected, string? actual)
    {
        if (expected is null || actual is null)
        {
            return expected is null && actual is null;
        }

        return TryMinute(expected, out var left) && TryMinute(actual, out var right) && left == right;
    }

    private static bool TryMinute(string text, out DateTime minute)
    {
        minute = default;
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
        {
            return false;
        }

        // L'heure imprimée sur le ticket (sans décalage) : on compare l'heure locale lue, pas l'instant UTC.
        var local = parsed.DateTime;
        minute = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified);
        return true;
    }
}
