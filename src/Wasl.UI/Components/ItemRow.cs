using Wasl.Application;

namespace Wasl.UI.Components;

/// <summary>Ligne d'article en cours de saisie (formulaire d'achat). Les montants sont en euros, comme dans les champs.</summary>
public sealed class ItemRow
{
    public string? Name { get; set; }

    public decimal? Quantity { get; set; } = 1;

    public decimal? UnitPrice { get; set; }

    public decimal? Discount { get; set; }

    public decimal? Loyalty { get; set; }

    public bool MealVoucher { get; set; }

    public bool Warranty { get; set; }

    /// <summary>Confiance de l'IA dans cette ligne (0 à 1) ; null pour une ligne saisie à la main.</summary>
    public double? Confidence { get; set; }

    /// <summary>Ligne telle que l'IA l'a lue : tant qu'elle n'a pas changé, elle reste signalée si elle est douteuse.</summary>
    public ItemInput? Original { get; set; }

    /// <summary>L'utilisateur a relu la ligne et la confirme telle quelle.</summary>
    public bool Reviewed { get; set; }

    public ItemInput ToInput() => new(Name, Quantity, UnitPrice, Discount, MealVoucher, Loyalty, Warranty);
}
