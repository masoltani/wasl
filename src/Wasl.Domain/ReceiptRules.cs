namespace Wasl.Domain;

/// <summary>Règles de validité d'un achat.</summary>
public static class ReceiptRules
{
    /// <summary>Liste, dans un ordre stable et sans doublon, les raisons de refuser l'achat. Vide si l'achat est valide.</summary>
    public static IReadOnlyList<ReceiptError> Validate(Receipt receipt, DateTimeOffset now)
    {
        var errors = new List<ReceiptError>();

        if (string.IsNullOrWhiteSpace(receipt.StoreName))
        {
            errors.Add(ReceiptError.StoreNameMissing);
        }

        if (receipt.PurchasedAt > now)
        {
            errors.Add(ReceiptError.DateInFuture);
        }

        if (receipt.TotalCents <= 0)
        {
            errors.Add(ReceiptError.TotalNotPositive);
        }
        else if (receipt.TotalCents > Money.MaxTotalCents)
        {
            errors.Add(ReceiptError.TotalTooLarge);
        }

        if (receipt.Payments.Any(payment => payment.AmountCents <= 0))
        {
            errors.Add(ReceiptError.PaymentNotPositive);
        }
        else if (receipt.TotalCents > 0 && receipt.Payments.Count > 0 && receipt.Payments.Sum(p => p.AmountCents) != receipt.TotalCents)
        {
            errors.Add(ReceiptError.PaymentsDifferFromTotal);
        }

        ValidateItems(receipt.Items, errors);

        if (receipt.Ticket is { } ticket
            && new[] { ticket.TotalExcludingTaxCents, ticket.TaxCents, ticket.TotalDiscountCents, ticket.LoyaltyBalanceCents }
                .Any(amount => amount < 0 || amount > Money.MaxTotalCents))
        {
            errors.Add(ReceiptError.TicketAmountInvalid);
        }

        return errors;
    }

    /// <summary>Somme des lignes (remises déduites). Sert à l'écart avec le total de l'achat : un écart n'est pas une erreur.</summary>
    public static long ItemsTotalCents(IEnumerable<ReceiptItem> items) => items.Sum(item => item.LineTotalCents);

    /// <summary>Quantité maximale par ligne ; au-delà, c'est une faute de frappe.</summary>
    public const decimal MaxQuantity = 100_000m;

    private static void ValidateItems(IReadOnlyList<ReceiptItem> items, List<ReceiptError> errors)
    {
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Name))
            {
                AddOnce(errors, ReceiptError.ItemNameMissing);
            }

            if (item.Quantity > MaxQuantity || item.UnitPriceCents > Money.MaxTotalCents
                || item.DiscountCents > Money.MaxTotalCents || item.LoyaltyGainCents > Money.MaxTotalCents)
            {
                AddOnce(errors, ReceiptError.ItemTooLarge);
                continue;
            }

            if (item.Quantity <= 0)
            {
                AddOnce(errors, ReceiptError.ItemQuantityNotPositive);
            }

            if (item.UnitPriceCents < 0)
            {
                AddOnce(errors, ReceiptError.ItemPriceNegative);
            }

            if (item.LoyaltyGainCents < 0)
            {
                AddOnce(errors, ReceiptError.ItemLoyaltyNegative);
            }

            if (item.Quantity > 0 && item.UnitPriceCents >= 0 && (item.DiscountCents < 0 || item.LineTotalCents < 0))
            {
                AddOnce(errors, ReceiptError.ItemDiscountInvalid);
            }
        }
    }

    private static void AddOnce(List<ReceiptError> errors, ReceiptError error)
    {
        if (!errors.Contains(error))
        {
            errors.Add(error);
        }
    }
}
