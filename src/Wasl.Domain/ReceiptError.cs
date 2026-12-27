namespace Wasl.Domain;

/// <summary>Raison pour laquelle un achat est refusé. L'interface les traduit en messages.</summary>
public enum ReceiptError
{
    StoreNameMissing,
    DateInFuture,

    /// <summary>Montant vide, nul ou négatif.</summary>
    TotalNotPositive,
    TotalTooLarge,
    PaymentNotPositive,
    PaymentsDifferFromTotal,
}
