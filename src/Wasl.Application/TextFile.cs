namespace Wasl.Application;

/// <summary>Fichier texte à remettre à l'utilisateur (sauvegarde JSON).</summary>
public sealed record TextFile(string Name, string MimeType, string Content);

/// <summary>Ce qui s'est passé quand on a remis un fichier à l'utilisateur.</summary>
public enum FileSaveResult
{
    /// <summary>Téléchargé ou enregistré par le navigateur.</summary>
    Saved,

    /// <summary>Envoyé vers une application choisie par l'utilisateur (partage du système).</summary>
    Shared,

    /// <summary>L'utilisateur a fermé la fenêtre de partage : rien n'a été remis.</summary>
    Cancelled,
}

/// <summary>Remet un fichier à l'utilisateur. Chaque hôte fait à sa façon (navigateur, MAUI).</summary>
public interface IFileSaver
{
    /// <summary>Vrai si l'appareil sait partager un fichier (menu de partage du système).</summary>
    Task<bool> CanShareAsync(CancellationToken cancellationToken = default);

    /// <summary>Enregistre le fichier (téléchargement).</summary>
    Task<FileSaveResult> SaveAsync(TextFile file, CancellationToken cancellationToken = default);

    /// <summary>Partage le fichier ; se rabat sur l'enregistrement si le partage échoue.</summary>
    Task<FileSaveResult> ShareAsync(TextFile file, CancellationToken cancellationToken = default);
}
