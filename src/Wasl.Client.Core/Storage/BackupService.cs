using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wasl.Application;
using Wasl.Domain;

namespace Wasl.Client.Core.Storage;

/// <summary>
/// Sauvegarde et restauration (US-009). Le fichier garde les documents tels qu'ils sont stockés, suppressions logiques
/// comprises : une suppression faite sur un appareil se propage donc à l'autre à l'import. L'import ne supprime jamais rien
/// et ne remplace un document que si celui du fichier est strictement plus récent (<c>updatedAt</c>).
/// </summary>
public sealed class BackupService(IDocumentStore store, IRepository<AppSettings> settings, TimeProvider timeProvider) : IBackupService
{
    /// <summary>Durée du report du rappel (bouton « Plus tard »).</summary>
    internal const int SnoozeDays = 7;

    private const int MaxReminderDays = 365;

    private static readonly JsonSerializerOptions FileOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Les documents importés sont rangés en JSON compact, comme ceux que le dépôt écrit lui-même.
    private static readonly JsonSerializerOptions CompactOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public Task<TextFile> ExportAsync(CancellationToken cancellationToken = default) => ExportAsync(false, cancellationToken);

    public async Task<TextFile> ExportAsync(bool includeOriginals, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var collections = new JsonObject();

        var exported = includeOriginals ? BackupFormat.ImportableCollections : BackupFormat.BackedUpCollections;
        foreach (var collection in exported)
        {
            var documents = new List<(string Id, JsonNode Node)>();
            foreach (var json in await store.ListAsync(collection, cancellationToken))
            {
                var node = JsonNode.Parse(json)!;
                documents.Add((node["id"]!.GetValue<string>(), node));
            }

            var sorted = new JsonArray();
            foreach (var (_, node) in documents.OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                sorted.Add(node);
            }

            collections[collection] = sorted;
        }

        var root = new JsonObject
        {
            ["format"] = BackupFormat.Name,
            ["formatVersion"] = BackupFormat.Version,
            ["appVersion"] = AppInfo.Version,
            ["schemaVersion"] = SchemaMigrations.CurrentVersion,
            ["exportedAt"] = now.ToString("O", CultureInfo.InvariantCulture),
            ["collections"] = collections,
        };

        var localDate = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new TextFile($"wasl-sauvegarde-{localDate}.json", "application/json", root.ToJsonString(FileOptions));
    }

    public async Task MarkExportedAsync(CancellationToken cancellationToken = default)
    {
        var current = await LoadSettingsAsync(cancellationToken);
        current.LastExportAt = timeProvider.GetUtcNow();
        current.ReminderSnoozedUntil = null;
        await settings.UpdateAsync(current, cancellationToken);
    }

    public async Task<ImportPreview> PreviewImportAsync(string json, CancellationToken cancellationToken = default)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Rejected(BackupProblem.NotJson);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !IsString(root, "format", BackupFormat.Name)
                || !TryGetInt(root, "formatVersion", out var formatVersion)
                || !TryGetInt(root, "schemaVersion", out var schemaVersion)
                || !root.TryGetProperty("collections", out var collections)
                || collections.ValueKind != JsonValueKind.Object)
            {
                return Rejected(BackupProblem.NotAWaslBackup);
            }

            if (formatVersion > BackupFormat.Version)
            {
                return Rejected(BackupProblem.FormatTooNew, formatVersion.ToString(CultureInfo.InvariantCulture));
            }

            if (schemaVersion > SchemaMigrations.CurrentVersion)
            {
                return Rejected(BackupProblem.SchemaTooNew, schemaVersion.ToString(CultureInfo.InvariantCulture));
            }

            DateTimeOffset? exportedAt = root.TryGetProperty("exportedAt", out var exported)
                && exported.ValueKind == JsonValueKind.String && exported.TryGetDateTimeOffset(out var parsed)
                    ? parsed
                    : null;

            return await PlanAsync(collections, exportedAt, cancellationToken);
        }
    }

    public async Task<ImportResult> ApplyImportAsync(ImportPreview preview, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (!preview.CanApply)
        {
            throw new InvalidOperationException("Cet import contient des problèmes : il ne peut pas être appliqué.");
        }

        int added = 0, updated = 0, skipped = 0;
        foreach (var write in preview.Writes)
        {
            if (!BackupFormat.ImportableCollections.Contains(write.Collection))
            {
                throw new InvalidOperationException($"La collection « {write.Collection} » n'est pas importable.");
            }

            // Le stockage a pu changer depuis l'aperçu : on revérifie à l'instant d'écrire.
            var existing = await store.GetAsync(write.Collection, write.Id, cancellationToken);
            var incoming = UpdatedAtOf(write.Json);
            if (existing is null)
            {
                await store.PutAsync(write.Collection, write.Json, cancellationToken);
                added++;
            }
            else if (incoming > UpdatedAtOf(existing))
            {
                await store.PutAsync(write.Collection, write.Json, cancellationToken);
                updated++;
            }
            else
            {
                skipped++;
            }
        }

        return new ImportResult(added, updated, skipped + preview.Skipped);
    }

    public async Task<BackupStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var current = await LoadSettingsAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var days = current.BackupReminderDays;
        var baseline = current.LastExportAt ?? current.CreatedAt;

        var due = days > 0
            && now >= baseline.AddDays(days)
            && (current.ReminderSnoozedUntil is null || now >= current.ReminderSnoozedUntil)
            && await HasDataAsync(cancellationToken);

        int? sinceExport = current.LastExportAt is { } last ? Math.Max(0, (int)(now - last).TotalDays) : null;
        return new BackupStatus(current.LastExportAt, days, due, sinceExport);
    }

    public async Task SetReminderDaysAsync(int days, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(days, MaxReminderDays);

        var current = await LoadSettingsAsync(cancellationToken);
        current.BackupReminderDays = days;
        await settings.UpdateAsync(current, cancellationToken);
    }

    public async Task SnoozeReminderAsync(CancellationToken cancellationToken = default)
    {
        var current = await LoadSettingsAsync(cancellationToken);
        current.ReminderSnoozedUntil = timeProvider.GetUtcNow().AddDays(SnoozeDays);
        await settings.UpdateAsync(current, cancellationToken);
    }

    private async Task<ImportPreview> PlanAsync(JsonElement collections, DateTimeOffset? exportedAt, CancellationToken cancellationToken)
    {
        var issues = new List<BackupIssue>();
        var counts = new List<CollectionImport>();
        var writes = new List<PlannedWrite>();

        foreach (var property in collections.EnumerateObject())
        {
            if (!BackupFormat.ImportableCollections.Contains(property.Name))
            {
                issues.Add(new BackupIssue(BackupProblem.UnknownCollection, property.Name));
                continue;
            }

            if (property.Value.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new BackupIssue(BackupProblem.InvalidDocument, property.Name));
                continue;
            }

            var invalid = 0;
            var incoming = new Dictionary<string, (string Json, DateTimeOffset UpdatedAt)>(StringComparer.Ordinal);
            foreach (var element in property.Value.EnumerateArray())
            {
                if (!TryReadKey(element, out var id, out var updatedAt))
                {
                    invalid++;
                }
                else if (!incoming.TryGetValue(id, out var seen) || updatedAt > seen.UpdatedAt)
                {
                    // Un même identifiant deux fois dans le fichier : la version la plus récente gagne.
                    incoming[id] = (JsonSerializer.Serialize(element, CompactOptions), updatedAt);
                }
            }

            if (invalid > 0)
            {
                issues.Add(new BackupIssue(BackupProblem.InvalidDocument, $"{property.Name}: {invalid}"));
                continue;
            }

            var local = await LocalUpdatedAtAsync(property.Name, cancellationToken);
            int add = 0, update = 0, skip = 0;
            foreach (var (id, (documentJson, updatedAt)) in incoming.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!local.TryGetValue(id, out var current))
                {
                    add++;
                    writes.Add(new PlannedWrite(property.Name, id, documentJson, IsNew: true));
                }
                else if (updatedAt > current)
                {
                    update++;
                    writes.Add(new PlannedWrite(property.Name, id, documentJson, IsNew: false));
                }
                else
                {
                    skip++;
                }
            }

            counts.Add(new CollectionImport(property.Name, add, update, skip));
        }

        return new ImportPreview(issues, exportedAt, counts, writes);
    }

    private async Task<Dictionary<string, DateTimeOffset>> LocalUpdatedAtAsync(string collection, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var json in await store.ListAsync(collection, cancellationToken))
        {
            using var document = JsonDocument.Parse(json);
            result[document.RootElement.GetProperty("id").GetString()!] = document.RootElement.GetProperty("updatedAt").GetDateTimeOffset();
        }

        return result;
    }

    private async Task<bool> HasDataAsync(CancellationToken cancellationToken)
    {
        foreach (var collection in BackupFormat.BackedUpCollections)
        {
            if ((await store.ListAsync(collection, cancellationToken)).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<AppSettings> LoadSettingsAsync(CancellationToken cancellationToken)
    {
        var existing = await settings.GetAsync(AppSettings.SingletonId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        try
        {
            var created = new AppSettings();
            await settings.AddAsync(created, cancellationToken);
            return created;
        }
        catch (InvalidOperationException)
        {
            // Créé entre-temps par un autre appel.
            return await settings.GetAsync(AppSettings.SingletonId, cancellationToken)
                ?? throw new InvalidOperationException("Réglages locaux illisibles.");
        }
    }

    /// <summary>L'identifiant doit être un GUID écrit en minuscules, forme que le stockage utilise comme clé.</summary>
    private static bool TryReadKey(JsonElement element, out string id, out DateTimeOffset updatedAt)
    {
        id = string.Empty;
        updatedAt = default;
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String
            || !element.TryGetProperty("updatedAt", out var updatedElement) || updatedElement.ValueKind != JsonValueKind.String
            || !updatedElement.TryGetDateTimeOffset(out updatedAt))
        {
            return false;
        }

        var text = idElement.GetString();
        if (!Guid.TryParse(text, out var guid) || text != guid.ToString())
        {
            return false;
        }

        id = text;
        return true;
    }

    private static DateTimeOffset UpdatedAtOf(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("updatedAt").GetDateTimeOffset();
    }

    private static bool IsString(JsonElement root, string name, string expected) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() == expected;

    private static bool TryGetInt(JsonElement root, string name, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    private static ImportPreview Rejected(BackupProblem problem, string? detail = null) =>
        new([new BackupIssue(problem, detail)], null, [], []);
}
