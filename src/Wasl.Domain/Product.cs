namespace Wasl.Domain;

/// <summary>Unité dans laquelle la contenance d'un produit est exprimée.</summary>
public enum ProductUnit
{
    /// <summary>À la pièce (un pain, une boîte de 6 œufs : la contenance est un nombre de pièces).</summary>
    Piece,
    Kilogram,
    Gram,
    Litre,
    Centilitre,
    Millilitre,
}

/// <summary>
/// Article lisible du catalogue (« Lait GrandLait 1L Bouteille », US-022). Il n'est pas lié à une enseigne : ce sont les alias
/// (US-023) qui relient le nom technique imprimé par une enseigne à un produit.
/// </summary>
public sealed class Product : Entity
{
    /// <summary>Nom lisible, obligatoire.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Marque, facultative.</summary>
    public string? Brand { get; set; }

    public ProductUnit Unit { get; set; } = ProductUnit.Piece;

    /// <summary>Contenance exprimée en <see cref="Unit"/> (1 pour une bouteille de 1 L) ; null si elle n'est pas connue.</summary>
    public decimal? Content { get; set; }

    /// <summary>Éligibilité aux titres-restaurant par défaut (RG-09), reprise à chaque achat de ce produit.</summary>
    public bool MealVoucherEligible { get; set; }

    /// <summary>Garantie légale de 2 ans par défaut (appareil électrique ou électronique).</summary>
    public bool TwoYearWarranty { get; set; }
}
