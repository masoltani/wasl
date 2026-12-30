using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class PurchaseServiceOriginalsTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));

    private sealed class FakeOriginals : IReceiptOriginals
    {
        public List<string> Calls { get; } = [];

        public Task<IReadOnlyList<StoredOriginal>> AttachAsync(Guid receiptId, IReadOnlyList<OriginalFile> files, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OriginalContent?> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task MarkDeletedAsync(Receipt receipt, CancellationToken cancellationToken = default)
        {
            Calls.Add($"deleted:{receipt.Originals.Count}");
            return Task.CompletedTask;
        }

        public Task RestoreAsync(Receipt receipt, CancellationToken cancellationToken = default)
        {
            Calls.Add($"restored:{receipt.Originals.Count}");
            return Task.CompletedTask;
        }

        public Task<int> PurgeDeletedAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OriginalsUsage> GetUsageAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static async Task<(PurchaseService Service, InMemoryRepository<Receipt> Repository, FakeOriginals Originals, Receipt Receipt)> CreateAsync(bool withOriginal)
    {
        var repository = new InMemoryRepository<Receipt>(Clock);
        var originals = new FakeOriginals();
        var receipt = new Receipt { StoreName = "Carrefour", PurchasedAt = Clock.GetUtcNow(), TotalCents = 1000 };
        if (withOriginal)
        {
            receipt.Originals.Add(new StoredOriginal(Guid.NewGuid(), "ticket.jpg", "image/jpeg", 3));
        }

        await repository.AddAsync(receipt);
        return (new PurchaseService(repository, Clock, originals), repository, originals, receipt);
    }

    [Fact]
    public async Task DeleteAsync_also_marks_the_originals_as_deleted()
    {
        // Arrange
        var (service, repository, originals, receipt) = await CreateAsync(withOriginal: true);

        // Act
        await service.DeleteAsync(receipt.Id);

        // Assert
        (await repository.GetAsync(receipt.Id)).Should().BeNull();
        originals.Calls.Should().Equal("deleted:1");
    }

    [Fact]
    public async Task DeleteAsync_does_not_touch_originals_when_the_receipt_has_none()
    {
        // Arrange
        var (service, _, originals, receipt) = await CreateAsync(withOriginal: false);

        // Act
        await service.DeleteAsync(receipt.Id);

        // Assert
        originals.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_brings_the_originals_back_with_the_receipt()
    {
        // Arrange
        var (service, repository, originals, receipt) = await CreateAsync(withOriginal: true);
        await service.DeleteAsync(receipt.Id);

        // Act
        await service.RestoreAsync(receipt.Id);

        // Assert
        (await repository.GetAsync(receipt.Id)).Should().NotBeNull();
        originals.Calls.Should().Equal("deleted:1", "restored:1");
    }

    [Fact]
    public async Task DeleteAsync_works_without_any_originals_service()
    {
        // Arrange
        var repository = new InMemoryRepository<Receipt>(Clock);
        var receipt = new Receipt { StoreName = "Carrefour", PurchasedAt = Clock.GetUtcNow(), TotalCents = 1000 };
        await repository.AddAsync(receipt);
        var service = new PurchaseService(repository, Clock);

        // Act
        await service.DeleteAsync(receipt.Id);

        // Assert
        (await repository.GetAsync(receipt.Id)).Should().BeNull();
    }
}
