namespace Wasl.Domain;

/// <summary>
/// Un achat : un passage en magasin. Les montants sont en centimes d'euro (entiers : pas d'erreur d'arrondi).
/// L'enseigne est un nom libre pour l'instant ; le catalogue des enseignes arrivera avec l'US-022.
/// </summary>
public sealed class Receipt : Entity
{
    public string StoreName { get; set; } = string.Empty;

    /// <summary>Date et heure de l'achat, en UTC.</summary>
    public DateTimeOffset PurchasedAt { get; set; }

    /// <summary>Total TTC en centimes.</summary>
    public long TotalCents { get; set; }

    public ReceiptSource Source { get; set; } = ReceiptSource.Manual;

    /// <summary>Informations lues sur le ticket ; null pour un achat saisi sans ticket.</summary>
    public TicketDetails? Ticket { get; set; }

    /// <summary>Originaux conservés pour cet achat (photos ou PDF du ticket, US-019). Le contenu est rangé à part.</summary>
    public List<StoredOriginal> Originals { get; set; } = [];

    /// <summary>Répartition du paiement. Vide si le moyen n'est pas connu.</summary>
    public List<Payment> Payments { get; set; } = [];

    /// <summary>Lignes de l'achat. Vide pour un achat saisi sans détail : il reste valide.</summary>
    public List<ReceiptItem> Items { get; set; } = [];
}
