using System.Text.Json;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Core.Tests;

/// <summary>Stockage de documents en mémoire, qui garde les JSON tels quels et les range par leur propriété « id », comme IndexedDB.</summary>
internal sealed class InMemoryDocumentStore : IDocumentStore
{
    public Dictionary<string, Dictionary<string, string>> Collections { get; } = [];

    public Task<string?> GetAsync(string collection, string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Documents(collection).GetValueOrDefault(key));

    public Task<IReadOnlyList<string>> ListAsync(string collection, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(Documents(collection).Values.ToList());

    public Task<bool> AddAsync(string collection, string json, CancellationToken cancellationToken = default) =>
        Task.FromResult(Documents(collection).TryAdd(KeyOf(json), json));

    public Task PutAsync(string collection, string json, CancellationToken cancellationToken = default)
    {
        Documents(collection)[KeyOf(json)] = json;
        return Task.CompletedTask;
    }

    public Dictionary<string, string> Documents(string collection)
    {
        if (!Collections.TryGetValue(collection, out var documents))
        {
            documents = [];
            Collections[collection] = documents;
        }

        return documents;
    }

    private static string KeyOf(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("id").GetString()!;
    }
}

/// <summary>Horloge réglable, fuseau local UTC+1 sans heure d'été.</summary>
internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private static readonly TimeZoneInfo Plus1 =
        TimeZoneInfo.CreateCustomTimeZone("test-utc+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1");

    private DateTimeOffset _now = start;

    public void Advance(TimeSpan duration) => _now += duration;

    public override DateTimeOffset GetUtcNow() => _now;

    public override TimeZoneInfo LocalTimeZone => Plus1;
}
