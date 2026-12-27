using System.Text.Json;
using Wasl.Application;
using Wasl.Domain;

namespace Wasl.Client.Core.Storage;

/// <summary>
/// Dépôt persistant au-dessus d'un <see cref="IDocumentStore"/>. Même contrat et mêmes règles que
/// <see cref="InMemoryRepository{T}"/> : seul l'endroit où vivent les données change.
/// </summary>
public sealed class DocumentRepository<T>(IDocumentStore store, string collection, TimeProvider timeProvider)
    : IRepository<T> where T : Entity
{
    public async Task<T?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await ReadAsync(id, cancellationToken);
        return item is { IsDeleted: false } ? item : null;
    }

    public async Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken = default)
    {
        var documents = await store.ListAsync(collection, cancellationToken);
        return documents.Select(Deserialize).Where(item => !item.IsDeleted).ToList();
    }

    public async Task AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        entity.CreatedAt = now;
        entity.UpdatedAt = now;

        if (!await store.AddAsync(collection, Serialize(entity), cancellationToken))
        {
            throw new InvalidOperationException($"Une entité porte déjà l'identifiant {entity.Id}.");
        }
    }

    public async Task UpdateAsync(T entity, CancellationToken cancellationToken = default)
    {
        var existing = await ReadAsync(entity.Id, cancellationToken);
        if (existing is null || existing.IsDeleted)
        {
            throw new KeyNotFoundException($"Aucune entité active ne porte l'identifiant {entity.Id}.");
        }

        entity.CreatedAt = existing.CreatedAt;
        entity.UpdatedAt = timeProvider.GetUtcNow();
        await store.PutAsync(collection, Serialize(entity), cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var existing = await ReadAsync(id, cancellationToken);
        if (existing is null || existing.IsDeleted)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        existing.DeletedAt = now;
        existing.UpdatedAt = now;
        await store.PutAsync(collection, Serialize(existing), cancellationToken);
    }

    public async Task RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var existing = await ReadAsync(id, cancellationToken);
        if (existing is not { IsDeleted: true })
        {
            return;
        }

        existing.DeletedAt = null;
        existing.UpdatedAt = timeProvider.GetUtcNow();
        await store.PutAsync(collection, Serialize(existing), cancellationToken);
    }

    private async Task<T?> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await store.GetAsync(collection, id.ToString(), cancellationToken);
        return document is null ? null : Deserialize(document);
    }

    private static string Serialize(T entity) => JsonSerializer.Serialize(entity, StorageJson.Options);

    private static T Deserialize(string json) =>
        JsonSerializer.Deserialize<T>(json, StorageJson.Options)
        ?? throw new InvalidOperationException("Document stocké illisible.");
}
