using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Fichier d'origine d'un ticket, prêt à être conservé : image déjà réduite ou PDF, en base 64.</summary>
public sealed record OriginalFile(string Name, string MimeType, string Base64)
{
    /// <summary>Taille réelle du fichier (avant codage en base 64).</summary>
    public long SizeBytes
    {
        get
        {
            var padding = Base64.EndsWith("==", StringComparison.Ordinal) ? 2 : Base64.EndsWith('=') ? 1 : 0;
            return (long)Base64.Length / 4 * 3 - padding;
        }
    }
}

/// <summary>Contenu d'un original relu depuis le stockage.</summary>
public sealed record OriginalContent(string Name, string MimeType, string Base64);

/// <summary>Espace occupé par les originaux des achats actifs.</summary>
public sealed record OriginalsUsage(int Count, long Bytes);

/// <summary>Limites de conservation des originaux (US-019).</summary>
public static class OriginalLimits
{
    /// <summary>Un PDF plus lourd n'est pas conservé : il ne se comprime pas ici.</summary>
    public const long MaxPdfBytes = 3 * 1024 * 1024;

    /// <summary>Plafond de tous les originaux d'un même achat.</summary>
    public const long MaxBytesPerReceipt = 8 * 1024 * 1024;

    /// <summary>Un original d'un achat supprimé est effacé pour de bon après ce délai (jusque-là, « annuler » le ramène).</summary>
    public static readonly TimeSpan DeletionGrace = TimeSpan.FromDays(1);
}

/// <summary>Conservation locale des originaux des tickets (US-019).</summary>
public interface IReceiptOriginals
{
    /// <summary>Range les fichiers et les rattache à l'achat (déjà enregistré). Renvoie les références ajoutées.</summary>
    /// <exception cref="InvalidOperationException">Le total dépasse <see cref="OriginalLimits.MaxBytesPerReceipt"/> ou un fichier est vide.</exception>
    /// <exception cref="KeyNotFoundException">L'achat n'existe pas.</exception>
    Task<IReadOnlyList<StoredOriginal>> AttachAsync(Guid receiptId, IReadOnlyList<OriginalFile> files, CancellationToken cancellationToken = default);

    /// <summary>Contenu d'un original, ou null s'il est absent de cet appareil (sauvegarde sans originaux), supprimé ou effacé.</summary>
    Task<OriginalContent?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Marque les originaux de l'achat comme supprimés (le contenu reste le temps de pouvoir annuler).</summary>
    Task MarkDeletedAsync(Receipt receipt, CancellationToken cancellationToken = default);

    /// <summary>Annule la suppression des originaux de l'achat, s'ils n'ont pas encore été effacés.</summary>
    Task RestoreAsync(Receipt receipt, CancellationToken cancellationToken = default);

    /// <summary>Efface le contenu des originaux supprimés depuis plus de <see cref="OriginalLimits.DeletionGrace"/>. Renvoie le nombre de fichiers effacés.</summary>
    Task<int> PurgeDeletedAsync(CancellationToken cancellationToken = default);

    /// <summary>Nombre et taille des originaux des achats actifs.</summary>
    Task<OriginalsUsage> GetUsageAsync(CancellationToken cancellationToken = default);
}

/// <summary>Taille d'un fichier en texte lisible, à la française et sans dépendre de la culture du navigateur : « 412 Ko », « 1,3 Mo ».</summary>
public static class FileSizes
{
    public static string Format(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{Math.Max(bytes, 0)} o";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{(bytes + 512) / 1024} Ko";
        }

        var tenths = (bytes * 10 + 524_288) / 1_048_576;
        return $"{tenths / 10},{tenths % 10} Mo";
    }
}
