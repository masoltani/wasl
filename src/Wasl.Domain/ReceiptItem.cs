using System.Text.Json.Serialization;

namespace Wasl.Domain;

/// <summary>
/// Ligne d'un achat. Les montants sont en centimes. La quantité est décimale (0,734 kg de fromage).
/// Les liens vers le catalogue (produit, alias) s'ajouteront avec l'US-022.
/// </summary>
/// <param name="Name">Nom de l'article, tel que saisi ou lu sur le ticket.</param>
/// <param name="Quantity">Quantité (nombre d'unités, ou poids, ou volume).</param>
/// <param name="UnitPriceCents">Prix unitaire TTC, avant remise.</param>
/// <param name="DiscountCents">Remise sur la ligne, positive ; 0 s'il n'y en a pas.</param>
/// <param name="MealVoucherEligible">L'article peut être payé en titre-restaurant (alimentation).</param>
/// <param name="LoyaltyGainCents">Gain de fidélité ou de cagnotte sur la ligne ; null s'il n'y en a pas.</param>
/// <param name="TwoYearWarranty">Appareil couvert par la garantie légale de 2 ans.</param>
public sealed record ReceiptItem(
    string Name,
    decimal Quantity,
    long UnitPriceCents,
    long DiscountCents = 0,
    bool MealVoucherEligible = false,
    long? LoyaltyGainCents = null,
    bool TwoYearWarranty = false)
{
    /// <summary>Montant de la ligne : quantité × prix unitaire, arrondi au centime, moins la remise. Calculé, donc jamais stocké.</summary>
    [JsonIgnore]
    public long LineTotalCents =>
        (long)Math.Round(Quantity * UnitPriceCents, MidpointRounding.AwayFromZero) - DiscountCents;
}
