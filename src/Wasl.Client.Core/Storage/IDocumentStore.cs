namespace Wasl.Client.Core.Storage;

/// <summary>
/// Stockage bas niveau par collection : des documents JSON identifiés par une clé texte.
/// Implémenté par l'hôte (IndexedDB pour le web ; SQLite pour MAUI plus tard).
/// </summary>
public interface IDocumentStore
{
    /// <summary>Document JSON de la clé, ou null s'il n'existe pas.</summary>
    Task<string?> GetAsync(string collection, string key, CancellationToken cancellationToken = default);

    /// <summary>Tous les documents JSON de la collection.</summary>
    Task<IReadOnlyList<string>> ListAsync(string collection, CancellationToken cancellationToken = default);

    /// <summary>Ajoute le document. Renvoie false, sans rien écrire, si la clé existe déjà.</summary>
    Task<bool> AddAsync(string collection, string json, CancellationToken cancellationToken = default);

    /// <summary>Remplace le document de même clé, ou le crée.</summary>
    Task PutAsync(string collection, string json, CancellationToken cancellationToken = default);
}
