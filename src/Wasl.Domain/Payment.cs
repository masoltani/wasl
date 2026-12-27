namespace Wasl.Domain;

/// <summary>Part d'un achat réglée avec un moyen de paiement. Un achat peut en avoir plusieurs (carte + titre-restaurant).</summary>
/// <param name="Method">Moyen utilisé.</param>
/// <param name="AmountCents">Montant en centimes d'euro.</param>
public sealed record Payment(PaymentMethod Method, long AmountCents);
