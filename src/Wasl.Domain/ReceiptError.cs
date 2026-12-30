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

    /// <summary>Un montant du ticket (HT, TVA, remise totale, fidélité) est négatif ou démesuré.</summary>
    TicketAmountInvalid,

    /// <summary>Un achat identique (enseigne, date et heure, total) existe déjà (RG-01). Demandé seulement à l'enregistrement d'un ticket.</summary>
    PossibleDuplicate,
}
