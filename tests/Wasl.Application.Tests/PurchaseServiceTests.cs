using AutoFixture;
using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class PurchaseServiceTests
{
    /// <summary>Horloge fixée par le test, avec un fuseau horaire local choisi (ici UTC+1, sans heure d'été).</summary>
    private sealed class ControlledTimeProvider(DateTimeOffset start, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => start;

        public override TimeZoneInfo LocalTimeZone => zone;
    }

    private static readonly TimeZoneInfo Paris = TimeZoneInfo.CreateCustomTimeZone("test-utc+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1");
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();

    private (PurchaseService Service, InMemoryRepository<Receipt> Repository) CreateSut()
    {
        var clock = new ControlledTimeProvider(Now, Paris);
        var repository = new InMemoryRepository<Receipt>(clock);
        return (new PurchaseService(repository, clock), repository);
    }

    private static RecordPurchaseCommand Command(
        string? store = "Carrefour", decimal? amount = 25.00m, DateTime? local = null, PaymentInput[]? payments = null) =>
        new(store, local ?? new DateTime(2026, 12, 26, 11, 30, 0), amount, payments ?? []);

    [Fact]
    public async Task RecordAsync_saves_a_manual_receipt_with_the_total_in_cents()
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(amount: 12.34m));

        // Assert
        result.Succeeded.Should().BeTrue();
        var saved = (await repository.ListAsync()).Single();
        saved.TotalCents.Should().Be(1234);
        saved.Source.Should().Be(ReceiptSource.Manual);
        saved.StoreName.Should().Be("Carrefour");
    }

    [Fact]
    public async Task RecordAsync_converts_the_local_time_to_utc()
    {
        // Arrange
        var (service, _) = CreateSut();
        var local = new DateTime(2026, 12, 26, 11, 30, 0);

        // Act
        var result = await service.RecordAsync(Command(local: local));

        // Assert
        result.Receipt!.PurchasedAt.Should().Be(new DateTimeOffset(2026, 12, 26, 10, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task RecordAsync_refuses_a_local_time_that_is_still_in_the_future_in_utc()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var local = new DateTime(2026, 12, 26, 13, 30, 0); // 12:30 UTC, alors qu'il est 12:00 UTC

        // Act
        var result = await service.RecordAsync(Command(local: local));

        // Assert
        result.Errors.Should().Equal(ReceiptError.DateInFuture);
        (await repository.ListAsync()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task RecordAsync_refuses_an_empty_zero_or_negative_amount_and_saves_nothing(string? amount)
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(amount: amount is null ? null : decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Equal(ReceiptError.TotalNotPositive);
        (await repository.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task RecordAsync_refuses_a_missing_store()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(store: null));

        // Assert
        result.Errors.Should().Equal(ReceiptError.StoreNameMissing);
    }

    [Fact]
    public async Task RecordAsync_trims_and_collapses_spaces_in_the_store_name()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(store: "  Super   U \t Nantes "));

        // Assert
        result.Receipt!.StoreName.Should().Be("Super U Nantes");
    }

    [Fact]
    public async Task RecordAsync_keeps_several_amounts_for_the_same_method()
    {
        // Arrange
        var (service, _) = CreateSut();
        var payments = new[]
        {
            new PaymentInput(PaymentMethod.MealVoucher, 10m),
            new PaymentInput(PaymentMethod.MealVoucher, 5m),
            new PaymentInput(PaymentMethod.Card, 10m),
        };

        // Act
        var result = await service.RecordAsync(Command(amount: 25m, payments: payments));

        // Assert
        result.Receipt!.Payments.Should().Equal(
            new Payment(PaymentMethod.MealVoucher, 1000),
            new Payment(PaymentMethod.MealVoucher, 500),
            new Payment(PaymentMethod.Card, 1000));
    }

    [Fact]
    public async Task RecordAsync_gives_the_total_to_a_single_payment_without_amount()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(amount: 8.90m, payments: [new PaymentInput(PaymentMethod.Cash, null)]));

        // Assert
        result.Receipt!.Payments.Should().Equal(new Payment(PaymentMethod.Cash, 890));
    }

    [Fact]
    public async Task RecordAsync_ignores_payment_rows_without_amount_when_there_are_several()
    {
        // Arrange
        var (service, _) = CreateSut();
        var payments = new[] { new PaymentInput(PaymentMethod.Card, 25m), new PaymentInput(PaymentMethod.Cash, null) };

        // Act
        var result = await service.RecordAsync(Command(amount: 25m, payments: payments));

        // Assert
        result.Receipt!.Payments.Should().Equal(new Payment(PaymentMethod.Card, 2500));
    }

    [Fact]
    public async Task RecordAsync_refuses_payments_that_do_not_match_the_total()
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(amount: 25m, payments: [new PaymentInput(PaymentMethod.Card, 20m)]));

        // Assert
        result.Errors.Should().Equal(ReceiptError.PaymentsDifferFromTotal);
        (await repository.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task KnownStoresAsync_is_empty_without_purchases()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var stores = await service.KnownStoresAsync();

        // Assert
        stores.Should().BeEmpty();
    }

    [Fact]
    public async Task KnownStoresAsync_lists_each_store_once_most_used_first()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(Command(store: "Lidl", local: new DateTime(2026, 12, 20, 10, 0, 0)));
        await service.RecordAsync(Command(store: "Carrefour", local: new DateTime(2026, 12, 21, 10, 0, 0)));
        await service.RecordAsync(Command(store: "carrefour", local: new DateTime(2026, 12, 22, 10, 0, 0)));

        // Act
        var stores = await service.KnownStoresAsync();

        // Assert
        stores.Should().Equal("carrefour", "Lidl");
    }

    [Fact]
    public async Task KnownStoresAsync_breaks_ties_with_the_most_recent_purchase()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(Command(store: "Aldi", local: new DateTime(2026, 12, 1, 10, 0, 0)));
        await service.RecordAsync(Command(store: "Biocoop", local: new DateTime(2026, 12, 15, 10, 0, 0)));

        // Act
        var stores = await service.KnownStoresAsync();

        // Assert
        stores.Should().Equal("Biocoop", "Aldi");
    }

    [Fact]
    public async Task KnownStoresAsync_ignores_deleted_purchases()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var result = await service.RecordAsync(Command(store: _fixture.Create<string>()));
        await repository.DeleteAsync(result.Receipt!.Id);

        // Act
        var stores = await service.KnownStoresAsync();

        // Assert
        stores.Should().BeEmpty();
    }
}
