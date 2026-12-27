namespace Wasl.Domain;

/// <summary>Moyen de paiement d'un achat. Stocké sous forme de texte : on peut ajouter des valeurs, jamais en renommer.</summary>
public enum PaymentMethod
{
    Card,
    Cash,
    MealVoucher,
    Other,
}
