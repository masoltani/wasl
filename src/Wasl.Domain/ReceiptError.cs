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

    ItemNameMissing,

    /// <summary>Quantité vide, nulle ou négative.</summary>
    ItemQuantityNotPositive,
    ItemPriceMissing,
    ItemPriceNegative,

    /// <summary>Remise négative, ou plus grande que le montant de la ligne.</summary>
    ItemDiscountInvalid,
    ItemLoyaltyNegative,
    ItemTooLarge,
}
