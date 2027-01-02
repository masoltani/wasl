using System.Text.Json.Serialization;

namespace Wasl.Domain;

/// <summary>
/// Ligne d'un achat. Les montants sont en centimes. La quantité est décimale (0,734 kg de fromage).
/// <see cref="ProductId"/> relie la ligne à un produit du catalogue (US-022 pour le champ, US-023 pour la liaison) ; null tant qu'elle n'est pas identifiée.
/// </summary>
/// <param name="Name">Nom de l'article, tel que saisi ou lu sur le ticket.</param>
/// <param name="Quantity">Quantité (nombre d'unités, ou poids, ou volume).</param>
/// <param name="UnitPriceCents">Prix unitaire TTC, avant remise.</param>
/// <param name="DiscountCents">Remise sur la ligne, positive ; 0 s'il n'y en a pas.</param>
/// <param name="MealVoucherEligible">L'article peut être payé en titre-restaurant (alimentation).</param>
/// <param name="LoyaltyGainCents">Gain de fidélité ou de cagnotte sur la ligne ; null s'il n'y en a pas.</param>
/// <param name="TwoYearWarranty">Appareil couvert par la garantie légale de 2 ans.</param>
/// <param name="ProductId">Produit du catalogue auquel la ligne est rattachée ; null si elle n'est pas identifiée.</param>
public sealed record ReceiptItem(
    string Name,
    decimal Quantity,
    long UnitPriceCents,
    long DiscountCents = 0,
    bool MealVoucherEligible = false,
    long? LoyaltyGainCents = null,
    bool TwoYearWarranty = false,
    Guid? ProductId = null)
{
    /// <summary>Montant de la ligne : quantité × prix unitaire, arrondi au centime, moins la remise. Calculé, donc jamais stocké.</summary>
    [JsonIgnore]
    public long LineTotalCents =>
        (long)Math.Round(Quantity * UnitPriceCents, MidpointRounding.AwayFromZero) - DiscountCents;
}
