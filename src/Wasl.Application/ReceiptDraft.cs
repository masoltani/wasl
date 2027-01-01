using System.Globalization;
using Wasl.Domain;

namespace Wasl.Application;

/// <summary>
/// Brouillon d'achat issu de la lecture d'un ticket (US-014). Ce n'est pas encore un achat : rien n'entre dans l'historique
/// tant que l'utilisateur n'a pas relu, corrigé puis enregistré (RG-14). Les valeurs sont celles du formulaire de saisie détaillée.
/// <see cref="ScanId"/> est l'entrée de la file « à extraire » (US-021) dont vient le brouillon : elle est retirée de la file une fois l'achat enregistré.
/// </summary>
public sealed record ReceiptDraft(
    string? StoreName,
    DateTime LocalDateTime,
    decimal? Amount,
    IReadOnlyList<PaymentInput> Payments,
    IReadOnlyList<ItemInput> Items,
    TicketInput Ticket,
    IReadOnlyList<double?>? ItemConfidences = null,
    IReadOnlyList<OriginalFile>? Originals = null,
    bool OriginalsSkipped = false,
    Guid? ScanId = null)
{
    /// <summary>
    /// Prépare le brouillon à partir de ce que l'IA a lu. Un champ illisible reste vide : l'utilisateur le complète.
    /// Exceptions pour que le formulaire soit utilisable : la date vaut « maintenant » si elle est illisible, et une quantité illisible vaut 1.
    /// L'heure est celle imprimée sur le ticket, sans conversion de fuseau.
    /// </summary>
    public static ReceiptDraft From(ExtractedReceipt extracted, string? model, string? promptVersion, TimeProvider clock)
    {
        var header = extracted.Header ?? new ExtractedHeader();

        var payments = (extracted.Payments ?? [])
            .Where(payment => payment is not null)
            .Select(payment => new PaymentInput(PaymentMethods.FromLabel(payment.Method), Euros(payment.AmountCents)))
            .ToList();

        var readItems = (extracted.Items ?? []).Where(item => item is not null).ToList();
        var items = readItems
            .Select(item => new ItemInput(
                string.IsNullOrWhiteSpace(item.TechnicalName) ? null : item.TechnicalName.Trim(),
                item.Quantity ?? 1m,
                Euros(item.UnitPriceCents),
                item.DiscountCents is > 0 ? Euros(item.DiscountCents) : null,
                item.MealVoucherEligible ?? false,
                Euros(item.LoyaltyGainCents),
                item.TwoYearWarranty ?? false))
            .ToList();

        var ticket = new TicketInput(
            header.Address,
            header.City,
            Euros(header.TotalExcludingTaxCents),
            Euros(header.TaxCents),
            Euros(header.TotalDiscountCents),
            Euros(header.LoyaltyBalanceCents),
            model,
            promptVersion);

        return new ReceiptDraft(
            string.IsNullOrWhiteSpace(header.Store) ? null : header.Store.Trim(),
            ReadMinute(header.PurchasedAt) ?? NowToMinute(clock),
            Euros(header.TotalCents),
            payments,
            items,
            ticket,
            readItems.Select(item => item.Confidence).ToList());
    }

    private static decimal? Euros(long? cents) => cents is { } value ? value / 100m : null;

    private static DateTime? ReadMinute(string? text)
    {
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
        {
            return null;
        }

        var clock = parsed.DateTime;
        return new DateTime(clock.Year, clock.Month, clock.Day, clock.Hour, clock.Minute, 0, DateTimeKind.Unspecified);
    }

    private static DateTime NowToMinute(TimeProvider clock)
    {
        var now = clock.GetLocalNow().DateTime;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Unspecified);
    }
}

/// <summary>Brouillon en cours, gardé en mémoire entre l'écran d'extraction et l'écran de relecture. Perdu au rechargement de l'application.</summary>
public sealed class ReceiptDraftStore
{
    public ReceiptDraft? Current { get; private set; }

    public void Set(ReceiptDraft draft) => Current = draft;

    public void Clear() => Current = null;
}

/// <summary>Reconnaissance du moyen de paiement imprimé sur un ticket.</summary>
public static class PaymentMethods
{
    private static readonly string[] MealVoucherWords = ["titre", "titres", "restaurant", "resto", "tr", "swile", "edenred", "conecs"];
    private static readonly string[] CashWords = ["espece", "especes", "cash", "liquide"];
    private static readonly string[] CardWords = ["cb", "carte", "visa", "mastercard", "maestro", "bancaire", "contactless"];

    /// <summary>« Titre-restaurant » donne un titre-restaurant, « Espèces » du liquide, « CB » ou « Carte bancaire » une carte ; le reste est « autre ».</summary>
    public static PaymentMethod FromLabel(string? label)
    {
        var words = TextSearch.Normalize(label)
            .Split(new[] { ' ', '-', '_', '/', '.', ',', '\'', '\u2019' }, StringSplitOptions.RemoveEmptyEntries);

        if (words.Any(word => MealVoucherWords.Contains(word)))
        {
            return PaymentMethod.MealVoucher;
        }

        if (words.Any(word => CashWords.Contains(word)))
        {
            return PaymentMethod.Cash;
        }

        return words.Any(word => CardWords.Contains(word)) ? PaymentMethod.Card : PaymentMethod.Other;
    }
}
