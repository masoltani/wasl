namespace Wasl.Client.Core.Storage;

/// <summary>
/// Format du fichier de sauvegarde. Toute collection créée par une migration doit être classée ici, soit dans les données
/// sauvegardées, soit dans les données propres à l'appareil : un test échoue sinon, pour ne jamais oublier d'exporter.
/// </summary>
public static class BackupFormat
{
    public const string Name = "wasl-backup";

    /// <summary>Version du format du fichier. À augmenter si la forme du fichier change (pas si le schéma des données change).</summary>
    public const int Version = 1;

    /// <summary>Collections exportées et importées.</summary>
    public static IReadOnlyList<string> BackedUpCollections { get; } = ["receipts", "products"];

    /// <summary>Collections exportées seulement si l'utilisateur le demande (originaux des tickets, lourds), toujours importables.</summary>
    public static IReadOnlyList<string> OptionalCollections { get; } = ["receiptOriginals"];

    /// <summary>Collections que l'import accepte.</summary>
    public static IReadOnlyList<string> ImportableCollections { get; } = [.. BackedUpCollections, .. OptionalCollections];

    /// <summary>Collections propres à l'appareil, jamais exportées (réglages, tickets en attente de lecture).</summary>
    public static IReadOnlyList<string> LocalOnlyCollections { get; } = ["settings", "pendingScans"];
}
