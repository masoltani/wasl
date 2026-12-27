namespace Wasl.Application;

/// <summary>
/// Critères de l'historique. Tout critère vide est ignoré. Les dates sont des jours locaux, bornes comprises ;
/// les montants sont en euros TTC, bornes comprises.
/// </summary>
/// <param name="Store">Texte contenu dans le nom de l'enseigne, casse ignorée.</param>
public sealed record PurchaseFilter(
    string? Store = null,
    DateOnly? From = null,
    DateOnly? To = null,
    decimal? MinAmount = null,
    decimal? MaxAmount = null)
{
    public static PurchaseFilter None { get; } = new();

    public bool IsEmpty => this == None;
}
