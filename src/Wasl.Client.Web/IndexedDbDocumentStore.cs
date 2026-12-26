using Microsoft.JSInterop;
using Wasl.Application;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Web;

/// <summary>Stockage de documents dans IndexedDB. Toute panne du navigateur devient une <see cref="StorageUnavailableException"/>.</summary>
internal sealed class IndexedDbDocumentStore(IndexedDbConnection connection) : IDocumentStore
{
    public Task<string?> GetAsync(string collection, string key, CancellationToken cancellationToken = default) =>
        InvokeAsync<string?>("get", cancellationToken, collection, key);

    public async Task<IReadOnlyList<string>> ListAsync(string collection, CancellationToken cancellationToken = default) =>
        await InvokeAsync<string[]>("getAll", cancellationToken, collection);

    public Task<bool> AddAsync(string collection, string json, CancellationToken cancellationToken = default) =>
        InvokeAsync<bool>("add", cancellationToken, collection, json);

    public async Task PutAsync(string collection, string json, CancellationToken cancellationToken = default) =>
        await InvokeAsync<bool>("put", cancellationToken, collection, json);

    private async Task<T> InvokeAsync<T>(string function, CancellationToken cancellationToken, params object?[] args)
    {
        var module = await connection.GetOpenModuleAsync(cancellationToken);
        try
        {
            return await module.InvokeAsync<T>(function, cancellationToken, args);
        }
        catch (JSException exception)
        {
            throw new StorageUnavailableException($"Échec de l'opération « {function} » sur le stockage local.", exception);
        }
    }
}
