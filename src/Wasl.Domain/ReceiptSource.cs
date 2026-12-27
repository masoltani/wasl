namespace Wasl.Domain;

/// <summary>Origine des données d'un achat.</summary>
public enum ReceiptSource
{
    /// <summary>Saisi à la main, sans ticket.</summary>
    Manual,

    /// <summary>Extrait d'un ticket photographié ou importé (à partir de l'US-012).</summary>
    Scanned,
}
