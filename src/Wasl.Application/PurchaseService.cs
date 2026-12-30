using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Part du paiement saisie dans le formulaire. Un montant vide est complété ou ignoré (voir <see cref="PurchaseService"/>).</summary>
public sealed record PaymentInput(PaymentMethod Method, decimal? Amount);

/// <summary>Ligne d'achat saisie dans le formulaire. Les montants sont en euros ; un champ vide vaut null.</summary>
public sealed record ItemInput(
    string? Name,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? Discount = null,
    bool MealVoucherEligible = false,
    decimal? LoyaltyGain = null,
    bool TwoYearWarranty = false)
{
    /// <summary>Ligne laissée vide : ni nom, ni prix, ni remise, ni gain, ni case cochée. Elle est ignorée à l'enregistrement.</summary>
    public bool IsBlank =>
        string.IsNullOrWhiteSpace(Name) && UnitPrice is null && Discount is null && LoyaltyGain is null
        && !MealVoucherEligible && !TwoYearWarranty;

    /// <summary>
    /// Montant de la ligne en centimes pour l'affichage en direct ; null tant que la quantité ou le prix manque,
    /// ou si une valeur est démesurée (le formulaire la refusera à l'enregistrement).
    /// </summary>
    public long? LineTotalCents
    {
        get
        {
            if (Quantity is not { } quantity || UnitPrice is not { } price)
            {
                return null;
            }

            if (Math.Abs(quantity) > ReceiptRules.MaxQuantity || Math.Abs(price) > Money.MaxTotalCents / 100m)
            {
                return null;
            }

            return new ReceiptItem(string.Empty, quantity, Money.ToCents(price), Money.ToCents(Discount ?? 0)).LineTotalCents;
        }
    }
}

/// <summary>Informations lues sur un ticket (US-014). Montants en euros ; un champ vide vaut null.</summary>
public sealed record TicketInput(
    string? Address,
    string? City,
    decimal? TotalExcludingTax,
    decimal? Tax,
    decimal? TotalDiscount,
    decimal? LoyaltyBalance,
    string? Model,
    string? PromptVersion);

/// <summary>Saisie d'un achat, telle que le formulaire la fournit.</summary>
/// <param name="StoreName">Enseigne, texte libre.</param>
/// <param name="LocalDateTime">Date et heure choisies, à l'heure locale de l'appareil.</param>
/// <param name="Amount">Total TTC en euros ; null si le champ est vide.</param>
/// <param name="Payments">Moyens de paiement, éventuellement aucun.</param>
/// <param name="Items">Lignes de l'achat, éventuellement aucune (null vaut aucune).</param>
/// <param name="Ticket">Informations lues sur un ticket. Renseignées : l'achat est « avec ticket » ; null : saisi sans ticket (ou, à la modification, informations du ticket inchangées).</param>
/// <param name="CheckDuplicate">Refuse l'enregistrement d'un achat identique à un achat existant (RG-01) en renvoyant <see cref="ReceiptError.PossibleDuplicate"/>.</param>
public sealed record RecordPurchaseCommand(
    string? StoreName,
    DateTime LocalDateTime,
    decimal? Amount,
    IReadOnlyList<PaymentInput> Payments,
    IReadOnlyList<ItemInput>? Items = null,
    TicketInput? Ticket = null,
    bool CheckDuplicate = false);

/// <summary>Résultat de l'enregistrement : l'achat créé, ou les raisons du refus. Rien n'est écrit en cas de refus.</summary>
/// <param name="Duplicate">Avec <see cref="ReceiptError.PossibleDuplicate"/> : l'achat déjà enregistré qui ressemble à celui-ci (US-020).</param>
public sealed record RecordPurchaseResult(Receipt? Receipt, IReadOnlyList<ReceiptError> Errors, Receipt? Duplicate = null)
{
    public bool Succeeded => Receipt is not null;
}

/// <summary>Article déjà acheté, proposé pendant la saisie d'une ligne (US-062).</summary>
/// <param name="Name">Nom tel qu'il a été écrit la dernière fois.</param>
/// <param name="LastUnitPriceCents">Prix unitaire du dernier achat (ici si déjà acheté dans cette enseigne, sinon ailleurs).</param>
/// <param name="LastStore">Enseigne de ce dernier achat.</param>
/// <param name="SameStore">Le prix vient de l'enseigne en cours de saisie.</param>
/// <param name="TimesBought">Nombre de lignes portant ce nom dans l'historique.</param>
public sealed record ItemSuggestion(
    string Name,
    long LastUnitPriceCents,
    string LastStore,
    bool SameStore,
    int TimesBought,
    bool MealVoucherEligible,
    bool TwoYearWarranty);

/// <summary>Saisie, consultation, modification et suppression des achats (US-005, US-006 et US-062).</summary>
public sealed class PurchaseService(IRepository<Receipt> receipts, TimeProvider timeProvider, IReceiptOriginals? originals = null)
{
    /// <summary>
    /// Valide puis enregistre un achat saisi à la main (donc sans ticket).
    /// Si une seule ligne de paiement est donnée sans montant, elle reçoit le total ; avec plusieurs lignes, celles sans montant sont ignorées.
    /// </summary>
    public async Task<RecordPurchaseResult> RecordAsync(RecordPurchaseCommand command, CancellationToken cancellationToken = default)
    {
        var (candidate, errors) = BuildAndValidate(command);
        if (errors.Count > 0)
        {
            return new RecordPurchaseResult(null, errors);
        }

        if (command.CheckDuplicate && await FindDuplicateAsync(candidate, cancellationToken) is { } duplicate)
        {
            return new RecordPurchaseResult(null, [ReceiptError.PossibleDuplicate], duplicate);
        }

        await receipts.AddAsync(candidate, cancellationToken);
        return new RecordPurchaseResult(candidate, errors);
    }

    /// <summary>
    /// Modifie un achat avec les mêmes règles que la saisie. Les champs que le formulaire ne propose pas (origine, futures données du ticket)
    /// ne changent pas. Rien n'est écrit si la saisie est refusée.
    /// </summary>
    /// <exception cref="KeyNotFoundException">Aucun achat actif ne porte cet identifiant.</exception>
    public async Task<RecordPurchaseResult> UpdateAsync(Guid id, RecordPurchaseCommand command, CancellationToken cancellationToken = default)
    {
        var existing = await receipts.GetAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException($"Aucun achat actif ne porte l'identifiant {id}.");

        var (candidate, errors) = BuildAndValidate(command);
        if (errors.Count > 0)
        {
            return new RecordPurchaseResult(null, errors);
        }

        existing.StoreName = candidate.StoreName;
        existing.PurchasedAt = candidate.PurchasedAt;
        existing.TotalCents = candidate.TotalCents;
        existing.Payments = candidate.Payments;
        existing.Items = candidate.Items;
        existing.Ticket = candidate.Ticket ?? existing.Ticket;
        await receipts.UpdateAsync(existing, cancellationToken);
        return new RecordPurchaseResult(existing, errors);
    }

    /// <summary>Achat actif portant cet identifiant, ou null.</summary>
    public Task<Receipt?> GetAsync(Guid id, CancellationToken cancellationToken = default) => receipts.GetAsync(id, cancellationToken);

    /// <summary>Supprime l'achat et ses originaux (suppression logique, annulable avec <see cref="RestoreAsync"/> pendant un jour pour les originaux).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var receipt = originals is null ? null : await receipts.GetAsync(id, cancellationToken);
        await receipts.DeleteAsync(id, cancellationToken);
        if (receipt is not null && receipt.Originals.Count > 0)
        {
            await originals!.MarkDeletedAsync(receipt, cancellationToken);
        }
    }

    /// <summary>Annule la suppression d'un achat, et de ses originaux s'ils n'ont pas encore été effacés.</summary>
    public async Task RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await receipts.RestoreAsync(id, cancellationToken);
        if (originals is not null && await receipts.GetAsync(id, cancellationToken) is { Originals.Count: > 0 } receipt)
        {
            await originals.RestoreAsync(receipt, cancellationToken);
        }
    }

    /// <summary>Achats actifs qui répondent au filtre, du plus récent au plus ancien.</summary>
    public async Task<IReadOnlyList<Receipt>> ListAsync(PurchaseFilter? filter = null, CancellationToken cancellationToken = default)
    {
        filter ??= PurchaseFilter.None;
        var all = await receipts.ListAsync(cancellationToken);

        var store = filter.Store?.Trim();
        var start = filter.From is { } fromDay ? ToUtc(fromDay.ToDateTime(TimeOnly.MinValue)) : (DateTimeOffset?)null;
        var end = filter.To is { } toDay ? ToUtc(toDay.AddDays(1).ToDateTime(TimeOnly.MinValue)) : (DateTimeOffset?)null;
        var min = filter.MinAmount is { } minAmount ? Money.ToCents(minAmount) : (long?)null;
        var max = filter.MaxAmount is { } maxAmount ? Money.ToCents(maxAmount) : (long?)null;

        return all
            .Where(receipt => string.IsNullOrEmpty(store) || receipt.StoreName.Contains(store, StringComparison.OrdinalIgnoreCase))
            .Where(receipt => start is null || receipt.PurchasedAt >= start)
            .Where(receipt => end is null || receipt.PurchasedAt < end)
            .Where(receipt => min is null || receipt.TotalCents >= min)
            .Where(receipt => max is null || receipt.TotalCents <= max)
            .OrderByDescending(receipt => receipt.PurchasedAt)
            .ThenByDescending(receipt => receipt.CreatedAt)
            .ToList();
    }

    private (Receipt Receipt, IReadOnlyList<ReceiptError> Errors) BuildAndValidate(RecordPurchaseCommand command)
    {
        var candidate = Build(command);
        var errors = ReceiptRules.Validate(candidate, timeProvider.GetUtcNow()).ToList();

        // Un prix laissé vide sur une ligne non vide : le domaine ne peut pas le voir (il vaut 0 dans la ligne).
        if (command.Items is { } inputs && inputs.Any(input => !input.IsBlank && input.UnitPrice is null)
            && !errors.Contains(ReceiptError.ItemPriceMissing))
        {
            errors.Add(ReceiptError.ItemPriceMissing);
        }

        return (candidate, errors);
    }

    private Receipt Build(RecordPurchaseCommand command)
    {
        var totalCents = command.Amount is { } amount ? Money.ToCents(amount) : 0;

        return new Receipt
        {
            StoreName = NormalizeName(command.StoreName),
            PurchasedAt = ToUtc(command.LocalDateTime),
            TotalCents = totalCents,
            Source = command.Ticket is null ? ReceiptSource.Manual : ReceiptSource.Scanned,
            Payments = BuildPayments(command.Payments, totalCents),
            Items = BuildItems(command.Items),
            Ticket = command.Ticket is { } ticket ? BuildTicket(ticket) : null,
        };
    }

    private static TicketDetails BuildTicket(TicketInput ticket) => new()
    {
        Address = NormalizeOptional(ticket.Address),
        City = NormalizeOptional(ticket.City),
        TotalExcludingTaxCents = ToCents(ticket.TotalExcludingTax),
        TaxCents = ToCents(ticket.Tax),
        TotalDiscountCents = ToCents(ticket.TotalDiscount),
        LoyaltyBalanceCents = ToCents(ticket.LoyaltyBalance),
        Model = NormalizeOptional(ticket.Model),
        PromptVersion = NormalizeOptional(ticket.PromptVersion),
    };

    private static long? ToCents(decimal? euros) => euros is { } value ? Money.ToCents(value) : null;

    private static string? NormalizeOptional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Écart d'heure toléré entre deux tickets pour les juger identiques : l'heure imprimée peut être mal lue d'une minute (US-020).</summary>
    public static readonly TimeSpan DuplicateTimeTolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Achat actif de même enseigne (accents et casse ignorés), pour le même total, à une minute près au plus (RG-01), ou null.
    /// S'il y en a plusieurs, le plus proche dans le temps.
    /// </summary>
    public async Task<Receipt?> FindDuplicateAsync(Receipt candidate, CancellationToken cancellationToken = default)
    {
        var store = TextSearch.Normalize(candidate.StoreName);
        var all = await receipts.ListAsync(cancellationToken);
        return all
            .Where(receipt => receipt.Id != candidate.Id
                && receipt.TotalCents == candidate.TotalCents
                && (receipt.PurchasedAt - candidate.PurchasedAt).Duration() <= DuplicateTimeTolerance
                && TextSearch.Normalize(receipt.StoreName) == store)
            .OrderBy(receipt => (receipt.PurchasedAt - candidate.PurchasedAt).Duration())
            .FirstOrDefault();
    }

    /// <summary>
    /// Articles déjà saisis dont le nom contient tous les mots tapés (sans tenir compte des accents ni de la casse).
    /// Ordre : nom qui commence par la recherche, puis article déjà acheté dans cette enseigne, puis le plus fréquent, puis le plus récent.
    /// Une recherche vide ne propose rien. Les articles ne sont pas encore reliés à un catalogue (US-022) : deux écritures du même nom
    /// à l'accent ou à la casse près sont un seul article.
    /// </summary>
    public async Task<IReadOnlyList<ItemSuggestion>> SuggestItemsAsync(
        string? query, string? store = null, int maxResults = 5, CancellationToken cancellationToken = default)
    {
        var normalizedQuery = TextSearch.Normalize(query);
        if (normalizedQuery.Length == 0 || maxResults <= 0)
        {
            return [];
        }

        var normalizedStore = TextSearch.Normalize(store);
        var all = await receipts.ListAsync(cancellationToken);

        return all
            .SelectMany(receipt => receipt.Items.Select(item => new Line(receipt, item)))
            .Where(line => !string.IsNullOrWhiteSpace(line.Item.Name) && TextSearch.ContainsAllWords(line.Item.Name, query))
            .GroupBy(line => TextSearch.Normalize(line.Item.Name))
            .Select(group =>
            {
                var recent = group.OrderByDescending(line => line.Receipt.PurchasedAt).ToList();
                var here = normalizedStore.Length == 0
                    ? null
                    : recent.FirstOrDefault(line => TextSearch.Normalize(line.Receipt.StoreName) == normalizedStore);
                var reference = here ?? recent[0];
                return new
                {
                    Starts = group.Key.StartsWith(normalizedQuery, StringComparison.Ordinal),
                    Last = recent[0].Receipt.PurchasedAt,
                    Suggestion = new ItemSuggestion(
                        reference.Item.Name,
                        reference.Item.UnitPriceCents,
                        reference.Receipt.StoreName,
                        here is not null,
                        group.Count(),
                        recent[0].Item.MealVoucherEligible,
                        recent[0].Item.TwoYearWarranty),
                };
            })
            .OrderByDescending(entry => entry.Starts)
            .ThenByDescending(entry => entry.Suggestion.SameStore)
            .ThenByDescending(entry => entry.Suggestion.TimesBought)
            .ThenByDescending(entry => entry.Last)
            .ThenBy(entry => entry.Suggestion.Name, StringComparer.Ordinal)
            .Take(maxResults)
            .Select(entry => entry.Suggestion)
            .ToList();
    }

    private sealed record Line(Receipt Receipt, ReceiptItem Item);

    /// <summary>Enseignes déjà utilisées, les plus fréquentes d'abord, pour les suggestions du formulaire.</summary>
    public async Task<IReadOnlyList<string>> KnownStoresAsync(CancellationToken cancellationToken = default)
    {
        var all = await receipts.ListAsync(cancellationToken);
        return all
            .GroupBy(receipt => receipt.StoreName, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Name = group.OrderByDescending(receipt => receipt.PurchasedAt).First().StoreName,
                Count = group.Count(),
                Last = group.Max(receipt => receipt.PurchasedAt),
            })
            .OrderByDescending(store => store.Count)
            .ThenByDescending(store => store.Last)
            .ThenBy(store => store.Name, StringComparer.Ordinal)
            .Select(store => store.Name)
            .ToList();
    }

    private static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private DateTimeOffset ToUtc(DateTime localDateTime) => LocalTime.ToUtc(localDateTime, timeProvider.LocalTimeZone);

    private static List<ReceiptItem> BuildItems(IReadOnlyList<ItemInput>? inputs) =>
        (inputs ?? [])
            .Where(input => !input.IsBlank)
            .Select(input => new ReceiptItem(
                NormalizeName(input.Name),
                input.Quantity ?? 0,
                input.UnitPrice is { } price ? Money.ToCents(price) : 0,
                Money.ToCents(input.Discount ?? 0),
                input.MealVoucherEligible,
                input.LoyaltyGain is { } gain ? (long?)Money.ToCents(gain) : null,
                input.TwoYearWarranty))
            .ToList();

    private static List<Payment> BuildPayments(IReadOnlyList<PaymentInput> inputs, long totalCents)
    {
        if (inputs.Count == 1 && inputs[0].Amount is null)
        {
            return totalCents > 0 ? [new Payment(inputs[0].Method, totalCents)] : [];
        }

        return inputs
            .Where(input => input.Amount is not null)
            .Select(input => new Payment(input.Method, Money.ToCents(input.Amount!.Value)))
            .ToList();
    }
}
