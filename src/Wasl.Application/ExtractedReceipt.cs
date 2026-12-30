using System.Text.Json.Serialization;

namespace Wasl.Application;

/// <summary>
/// Ce que l'IA a lu sur un ticket (US-012). Les noms JSON sont ceux du schéma envoyé à l'IA (voir <see cref="ExtractionSchema"/>).
/// Tout champ illisible vaut null : l'IA n'a pas le droit d'inventer. Montants en centimes entiers.
/// Ce n'est pas un achat : rien n'est enregistré tant que l'utilisateur n'a pas relu et validé (RG-14).
/// </summary>
public sealed class ExtractedReceipt
{
    [JsonPropertyName("ticket")]
    public ExtractedHeader? Header { get; set; }

    [JsonPropertyName("lignes")]
    public List<ExtractedItem>? Items { get; set; }

    [JsonPropertyName("paiements")]
    public List<ExtractedPayment>? Payments { get; set; }
}

public sealed class ExtractedHeader
{
    /// <summary>Date et heure, ISO 8601 (« 2026-12-05T17:42:00+01:00 »).</summary>
    [JsonPropertyName("date_achat")]
    public string? PurchasedAt { get; set; }

    [JsonPropertyName("enseigne")]
    public string? Store { get; set; }

    [JsonPropertyName("adresse")]
    public string? Address { get; set; }

    [JsonPropertyName("ville")]
    public string? City { get; set; }

    [JsonPropertyName("total_ttc_cts")]
    public long? TotalCents { get; set; }

    [JsonPropertyName("total_ht_cts")]
    public long? TotalExcludingTaxCents { get; set; }

    [JsonPropertyName("total_tva_cts")]
    public long? TaxCents { get; set; }

    [JsonPropertyName("remise_totale_cts")]
    public long? TotalDiscountCents { get; set; }

    /// <summary>Nouveau solde de la cagnotte ou carte de fidélité, s'il est imprimé.</summary>
    [JsonPropertyName("solde_fidelite_cts")]
    public long? LoyaltyBalanceCents { get; set; }
}

public sealed class ExtractedItem
{
    /// <summary>Nom tel qu'imprimé (« LAIT XD2S 1L »).</summary>
    [JsonPropertyName("nom_technique")]
    public string? TechnicalName { get; set; }

    [JsonPropertyName("quantite")]
    public decimal? Quantity { get; set; }

    /// <summary>« piece », « kg », « l »…</summary>
    [JsonPropertyName("unite")]
    public string? Unit { get; set; }

    [JsonPropertyName("prix_unitaire_cts")]
    public long? UnitPriceCents { get; set; }

    /// <summary>Remise sur cette ligne, en positif.</summary>
    [JsonPropertyName("remise_cts")]
    public long? DiscountCents { get; set; }

    [JsonPropertyName("gain_fidelite_cts")]
    public long? LoyaltyGainCents { get; set; }

    [JsonPropertyName("eligible_titre_resto")]
    public bool? MealVoucherEligible { get; set; }

    [JsonPropertyName("garantie_2_ans")]
    public bool? TwoYearWarranty { get; set; }

    /// <summary>Confiance de l'IA dans cette ligne, de 0 à 1.</summary>
    [JsonPropertyName("confiance")]
    public double? Confidence { get; set; }

    /// <summary>Montant de la ligne en centimes, null si la quantité ou le prix manque.</summary>
    [JsonIgnore]
    public long? LineTotalCents =>
        Quantity is { } quantity && UnitPriceCents is { } price
            ? (long)Math.Round(quantity * price, MidpointRounding.AwayFromZero) - (DiscountCents ?? 0)
            : null;
}

public sealed class ExtractedPayment
{
    /// <summary>Moyen de paiement tel qu'imprimé (« CB », « Titre-restaurant »…).</summary>
    [JsonPropertyName("methode")]
    public string? Method { get; set; }

    [JsonPropertyName("montant_cts")]
    public long? AmountCents { get; set; }
}
