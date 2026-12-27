using System.Text.Json;
using AutoFixture;
using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Client.Core.Tests;

public class DocumentRepositoryTests
{
    public sealed class Sample : Entity
    {
        public string Label { get; set; } = string.Empty;

        public decimal Amount { get; set; }
    }

    /// <summary>Stockage de documents en mémoire, qui garde les JSON tels quels comme le ferait IndexedDB.</summary>
    private sealed class FakeDocumentStore : IDocumentStore
    {
        public Dictionary<string, Dictionary<string, string>> Collections { get; } = [];

        public Task<string?> GetAsync(string collection, string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(Documents(collection).GetValueOrDefault(key));

        public Task<IReadOnlyList<string>> ListAsync(string collection, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(Documents(collection).Values.ToList());

        public Task<bool> AddAsync(string collection, string json, CancellationToken cancellationToken = default)
        {
            var key = KeyOf(json);
            return Task.FromResult(Documents(collection).TryAdd(key, json));
        }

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

        private static string KeyOf(string json) => JsonDocument.Parse(json).RootElement.GetProperty("id").GetString()!;
    }

    private sealed class ControlledTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public void Advance(TimeSpan duration) => _now += duration;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private const string Collection = "samples";

    private readonly Fixture _fixture = new();
    private readonly DateTimeOffset _start = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private Sample NewSample() => new() { Label = _fixture.Create<string>(), Amount = 12.34m };

    private (DocumentRepository<Sample> Repository, FakeDocumentStore Store, ControlledTimeProvider Clock) CreateSut()
    {
        var store = new FakeDocumentStore();
        var clock = new ControlledTimeProvider(_start);
        return (new DocumentRepository<Sample>(store, Collection, clock), store, clock);
    }

    [Fact]
    public async Task AddAsync_sets_creation_and_modification_dates_to_now()
    {
        // Arrange
        var (repository, _, _) = CreateSut();
        var sample = NewSample();

        // Act
        await repository.AddAsync(sample);

        // Assert
        sample.CreatedAt.Should().Be(_start);
        sample.UpdatedAt.Should().Be(_start);
        sample.DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task AddAsync_stores_the_document_under_its_id_in_the_collection()
    {
        // Arrange
        var (repository, store, _) = CreateSut();
        var sample = NewSample();

        // Act
        await repository.AddAsync(sample);

        // Assert
        store.Documents(Collection).Should().ContainKey(sample.Id.ToString());
    }

    [Fact]
    public async Task AddAsync_writes_property_names_in_camel_case()
    {
        // Arrange
        var (repository, store, _) = CreateSut();
        var sample = NewSample();

        // Act
        await repository.AddAsync(sample);

        // Assert
        var root = JsonDocument.Parse(store.Documents(Collection)[sample.Id.ToString()]).RootElement;
        root.EnumerateObject().Select(property => property.Name)
            .Should().Contain(new[] { "id", "createdAt", "updatedAt", "deletedAt", "label", "amount" });
    }

    [Fact]
    public async Task AddAsync_with_an_existing_id_throws_and_keeps_the_stored_document()
    {
        // Arrange
        var (repository, store, _) = CreateSut();
        var original = NewSample();
        await repository.AddAsync(original);
        var stored = store.Documents(Collection)[original.Id.ToString()];
        var duplicate = new Sample { Id = original.Id, Label = _fixture.Create<string>() };

        // Act
        var act = () => repository.AddAsync(duplicate);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        store.Documents(Collection)[original.Id.ToString()].Should().Be(stored);
    }

    [Fact]
    public async Task GetAsync_returns_a_copy_with_the_stored_values()
    {
        // Arrange
        var (repository, _, _) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);

        // Act
        var loaded = await repository.GetAsync(sample.Id);

        // Assert
        loaded.Should().NotBeNull();
        loaded.Should().NotBeSameAs(sample);
        loaded.Should().BeEquivalentTo(sample);
    }

    [Fact]
    public async Task GetAsync_returns_null_for_an_unknown_id()
    {
        // Arrange
        var (repository, _, _) = CreateSut();

        // Act
        var loaded = await repository.GetAsync(Guid.CreateVersion7());

        // Assert
        loaded.Should().BeNull();
    }

    [Fact]
    public async Task Data_written_by_one_repository_is_read_by_a_new_one_on_the_same_store()
    {
        // Arrange
        var (first, store, clock) = CreateSut();
        var sample = NewSample();
        await first.AddAsync(sample);
        var second = new DocumentRepository<Sample>(store, Collection, clock);

        // Act
        var loaded = await second.GetAsync(sample.Id);

        // Assert
        loaded.Should().BeEquivalentTo(sample);
    }

    [Fact]
    public async Task ListAsync_returns_active_entities_only()
    {
        // Arrange
        var (repository, _, _) = CreateSut();
        var kept = NewSample();
        var removed = NewSample();
        await repository.AddAsync(kept);
        await repository.AddAsync(removed);
        await repository.DeleteAsync(removed.Id);

        // Act
        var list = await repository.ListAsync();

        // Assert
        list.Select(item => item.Id).Should().BeEquivalentTo(new[] { kept.Id });
    }

    [Fact]
    public async Task UpdateAsync_keeps_the_creation_date_and_refreshes_the_modification_date()
    {
        // Arrange
        var (repository, _, clock) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);
        clock.Advance(TimeSpan.FromHours(2));
        var edited = new Sample { Id = sample.Id, Label = _fixture.Create<string>() };

        // Act
        await repository.UpdateAsync(edited);

        // Assert
        var loaded = await repository.GetAsync(sample.Id);
        loaded!.Label.Should().Be(edited.Label);
        loaded.CreatedAt.Should().Be(_start);
        loaded.UpdatedAt.Should().Be(_start.AddHours(2));
    }

    [Fact]
    public async Task UpdateAsync_throws_for_an_unknown_entity()
    {
        // Arrange
        var (repository, _, _) = CreateSut();

        // Act
        var act = () => repository.UpdateAsync(NewSample());

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task UpdateAsync_throws_for_a_deleted_entity()
    {
        // Arrange
        var (repository, _, _) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);
        await repository.DeleteAsync(sample.Id);

        // Act
        var act = () => repository.UpdateAsync(sample);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task DeleteAsync_hides_the_entity_from_reads()
    {
        // Arrange
        var (repository, _, _) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);

        // Act
        await repository.DeleteAsync(sample.Id);

        // Assert
        (await repository.GetAsync(sample.Id)).Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_keeps_the_document_with_a_deletion_date_for_later_synchronisation()
    {
        // Arrange
        var (repository, store, clock) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);
        clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        await repository.DeleteAsync(sample.Id);

        // Assert
        var stored = JsonSerializer.Deserialize<Sample>(store.Documents(Collection)[sample.Id.ToString()], StorageJson.Options);
        stored!.DeletedAt.Should().Be(_start.AddMinutes(5));
        stored.UpdatedAt.Should().Be(_start.AddMinutes(5));
    }

    [Fact]
    public async Task DeleteAsync_ignores_an_unknown_id()
    {
        // Arrange
        var (repository, store, _) = CreateSut();

        // Act
        await repository.DeleteAsync(Guid.CreateVersion7());

        // Assert
        store.Documents(Collection).Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAsync_twice_keeps_the_first_deletion_date()
    {
        // Arrange
        var (repository, store, clock) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);
        await repository.DeleteAsync(sample.Id);
        clock.Advance(TimeSpan.FromDays(1));

        // Act
        await repository.DeleteAsync(sample.Id);

        // Assert
        var stored = JsonSerializer.Deserialize<Sample>(store.Documents(Collection)[sample.Id.ToString()], StorageJson.Options);
        stored!.DeletedAt.Should().Be(_start);
    }

    [Fact]
    public async Task A_receipt_survives_a_round_trip_with_its_payments()
    {
        // Arrange
        var store = new FakeDocumentStore();
        var clock = new ControlledTimeProvider(_start);
        var repository = new DocumentRepository<Receipt>(store, "receipts", clock);
        var receipt = new Receipt
        {
            StoreName = "Carrefour",
            PurchasedAt = _start.AddHours(-2),
            TotalCents = 2500,
            Payments = [new Payment(PaymentMethod.Card, 1500), new Payment(PaymentMethod.MealVoucher, 1000)],
        };
        await repository.AddAsync(receipt);

        // Act
        var loaded = await repository.GetAsync(receipt.Id);

        // Assert
        loaded.Should().BeEquivalentTo(receipt);
    }

    [Fact]
    public async Task Enumerations_are_stored_as_text_so_that_reordering_them_never_corrupts_data()
    {
        // Arrange
        var store = new FakeDocumentStore();
        var repository = new DocumentRepository<Receipt>(store, "receipts", new ControlledTimeProvider(_start));
        var receipt = new Receipt
        {
            StoreName = "Lidl",
            PurchasedAt = _start,
            TotalCents = 100,
            Payments = [new Payment(PaymentMethod.MealVoucher, 100)],
        };

        // Act
        await repository.AddAsync(receipt);

        // Assert
        var json = JsonDocument.Parse(store.Documents("receipts")[receipt.Id.ToString()]).RootElement;
        json.GetProperty("source").GetString().Should().Be("manual");
        json.GetProperty("payments")[0].GetProperty("method").GetString().Should().Be("mealVoucher");
    }

    [Fact]
    public async Task RestoreAsync_makes_a_deleted_entity_readable_again_and_clears_the_stored_deletion_date()
    {
        // Arrange
        var (repository, store, clock) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);
        await repository.DeleteAsync(sample.Id);
        clock.Advance(TimeSpan.FromMinutes(3));

        // Act
        await repository.RestoreAsync(sample.Id);

        // Assert
        (await repository.GetAsync(sample.Id)).Should().NotBeNull();
        var stored = JsonSerializer.Deserialize<Sample>(store.Documents(Collection)[sample.Id.ToString()], StorageJson.Options);
        stored!.DeletedAt.Should().BeNull();
        stored.UpdatedAt.Should().Be(_start.AddMinutes(3));
    }

    [Fact]
    public async Task RestoreAsync_ignores_an_active_or_unknown_entity()
    {
        // Arrange
        var (repository, store, _) = CreateSut();
        var sample = NewSample();
        await repository.AddAsync(sample);
        var before = store.Documents(Collection)[sample.Id.ToString()];

        // Act
        await repository.RestoreAsync(sample.Id);
        await repository.RestoreAsync(Guid.CreateVersion7());

        // Assert
        store.Documents(Collection).Should().HaveCount(1);
        store.Documents(Collection)[sample.Id.ToString()].Should().Be(before);
    }

    [Fact]
    public async Task A_receipt_with_items_survives_a_round_trip()
    {
        // Arrange
        var store = new FakeDocumentStore();
        var repository = new DocumentRepository<Receipt>(store, "receipts", new ControlledTimeProvider(_start));
        var receipt = new Receipt
        {
            StoreName = "Boulanger",
            PurchasedAt = _start,
            TotalCents = 8990,
            Items = [new ReceiptItem("Aspirateur", 1, 9990, 1000, false, 90, true), new ReceiptItem("Pain", 0.5m, 260, MealVoucherEligible: true)],
        };
        await repository.AddAsync(receipt);

        // Act
        var loaded = await repository.GetAsync(receipt.Id);

        // Assert
        loaded!.Items.Should().Equal(receipt.Items);
    }

    [Fact]
    public async Task A_receipt_stored_before_items_existed_loads_with_no_items()
    {
        // Arrange
        var store = new FakeDocumentStore();
        var repository = new DocumentRepository<Receipt>(store, "receipts", new ControlledTimeProvider(_start));
        var id = Guid.CreateVersion7();
        const string legacy = "{\"id\":\"{ID}\",\"createdAt\":\"2026-12-01T10:00:00+00:00\",\"updatedAt\":\"2026-12-01T10:00:00+00:00\",\"deletedAt\":null,"
            + "\"storeName\":\"Lidl\",\"purchasedAt\":\"2026-12-01T09:00:00+00:00\",\"totalCents\":1500,\"source\":\"manual\",\"payments\":[]}";
        await store.PutAsync("receipts", legacy.Replace("{ID}", id.ToString()));

        // Act
        var loaded = await repository.GetAsync(id);

        // Assert
        loaded!.Items.Should().BeEmpty();
        loaded.StoreName.Should().Be("Lidl");
    }

    [Fact]
    public async Task The_computed_line_total_is_not_stored()
    {
        // Arrange
        var store = new FakeDocumentStore();
        var repository = new DocumentRepository<Receipt>(store, "receipts", new ControlledTimeProvider(_start));
        var receipt = new Receipt { StoreName = "Lidl", PurchasedAt = _start, TotalCents = 500, Items = [new ReceiptItem("Pain", 2, 250)] };

        // Act
        await repository.AddAsync(receipt);

        // Assert
        store.Documents("receipts")[receipt.Id.ToString()].Should().NotContain("lineTotalCents");
    }
}
