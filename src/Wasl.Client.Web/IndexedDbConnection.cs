using System.Text.Json;
using Microsoft.JSInterop;
using Wasl.Application;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Web;

/// <summary>Résultat brut renvoyé par <c>open</c> côté JavaScript.</summary>
internal sealed record OpenResult(string? Failure, string? Detail);

/// <summary>
/// Connexion unique à IndexedDB. Charge le module JavaScript à la demande, ouvre la base, applique les migrations et
/// demande la persistance. Après un échec, un nouvel appel retente tout (cas d'un autre onglet qui se ferme).
/// </summary>
internal sealed class IndexedDbConnection(IJSRuntime js) : IStorageInitializer, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-storage.js";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IJSObjectReference? _module;
    private StorageStatus? _status;

    public async Task<StorageStatus> InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_status is { IsAvailable: true })
            {
                return _status;
            }

            _status = await OpenAsync(cancellationToken);
            return _status;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Module prêt à l'emploi, ou <see cref="StorageUnavailableException"/> si le stockage n'a pas pu s'ouvrir.</summary>
    public async Task<IJSObjectReference> GetOpenModuleAsync(CancellationToken cancellationToken)
    {
        var status = await InitializeAsync(cancellationToken);
        if (!status.IsAvailable || _module is null)
        {
            throw new StorageUnavailableException($"Stockage local indisponible ({status.Failure}).");
        }

        return _module;
    }

    private async Task<StorageStatus> OpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            SchemaMigrations.Validate(SchemaMigrations.All);

            _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);

            var opened = await _module.InvokeAsync<OpenResult>(
                "open", cancellationToken, SchemaMigrations.DatabaseName, SchemaMigrations.All);

            if (opened.Failure is not null)
            {
                return StorageStatus.Failed(ParseFailure(opened.Failure), opened.Detail);
            }

            var persistence = await _module.InvokeAsync<string>("requestPersistence", cancellationToken);
            return new StorageStatus(StorageFailure.None, ParsePersistence(persistence));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException or JsonException or HttpRequestException)
        {
            return StorageStatus.Failed(StorageFailure.Unknown, exception.Message);
        }
    }

    internal static StorageFailure ParseFailure(string failure) => failure switch
    {
        "unsupported" => StorageFailure.Unsupported,
        "schemaTooNew" => StorageFailure.SchemaTooNew,
        "blocked" => StorageFailure.BlockedByOtherTab,
        _ => StorageFailure.Unknown,
    };

    internal static PersistenceState ParsePersistence(string state) => state switch
    {
        "granted" => PersistenceState.Granted,
        "denied" => PersistenceState.Denied,
        "unsupported" => PersistenceState.NotSupported,
        _ => PersistenceState.Unknown,
    };

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // Le navigateur est déjà fermé : rien à libérer.
            }
        }

        _gate.Dispose();
    }
}
