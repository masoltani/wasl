namespace Wasl.Application;

/// <summary>Raison pour laquelle un fichier de sauvegarde ne peut pas être importé.</summary>
public enum BackupProblem
{
    /// <summary>Le contenu n'est pas du JSON.</summary>
    NotJson,

    /// <summary>JSON valide, mais pas une sauvegarde Wasl.</summary>
    NotAWaslBackup,

    /// <summary>Format de fichier plus récent que cette version de l'application.</summary>
    FormatTooNew,

    /// <summary>Données créées par une version plus récente de l'application (schéma plus récent).</summary>
    SchemaTooNew,

    /// <summary>Le fichier contient une collection que cette version ne sait pas ranger.</summary>
    UnknownCollection,

    /// <summary>Des documents n'ont pas d'identifiant ou de date de modification valides.</summary>
    InvalidDocument,
}

/// <param name="Detail">Précision : nom de la collection, nombre de documents invalides, numéro de version.</param>
public sealed record BackupIssue(BackupProblem Problem, string? Detail = null);

/// <summary>Écriture prévue par un import, calculée à l'aperçu.</summary>
public sealed record PlannedWrite(string Collection, string Id, string Json, bool IsNew);

/// <summary>Comptes d'une collection pour un import.</summary>
/// <param name="ToAdd">Documents inconnus ici, qui seront ajoutés.</param>
/// <param name="ToUpdate">Documents connus mais plus récents dans le fichier, qui remplaceront la version d'ici.</param>
/// <param name="Skipped">Documents déjà à jour ici, ou plus récents ici : ils ne changent pas.</param>
public sealed record CollectionImport(string Collection, int ToAdd, int ToUpdate, int Skipped);

/// <summary>Aperçu d'un import : ce qu'il ferait, sans rien écrire.</summary>
public sealed record ImportPreview(
    IReadOnlyList<BackupIssue> Issues,
    DateTimeOffset? ExportedAt,
    IReadOnlyList<CollectionImport> Collections,
    IReadOnlyList<PlannedWrite> Writes)
{
    public bool CanApply => Issues.Count == 0;

    public int ToAdd => Collections.Sum(c => c.ToAdd);

    public int ToUpdate => Collections.Sum(c => c.ToUpdate);

    public int Skipped => Collections.Sum(c => c.Skipped);
}

/// <summary>Ce qu'un import a réellement écrit.</summary>
public sealed record ImportResult(int Added, int Updated, int Skipped);

/// <summary>État de la sauvegarde sur cet appareil.</summary>
/// <param name="ReminderDays">Délai du rappel en jours ; 0 si désactivé.</param>
/// <param name="DaysSinceExport">Jours entiers depuis le dernier export ; null s'il n'y en a jamais eu.</param>
public sealed record BackupStatus(DateTimeOffset? LastExportAt, int ReminderDays, bool ReminderDue, int? DaysSinceExport);

/// <summary>Sauvegarde et restauration des données de l'utilisateur (US-009).</summary>
public interface IBackupService
{
    /// <summary>Fichier JSON versionné contenant toutes les données, suppressions logiques comprises, sans les originaux des tickets. N'enregistre rien.</summary>
    Task<TextFile> ExportAsync(CancellationToken cancellationToken = default);

    /// <summary>Comme <see cref="ExportAsync(CancellationToken)"/>, avec en plus (ou non) les photos et PDF d'origine des tickets (US-019), qui alourdissent le fichier.</summary>
    Task<TextFile> ExportAsync(bool includeOriginals, CancellationToken cancellationToken = default);

    /// <summary>À appeler une fois le fichier réellement remis à l'utilisateur : date l'export et repousse le rappel.</summary>
    Task MarkExportedAsync(CancellationToken cancellationToken = default);

    /// <summary>Lit le fichier et dit ce que l'import ferait. N'écrit rien et ne lève pas d'exception pour un fichier invalide.</summary>
    Task<ImportPreview> PreviewImportAsync(string json, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fusionne l'aperçu confirmé : ajoute les documents inconnus et remplace ceux dont la version du fichier est plus récente.
    /// Ne supprime rien. Revérifie chaque document au moment d'écrire.
    /// </summary>
    /// <exception cref="InvalidOperationException">L'aperçu contient des problèmes.</exception>
    Task<ImportResult> ApplyImportAsync(ImportPreview preview, CancellationToken cancellationToken = default);

    Task<BackupStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Règle le délai du rappel, de 0 (jamais) à 365 jours.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Délai hors limites.</exception>
    Task SetReminderDaysAsync(int days, CancellationToken cancellationToken = default);

    /// <summary>Reporte le rappel de quelques jours (bouton « Plus tard »).</summary>
    Task SnoozeReminderAsync(CancellationToken cancellationToken = default);
}
