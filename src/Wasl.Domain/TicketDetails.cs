namespace Wasl.Domain;

/// <summary>
/// Informations lues sur un ticket de caisse, en plus des champs communs à tous les achats (US-014).
/// Présentes seulement pour un achat « avec ticket » ; un achat saisi sans ticket n'en a pas.
/// </summary>
public sealed class TicketDetails
{
    public string? Address { get; set; }

    public string? City { get; set; }

    /// <summary>Total hors taxes, en centimes.</summary>
    public long? TotalExcludingTaxCents { get; set; }

    /// <summary>Total de TVA, en centimes.</summary>
    public long? TaxCents { get; set; }

    /// <summary>Remise sur l'ensemble du ticket, en centimes.</summary>
    public long? TotalDiscountCents { get; set; }

    /// <summary>Nouveau solde de la cagnotte ou de la carte de fidélité, en centimes.</summary>
    public long? LoyaltyBalanceCents { get; set; }

    /// <summary>Modèle d'IA qui a lu le ticket, pour juger la qualité plus tard.</summary>
    public string? Model { get; set; }

    /// <summary>Version du prompt utilisée pour cette lecture.</summary>
    public string? PromptVersion { get; set; }
}
