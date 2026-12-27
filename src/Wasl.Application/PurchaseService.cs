using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Part du paiement saisie dans le formulaire. Un montant vide est complété ou ignoré (voir <see cref="PurchaseService"/>).</summary>
public sealed record PaymentInput(PaymentMethod Method, decimal? Amount);

/// <summary>Saisie d'un achat, telle que le formulaire la fournit.</summary>
/// <param name="StoreName">Enseigne, texte libre.</param>
/// <param name="LocalDateTime">Date et heure choisies, à l'heure locale de l'appareil.</param>
/// <param name="Amount">Total TTC en euros ; null si le champ est vide.</param>
/// <param name="Payments">Moyens de paiement, éventuellement aucun.</param>
public sealed record RecordPurchaseCommand(string? StoreName, DateTime LocalDateTime, decimal? Amount, IReadOnlyList<PaymentInput> Payments);

/// <summary>Résultat de l'enregistrement : l'achat créé, ou les raisons du refus. Rien n'est écrit en cas de refus.</summary>
public sealed record RecordPurchaseResult(Receipt? Receipt, IReadOnlyList<ReceiptError> Errors)
{
    public bool Succeeded => Receipt is not null;
}

/// <summary>Saisie manuelle des achats (US-005).</summary>
public sealed class PurchaseService(IRepository<Receipt> receipts, TimeProvider timeProvider)
{
    /// <summary>
    /// Valide puis enregistre un achat saisi à la main (donc sans ticket).
    /// Si une seule ligne de paiement est donnée sans montant, elle reçoit le total ; avec plusieurs lignes, celles sans montant sont ignorées.
    /// </summary>
    public async Task<RecordPurchaseResult> RecordAsync(RecordPurchaseCommand command, CancellationToken cancellationToken = default)
    {
        var totalCents = command.Amount is { } amount ? Money.ToCents(amount) : 0;

        var receipt = new Receipt
        {
            StoreName = NormalizeName(command.StoreName),
            PurchasedAt = ToUtc(command.LocalDateTime),
            TotalCents = totalCents,
            Source = ReceiptSource.Manual,
            Payments = BuildPayments(command.Payments, totalCents),
        };

        var errors = ReceiptRules.Validate(receipt, timeProvider.GetUtcNow());
        if (errors.Count > 0)
        {
            return new RecordPurchaseResult(null, errors);
        }

        await receipts.AddAsync(receipt, cancellationToken);
        return new RecordPurchaseResult(receipt, errors);
    }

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

    private DateTimeOffset ToUtc(DateTime localDateTime)
    {
        var unspecified = DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified);
        var offset = timeProvider.LocalTimeZone.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset).ToUniversalTime();
    }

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
