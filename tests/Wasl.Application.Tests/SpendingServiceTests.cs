using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class SpendingServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static (SpendingService Service, InMemoryRepository<Receipt> Repository) CreateSut()
    {
        var clock = new FixedClock(Now);
        var repository = new InMemoryRepository<Receipt>(clock);
        return (new SpendingService(repository, clock), repository);
    }

    private static Task Add(InMemoryRepository<Receipt> repository, string store, long cents, DateTimeOffset at, ReceiptSource source = ReceiptSource.Manual) =>
        repository.AddAsync(new Receipt { StoreName = store, TotalCents = cents, PurchasedAt = at, Source = source });

    private static DateTimeOffset Utc(int month, int day, int hour = 10) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetMonthAsync_adds_up_the_purchases_of_the_month()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "Lidl", 1000, Utc(12, 3));
        await Add(repository, "Aldi", 2550, Utc(12, 20));

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.TotalCents.Should().Be(3550);
        summary.PurchaseCount.Should().Be(2);
        summary.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public async Task GetMonthAsync_ignores_other_months()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "Lidl", 1000, Utc(11, 20));
        await Add(repository, "Lidl", 2000, Utc(12, 5));
        await Add(repository, "Lidl", 4000, new DateTimeOffset(2025, 12, 5, 10, 0, 0, TimeSpan.Zero));

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.TotalCents.Should().Be(2000);
    }

    [Fact]
    public async Task GetMonthAsync_uses_local_month_boundaries()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "late november", 100, Utc(11, 30, hour: 22)); // 23:00 local le 30 novembre
        await Add(repository, "early december", 200, Utc(11, 30, hour: 23)); // 00:00 local le 1er décembre
        await Add(repository, "late december", 400, Utc(12, 31, hour: 22)); // 23:00 local le 31 décembre
        await Add(repository, "early january", 800, Utc(12, 31, hour: 23)); // 00:00 local le 1er janvier

        // Act
        var december = await service.GetMonthAsync(2026, 12);

        // Assert
        december.Stores.Select(s => s.StoreName).Should().BeEquivalentTo(new[] { "early december", "late december" });
    }

    [Fact]
    public async Task GetMonthAsync_groups_by_store_ignoring_case_and_sorts_by_amount()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "Lidl", 1000, Utc(12, 1));
        await Add(repository, "Carrefour", 3000, Utc(12, 2));
        await Add(repository, "carrefour", 500, Utc(12, 9));
        await Add(repository, "Lidl", 600, Utc(12, 3));

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.Stores.Select(s => (s.StoreName, s.TotalCents, s.PurchaseCount))
            .Should().Equal(("carrefour", 3500L, 2), ("Lidl", 1600L, 2));
    }

    [Fact]
    public async Task GetMonthAsync_breaks_amount_ties_by_name()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "Zara", 1000, Utc(12, 1));
        await Add(repository, "Aldi", 1000, Utc(12, 2));

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.Stores.Select(s => s.StoreName).Should().Equal("Aldi", "Zara");
    }

    [Fact]
    public async Task GetMonthAsync_gives_each_store_its_share_of_the_total()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "A", 7500, Utc(12, 1));
        await Add(repository, "B", 2500, Utc(12, 2));

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.Stores.Select(s => s.Percent).Should().Equal(75, 25);
    }

    [Fact]
    public async Task GetMonthAsync_includes_purchases_without_a_receipt_like_the_others()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "Marché", 1200, Utc(12, 4), ReceiptSource.Manual);
        await Add(repository, "Lidl", 800, Utc(12, 5), ReceiptSource.Scanned);

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.TotalCents.Should().Be(2000);
    }

    [Fact]
    public async Task GetMonthAsync_ignores_deleted_purchases()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var removed = new Receipt { StoreName = "Lidl", TotalCents = 900, PurchasedAt = Utc(12, 1) };
        await repository.AddAsync(removed);
        await Add(repository, "Lidl", 100, Utc(12, 2));
        await repository.DeleteAsync(removed.Id);

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.TotalCents.Should().Be(100);
    }

    [Fact]
    public async Task GetMonthAsync_returns_an_explicit_empty_summary_for_a_month_without_purchases()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await Add(repository, "Lidl", 100, Utc(11, 2));

        // Act
        var summary = await service.GetMonthAsync(2026, 12);

        // Assert
        summary.IsEmpty.Should().BeTrue();
        summary.TotalCents.Should().Be(0);
        summary.Stores.Should().BeEmpty();
    }

    [Theory]
    [InlineData(2026, 0)]
    [InlineData(2026, 13)]
    [InlineData(0, 5)]
    [InlineData(10000, 5)]
    public async Task GetMonthAsync_rejects_a_month_or_year_out_of_range(int year, int month)
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var act = () => service.GetMonthAsync(year, month);

        // Assert
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task GetMonthAsync_handles_the_last_representable_month_without_overflow()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var summary = await service.GetMonthAsync(9998, 12);

        // Assert
        summary.IsEmpty.Should().BeTrue();
    }
}
