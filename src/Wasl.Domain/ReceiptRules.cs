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

        return errors;
    }
}
