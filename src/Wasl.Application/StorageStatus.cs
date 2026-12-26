namespace Wasl.Application;

/// <summary>Raison pour laquelle le stockage local est inutilisable.</summary>
public enum StorageFailure
{
    /// <summary>Le stockage est utilisable.</summary>
    None,

    /// <summary>Le navigateur n'offre pas IndexedDB, ou en interdit l'usage (navigation privée de certains navigateurs).</summary>
    Unsupported,

    /// <summary>La base a été créée par une version plus récente de l'application.</summary>
    SchemaTooNew,

    /// <summary>Un autre onglet garde une ancienne version de la base ouverte.</summary>
    BlockedByOtherTab,

    /// <summary>Autre erreur.</summary>
    Unknown,
}

/// <summary>Réponse du navigateur à la demande de stockage persistant (qui évite l'effacement automatique des données).</summary>
public enum PersistenceState
{
    /// <summary>Pas demandé, ou stockage indisponible.</summary>
    Unknown,
    Granted,
    Denied,
    NotSupported,
}

/// <summary>État du stockage local après initialisation. Un refus de persistance n'empêche pas d'utiliser l'application.</summary>
public sealed record StorageStatus(StorageFailure Failure, PersistenceState Persistence = PersistenceState.Unknown, string? Detail = null)
{
    public bool IsAvailable => Failure == StorageFailure.None;

    public static StorageStatus Failed(StorageFailure failure, string? detail = null) => new(failure, PersistenceState.Unknown, detail);
}
