using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Wasl.Application;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Client.Core.Tests;

public class BackupServiceTests
{
    private const string IdA = "01930000-0000-7000-8000-00000000000a";
    private const string IdB = "01930000-0000-7000-8000-00000000000b";
    private const string IdC = "01930000-0000-7000-8000-00000000000c";

    private static readonly DateTimeOffset Start = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private sealed record Sut(BackupService Service, InMemoryDocumentStore Store, TestClock Clock);

    private static Sut CreateSut(InMemoryDocumentStore? store = null, DateTimeOffset? now = null)
    {
        store ??= new InMemoryDocumentStore();
        var clock = new TestClock(now ?? Start);
        var settings = new DocumentRepository<AppSettings>(store, "settings", clock);
        return new Sut(new BackupService(store, settings, clock), store, clock);
    }

    private static string Doc(string id, DateTimeOffset updatedAt, string store = "Carrefour", bool deleted = false)
    {
        var deletedAt = deleted ? $"\"{updatedAt:O}\"" : "null";
        return $$"""{"id":"{{id}}","createdAt":"2026-12-01T08:00:00+00:00","updatedAt":"{{updatedAt:O}}","deletedAt":{{deletedAt}},"storeName":"{{store}}"}""";
    }

    private static string BackupFile(string[] receipts, int formatVersion = 1, int? schemaVersion = null, string format = "wasl-backup", string extraCollections = "") =>
        "{\"format\":\"" + format + "\",\"formatVersion\":" + formatVersion
        + ",\"schemaVersion\":" + (schemaVersion ?? SchemaMigrations.CurrentVersion)
        + ",\"exportedAt\":\"2026-12-06T10:00:00+00:00\",\"collections\":{\"receipts\":[" + string.Join(",", receipts) + "]" + extraCollections + "}}";

    private static async Task Put(Sut sut, string json) => await sut.Store.PutAsync("receipts", json);

    private static string StoreNameOf(Sut sut, string id) =>
        JsonDocument.Parse(sut.Store.Documents("receipts")[id]).RootElement.GetProperty("storeName").GetString()!;

    // ---- Export ----

    [Fact]
    public async Task ExportAsync_names_the_file_after_the_local_date()
    {
        // Arrange
        var sut = CreateSut(now: new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));

        // Act
        var file = await sut.Service.ExportAsync();

        // Assert
        file.Name.Should().Be("wasl-sauvegarde-2027-01-01.json");
        file.MimeType.Should().Be("application/json");
    }

    [Fact]
    public async Task ExportAsync_writes_a_versioned_header_and_every_receipt()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));

        // Act
        var file = await sut.Service.ExportAsync();

        // Assert
        using var parsed = JsonDocument.Parse(file.Content);
        var root = parsed.RootElement;
        root.GetProperty("format").GetString().Should().Be("wasl-backup");
        root.GetProperty("formatVersion").GetInt32().Should().Be(BackupFormat.Version);
        root.GetProperty("schemaVersion").GetInt32().Should().Be(SchemaMigrations.CurrentVersion);
        root.GetProperty("exportedAt").GetDateTimeOffset().Should().Be(Start);
        root.GetProperty("collections").GetProperty("receipts").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ExportAsync_keeps_deleted_receipts_so_that_deletions_travel()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start, deleted: true));

        // Act
        var file = await sut.Service.ExportAsync();

        // Assert
        using var parsed = JsonDocument.Parse(file.Content);
        var receipt = parsed.RootElement.GetProperty("collections").GetProperty("receipts")[0];
        receipt.GetProperty("deletedAt").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task ExportAsync_sorts_receipts_by_id_and_leaves_local_settings_out()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdB, Start));
        await Put(sut, Doc(IdA, Start));
        await sut.Service.SetReminderDaysAsync(10);

        // Act
        var file = await sut.Service.ExportAsync();

        // Assert
        using var parsed = JsonDocument.Parse(file.Content);
        var collections = parsed.RootElement.GetProperty("collections");
        collections.EnumerateObject().Select(p => p.Name).Should().Equal("receipts", "products");
        collections.GetProperty("receipts").EnumerateArray().Select(r => r.GetProperty("id").GetString()).Should().Equal(IdA, IdB);
    }

    [Fact]
    public async Task ExportAsync_does_not_touch_the_stored_data_nor_the_last_export_date()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));

        // Act
        await sut.Service.ExportAsync();

        // Assert
        (await sut.Service.GetStatusAsync()).LastExportAt.Should().BeNull();
    }

    // ---- Aperçu : fichiers refusés ----

    [Fact]
    public async Task PreviewImportAsync_rejects_text_that_is_not_json()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var preview = await sut.Service.PreviewImportAsync("ceci n'est pas du json");

        // Assert
        preview.CanApply.Should().BeFalse();
        preview.Issues.Should().ContainSingle().Which.Problem.Should().Be(BackupProblem.NotJson);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"format":"autre-chose","formatVersion":1,"schemaVersion":1,"collections":{}}""")]
    [InlineData("""{"format":"wasl-backup","schemaVersion":1,"collections":{}}""")]
    [InlineData("""{"format":"wasl-backup","formatVersion":1,"schemaVersion":1}""")]
    public async Task PreviewImportAsync_rejects_valid_json_that_is_not_a_wasl_backup(string json)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var preview = await sut.Service.PreviewImportAsync(json);

        // Assert
        preview.Issues.Should().ContainSingle().Which.Problem.Should().Be(BackupProblem.NotAWaslBackup);
    }

    [Fact]
    public async Task PreviewImportAsync_reports_a_file_format_newer_than_this_app()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var preview = await sut.Service.PreviewImportAsync(BackupFile([], formatVersion: BackupFormat.Version + 1));

        // Assert
        var issue = preview.Issues.Should().ContainSingle().Subject;
        issue.Problem.Should().Be(BackupProblem.FormatTooNew);
        issue.Detail.Should().Be((BackupFormat.Version + 1).ToString());
    }

    [Fact]
    public async Task PreviewImportAsync_reports_data_from_a_newer_schema()
    {
        // Arrange
        var sut = CreateSut();
        var newer = SchemaMigrations.CurrentVersion + 1;

        // Act
        var preview = await sut.Service.PreviewImportAsync(BackupFile([Doc(IdA, Start)], schemaVersion: newer));

        // Assert
        var issue = preview.Issues.Should().ContainSingle().Subject;
        issue.Problem.Should().Be(BackupProblem.SchemaTooNew);
        issue.Detail.Should().Be(newer.ToString());
        preview.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("inconnue")]
    public async Task PreviewImportAsync_refuses_collections_it_does_not_import(string collection)
    {
        // Arrange
        var sut = CreateSut();
        var file = BackupFile([], extraCollections: $$""","{{collection}}":[{"id":"{{IdA}}","updatedAt":"2026-12-01T08:00:00+00:00"}]""");

        // Act
        var preview = await sut.Service.PreviewImportAsync(file);

        // Assert
        preview.CanApply.Should().BeFalse();
        preview.Issues.Should().ContainSingle().Which.Should().Be(new BackupIssue(BackupProblem.UnknownCollection, collection));
    }

    [Theory]
    [InlineData("""{"updatedAt":"2026-12-01T08:00:00+00:00"}""")]
    [InlineData("""{"id":"pas-un-guid","updatedAt":"2026-12-01T08:00:00+00:00"}""")]
    [InlineData("""{"id":"01930000-0000-7000-8000-00000000000A","updatedAt":"2026-12-01T08:00:00+00:00"}""")]
    [InlineData("""{"id":"01930000-0000-7000-8000-00000000000a"}""")]
    [InlineData("""{"id":"01930000-0000-7000-8000-00000000000a","updatedAt":"hier"}""")]
    [InlineData("42")]
    public async Task PreviewImportAsync_refuses_the_whole_file_when_a_document_is_unusable(string badDocument)
    {
        // Arrange
        var sut = CreateSut();
        var file = BackupFile([Doc(IdB, Start), badDocument]);

        // Act
        var preview = await sut.Service.PreviewImportAsync(file);

        // Assert
        preview.CanApply.Should().BeFalse();
        preview.Issues.Should().ContainSingle().Which.Should().Be(new BackupIssue(BackupProblem.InvalidDocument, "receipts: 1"));
    }

    // ---- Aperçu : fusion ----

    [Fact]
    public async Task PreviewImportAsync_counts_without_writing_anything()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start, "Local ancien"));
        await Put(sut, Doc(IdB, Start.AddDays(1), "Local récent"));
        var before = sut.Store.Documents("receipts").ToDictionary(p => p.Key, p => p.Value);
        var file = BackupFile([
            Doc(IdA, Start.AddDays(1), "Fichier récent"),
            Doc(IdB, Start, "Fichier ancien"),
            Doc(IdC, Start, "Nouveau")]);

        // Act
        var preview = await sut.Service.PreviewImportAsync(file);

        // Assert
        preview.CanApply.Should().BeTrue();
        preview.Collections.Should().Equal(new CollectionImport("receipts", ToAdd: 1, ToUpdate: 1, Skipped: 1));
        preview.ToAdd.Should().Be(1);
        preview.ToUpdate.Should().Be(1);
        preview.Skipped.Should().Be(1);
        preview.ExportedAt.Should().Be(new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero));
        preview.Writes.Where(w => w.IsNew).Select(w => w.Id).Should().Equal(IdC);
        preview.Writes.Where(w => !w.IsNew).Select(w => w.Id).Should().Equal(IdA);
        sut.Store.Documents("receipts").Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task PreviewImportAsync_skips_a_document_with_the_same_modification_date()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start, "Ici"));

        // Act
        var preview = await sut.Service.PreviewImportAsync(BackupFile([Doc(IdA, Start, "Là")]));

        // Assert
        preview.Writes.Should().BeEmpty();
        preview.Skipped.Should().Be(1);
    }

    [Fact]
    public async Task PreviewImportAsync_keeps_the_most_recent_copy_when_the_file_repeats_an_id()
    {
        // Arrange
        var sut = CreateSut();
        var file = BackupFile([Doc(IdA, Start.AddDays(2), "Récent"), Doc(IdA, Start, "Ancien")]);

        // Act
        var preview = await sut.Service.PreviewImportAsync(file);

        // Assert
        var write = preview.Writes.Should().ContainSingle().Subject;
        write.Json.Should().Contain("Récent");
    }

    [Fact]
    public async Task PreviewImportAsync_accepts_an_empty_backup()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var preview = await sut.Service.PreviewImportAsync(BackupFile([]));

        // Assert
        preview.CanApply.Should().BeTrue();
        preview.Writes.Should().BeEmpty();
    }

    // ---- Application de l'import ----

    [Fact]
    public async Task ApplyImportAsync_refuses_a_preview_with_issues()
    {
        // Arrange
        var sut = CreateSut();
        var preview = await sut.Service.PreviewImportAsync("pas du json");

        // Act
        var act = () => sut.Service.ApplyImportAsync(preview);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ApplyImportAsync_adds_new_and_replaces_older_documents_and_keeps_newer_ones()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start, "Local ancien"));
        await Put(sut, Doc(IdB, Start.AddDays(1), "Local récent"));
        var preview = await sut.Service.PreviewImportAsync(BackupFile([
            Doc(IdA, Start.AddDays(1), "Fichier récent"),
            Doc(IdB, Start, "Fichier ancien"),
            Doc(IdC, Start, "Nouveau")]));

        // Act
        var result = await sut.Service.ApplyImportAsync(preview);

        // Assert
        result.Should().Be(new ImportResult(Added: 1, Updated: 1, Skipped: 1));
        StoreNameOf(sut, IdA).Should().Be("Fichier récent");
        StoreNameOf(sut, IdB).Should().Be("Local récent");
        StoreNameOf(sut, IdC).Should().Be("Nouveau");
    }

    [Fact]
    public async Task ApplyImportAsync_never_deletes_what_the_file_does_not_contain()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start, "Seulement ici"));
        var preview = await sut.Service.PreviewImportAsync(BackupFile([Doc(IdB, Start)]));

        // Act
        await sut.Service.ApplyImportAsync(preview);

        // Assert
        sut.Store.Documents("receipts").Keys.Should().BeEquivalentTo([IdA, IdB]);
    }

    [Fact]
    public async Task ApplyImportAsync_is_idempotent()
    {
        // Arrange
        var sut = CreateSut();
        var preview = await sut.Service.PreviewImportAsync(BackupFile([Doc(IdA, Start), Doc(IdB, Start)]));
        await sut.Service.ApplyImportAsync(preview);

        // Act
        var second = await sut.Service.ApplyImportAsync(preview);

        // Assert
        second.Added.Should().Be(0);
        second.Updated.Should().Be(0);
        sut.Store.Documents("receipts").Should().HaveCount(2);
    }

    [Fact]
    public async Task ApplyImportAsync_rechecks_each_document_when_it_writes()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start, "Ancien"));
        var preview = await sut.Service.PreviewImportAsync(BackupFile([Doc(IdA, Start.AddDays(1), "Fichier")]));
        await Put(sut, Doc(IdA, Start.AddDays(2), "Modifié entre-temps"));

        // Act
        var result = await sut.Service.ApplyImportAsync(preview);

        // Assert
        result.Updated.Should().Be(0);
        result.Skipped.Should().Be(1);
        StoreNameOf(sut, IdA).Should().Be("Modifié entre-temps");
    }

    [Fact]
    public async Task ApplyImportAsync_propagates_a_deletion_made_after_the_local_version()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        var preview = await sut.Service.PreviewImportAsync(BackupFile([Doc(IdA, Start.AddDays(1), deleted: true)]));

        // Act
        await sut.Service.ApplyImportAsync(preview);

        // Assert
        sut.Store.Documents("receipts")[IdA].Should().Contain("\"deletedAt\":\"2026-12-08");
    }

    [Fact]
    public async Task ApplyImportAsync_refuses_to_write_outside_the_backed_up_collections()
    {
        // Arrange
        var sut = CreateSut();
        var forged = new ImportPreview([], null, [], [new PlannedWrite("settings", IdA, Doc(IdA, Start), IsNew: true)]);

        // Act
        var act = () => sut.Service.ApplyImportAsync(forged);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        sut.Store.Documents("settings").Should().BeEmpty();
    }

    [Fact]
    public async Task Export_then_import_on_another_device_restores_the_same_documents()
    {
        // Arrange
        var source = CreateSut();
        await Put(source, Doc(IdA, Start, "Carrefour"));
        await Put(source, Doc(IdB, Start.AddHours(1), "Intermarché", deleted: true));
        var target = CreateSut();

        // Act
        var file = await source.Service.ExportAsync();
        var preview = await target.Service.PreviewImportAsync(file.Content);
        await target.Service.ApplyImportAsync(preview);

        // Assert
        target.Store.Documents("receipts").Keys.Should().BeEquivalentTo(source.Store.Documents("receipts").Keys);
        foreach (var id in new[] { IdA, IdB })
        {
            JsonNode.DeepEquals(JsonNode.Parse(target.Store.Documents("receipts")[id]), JsonNode.Parse(source.Store.Documents("receipts")[id]))
                .Should().BeTrue();
        }
    }

    // ---- Rappel ----

    [Fact]
    public async Task GetStatusAsync_does_not_remind_when_there_is_nothing_to_save()
    {
        // Arrange
        var sut = CreateSut();
        await sut.Service.GetStatusAsync();
        sut.Clock.Advance(TimeSpan.FromDays(400));

        // Act
        var status = await sut.Service.GetStatusAsync();

        // Assert
        status.ReminderDue.Should().BeFalse();
    }

    [Fact]
    public async Task GetStatusAsync_reminds_once_the_delay_has_passed_since_first_use_without_any_export()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Service.GetStatusAsync();

        // Act
        sut.Clock.Advance(TimeSpan.FromDays(29));
        var before = await sut.Service.GetStatusAsync();
        sut.Clock.Advance(TimeSpan.FromDays(1));
        var after = await sut.Service.GetStatusAsync();

        // Assert
        before.ReminderDue.Should().BeFalse();
        after.ReminderDue.Should().BeTrue();
        after.DaysSinceExport.Should().BeNull();
        after.LastExportAt.Should().BeNull();
        after.ReminderDays.Should().Be(30);
    }

    [Fact]
    public async Task MarkExportedAsync_dates_the_export_and_stops_the_reminder_until_the_delay_passes_again()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Service.GetStatusAsync();
        sut.Clock.Advance(TimeSpan.FromDays(40));

        // Act
        await sut.Service.MarkExportedAsync();
        var justAfter = await sut.Service.GetStatusAsync();
        sut.Clock.Advance(TimeSpan.FromDays(31));
        var later = await sut.Service.GetStatusAsync();

        // Assert
        justAfter.ReminderDue.Should().BeFalse();
        justAfter.DaysSinceExport.Should().Be(0);
        justAfter.LastExportAt.Should().Be(Start.AddDays(40));
        later.ReminderDue.Should().BeTrue();
        later.DaysSinceExport.Should().Be(31);
    }

    [Fact]
    public async Task SetReminderDaysAsync_zero_turns_the_reminder_off()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Service.SetReminderDaysAsync(0);
        sut.Clock.Advance(TimeSpan.FromDays(1000));

        // Act
        var status = await sut.Service.GetStatusAsync();

        // Assert
        status.ReminderDays.Should().Be(0);
        status.ReminderDue.Should().BeFalse();
    }

    [Fact]
    public async Task SetReminderDaysAsync_changes_the_delay()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Service.SetReminderDaysAsync(7);

        // Act
        sut.Clock.Advance(TimeSpan.FromDays(7));
        var status = await sut.Service.GetStatusAsync();

        // Assert
        status.ReminderDays.Should().Be(7);
        status.ReminderDue.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(366)]
    public async Task SetReminderDaysAsync_rejects_a_delay_out_of_range(int days)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Service.SetReminderDaysAsync(days);

        // Assert
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task SnoozeReminderAsync_hides_the_reminder_for_a_week()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Service.GetStatusAsync();
        sut.Clock.Advance(TimeSpan.FromDays(30));
        await sut.Service.SnoozeReminderAsync();

        // Act
        var snoozed = await sut.Service.GetStatusAsync();
        sut.Clock.Advance(TimeSpan.FromDays(BackupService.SnoozeDays));
        var afterSnooze = await sut.Service.GetStatusAsync();

        // Assert
        snoozed.ReminderDue.Should().BeFalse();
        afterSnooze.ReminderDue.Should().BeTrue();
    }

    [Fact]
    public async Task Settings_are_kept_in_their_own_collection_with_the_fixed_id()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.Service.SetReminderDaysAsync(14);

        // Assert
        sut.Store.Documents("settings").Keys.Should().Equal(AppSettings.SingletonId.ToString());
    }

    // ---- Originaux (US-019) ----

    private static string OriginalDoc(string id) =>
        $$"""{"id":"{{id}}","createdAt":"2026-12-01T08:00:00+00:00","updatedAt":"2026-12-01T08:00:00+00:00","deletedAt":null,"receiptId":"{{IdA}}","name":"ticket.jpg","mimeType":"image/jpeg","sizeBytes":3,"data":"QUJD"}""";

    [Fact]
    public async Task ExportAsync_leaves_the_originals_out_by_default()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Store.PutAsync("receiptOriginals", OriginalDoc(IdB));

        // Act
        var file = await sut.Service.ExportAsync();

        // Assert
        var collections = JsonNode.Parse(file.Content)!["collections"]!.AsObject();
        collections.ContainsKey("receipts").Should().BeTrue();
        collections.ContainsKey("receiptOriginals").Should().BeFalse();
    }

    [Fact]
    public async Task ExportAsync_includes_the_originals_when_asked()
    {
        // Arrange
        var sut = CreateSut();
        await Put(sut, Doc(IdA, Start));
        await sut.Store.PutAsync("receiptOriginals", OriginalDoc(IdB));

        // Act
        var file = await sut.Service.ExportAsync(true);

        // Assert
        var originals = JsonNode.Parse(file.Content)!["collections"]!["receiptOriginals"]!.AsArray();
        originals.Should().ContainSingle();
        originals[0]!["data"]!.GetValue<string>().Should().Be("QUJD");
    }

    [Fact]
    public async Task Originals_in_a_backup_are_restored_on_import()
    {
        // Arrange
        var source = CreateSut();
        await Put(source, Doc(IdA, Start));
        await source.Store.PutAsync("receiptOriginals", OriginalDoc(IdB));
        var file = await source.Service.ExportAsync(true);
        var target = CreateSut();

        // Act
        var preview = await target.Service.PreviewImportAsync(file.Content);
        await target.Service.ApplyImportAsync(preview);

        // Assert
        preview.CanApply.Should().BeTrue();
        target.Store.Documents("receiptOriginals").Should().ContainKey(IdB);
        target.Store.Documents("receipts").Should().ContainKey(IdA);
    }
}
