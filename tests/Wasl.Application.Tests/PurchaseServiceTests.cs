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

    // ---- Historique (US-006) ----

    private static RecordPurchaseCommand At(string store, decimal amount, int day, int hour = 10) =>
        new(store, new DateTime(2026, 12, day, hour, 0, 0), amount, []);

    [Fact]
    public async Task ListAsync_returns_purchases_from_newest_to_oldest()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(At("B", 10, 10));
        await service.RecordAsync(At("A", 10, 20));
        await service.RecordAsync(At("C", 10, 15));

        // Act
        var list = await service.ListAsync();

        // Assert
        list.Select(r => r.StoreName).Should().Equal("A", "C", "B");
    }

    [Fact]
    public async Task ListAsync_filters_by_store_text_ignoring_case()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(At("Carrefour Market", 10, 10));
        await service.RecordAsync(At("Lidl", 10, 11));

        // Act
        var list = await service.ListAsync(new PurchaseFilter(Store: " CARREFOUR "));

        // Assert
        list.Select(r => r.StoreName).Should().Equal("Carrefour Market");
    }

    [Fact]
    public async Task ListAsync_filters_by_period_with_both_local_days_included()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(At("before", 10, 9, hour: 23));
        await service.RecordAsync(At("first day", 10, 10, hour: 0));
        await service.RecordAsync(At("last day", 10, 12, hour: 23));
        await service.RecordAsync(At("after", 10, 13, hour: 0));

        // Act
        var list = await service.ListAsync(new PurchaseFilter(From: new DateOnly(2026, 12, 10), To: new DateOnly(2026, 12, 12)));

        // Assert
        list.Select(r => r.StoreName).Should().BeEquivalentTo(new[] { "first day", "last day" });
    }

    [Fact]
    public async Task ListAsync_filters_by_amount_with_both_bounds_included()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(At("low", 9.99m, 10));
        await service.RecordAsync(At("min", 10m, 11));
        await service.RecordAsync(At("max", 50m, 12));
        await service.RecordAsync(At("high", 50.01m, 13));

        // Act
        var list = await service.ListAsync(new PurchaseFilter(MinAmount: 10m, MaxAmount: 50m));

        // Assert
        list.Select(r => r.StoreName).Should().BeEquivalentTo(new[] { "min", "max" });
    }

    [Fact]
    public async Task ListAsync_combines_all_criteria()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(At("Lidl", 20m, 10));
        await service.RecordAsync(At("Lidl", 20m, 20));
        await service.RecordAsync(At("Aldi", 20m, 10));
        await service.RecordAsync(At("Lidl", 5m, 10));

        // Act
        var list = await service.ListAsync(new PurchaseFilter("lidl", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), 10m, 30m));

        // Assert
        list.Should().ContainSingle().Which.TotalCents.Should().Be(2000);
    }

    [Fact]
    public async Task ListAsync_stays_correct_with_many_purchases()
    {
        // Arrange
        var (service, _) = CreateSut();
        for (var i = 0; i < 600; i++)
        {
            await service.RecordAsync(At(i % 2 == 0 ? "Even" : "Odd", 1 + i % 50, 1 + i % 25, hour: i % 24));
        }

        // Act
        var list = await service.ListAsync(new PurchaseFilter(Store: "even"));

        // Assert
        list.Should().HaveCount(300);
        list.Should().BeInDescendingOrder(r => r.PurchasedAt);
    }

    [Fact]
    public async Task UpdateAsync_changes_the_editable_fields_and_keeps_the_creation_date_and_source()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var created = (await service.RecordAsync(At("Lidl", 10m, 10))).Receipt!;
        var createdAt = created.CreatedAt;

        // Act
        var result = await service.UpdateAsync(created.Id, At("Aldi", 12.5m, 11, hour: 8));

        // Assert
        result.Succeeded.Should().BeTrue();
        var saved = (await repository.GetAsync(created.Id))!;
        saved.StoreName.Should().Be("Aldi");
        saved.TotalCents.Should().Be(1250);
        saved.PurchasedAt.Should().Be(new DateTimeOffset(2026, 12, 11, 7, 0, 0, TimeSpan.Zero));
        saved.CreatedAt.Should().Be(createdAt);
        saved.Source.Should().Be(ReceiptSource.Manual);
    }

    [Fact]
    public async Task UpdateAsync_replaces_the_payments()
    {
        // Arrange
        var (service, _) = CreateSut();
        var created = (await service.RecordAsync(Command(amount: 20m, payments: [new PaymentInput(PaymentMethod.Card, 20m)]))).Receipt!;
        var edited = Command(amount: 20m, payments: [new PaymentInput(PaymentMethod.Cash, 5m), new PaymentInput(PaymentMethod.Card, 15m)]);

        // Act
        var result = await service.UpdateAsync(created.Id, edited);

        // Assert
        result.Receipt!.Payments.Should().Equal(new Payment(PaymentMethod.Cash, 500), new Payment(PaymentMethod.Card, 1500));
    }

    [Fact]
    public async Task UpdateAsync_refuses_an_invalid_edit_and_leaves_the_stored_purchase_untouched()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var created = (await service.RecordAsync(At("Lidl", 10m, 10))).Receipt!;

        // Act
        var result = await service.UpdateAsync(created.Id, At("", -3m, 11));

        // Assert
        result.Errors.Should().Equal(ReceiptError.StoreNameMissing, ReceiptError.TotalNotPositive);
        var saved = (await repository.GetAsync(created.Id))!;
        saved.StoreName.Should().Be("Lidl");
        saved.TotalCents.Should().Be(1000);
    }

    [Fact]
    public async Task UpdateAsync_throws_for_an_unknown_purchase()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var act = () => service.UpdateAsync(Guid.CreateVersion7(), Command());

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task DeleteAsync_removes_the_purchase_from_the_history()
    {
        // Arrange
        var (service, _) = CreateSut();
        var created = (await service.RecordAsync(Command())).Receipt!;

        // Act
        await service.DeleteAsync(created.Id);

        // Assert
        (await service.ListAsync()).Should().BeEmpty();
        (await service.GetAsync(created.Id)).Should().BeNull();
    }

    [Fact]
    public async Task RestoreAsync_brings_a_deleted_purchase_back()
    {
        // Arrange
        var (service, _) = CreateSut();
        var created = (await service.RecordAsync(Command(store: "Lidl"))).Receipt!;
        await service.DeleteAsync(created.Id);

        // Act
        await service.RestoreAsync(created.Id);

        // Assert
        (await service.GetAsync(created.Id))!.StoreName.Should().Be("Lidl");
        (await service.ListAsync()).Should().HaveCount(1);
    }

    // ---- Articles (US-007) ----

    private static RecordPurchaseCommand WithItems(decimal? amount, params ItemInput[] items) =>
        new("Carrefour", new DateTime(2026, 12, 26, 11, 30, 0), amount, [], items);

    [Fact]
    public async Task RecordAsync_without_items_still_works()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command());

        // Assert
        result.Receipt!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task RecordAsync_saves_the_items_with_amounts_in_cents()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var items = new[]
        {
            new ItemInput("Lait", 6, 1.05m, null, MealVoucherEligible: true),
            new ItemInput("  Aspirateur  ", 1, 89.9m, 10m, false, 0.9m, true),
        };

        // Act
        var result = await service.RecordAsync(WithItems(86.2m, items));

        // Assert
        result.Succeeded.Should().BeTrue();
        var saved = (await repository.ListAsync()).Single();
        saved.Items.Should().Equal(
            new ReceiptItem("Lait", 6, 105, 0, true, null, false),
            new ReceiptItem("Aspirateur", 1, 8990, 1000, false, 90, true));
    }

    [Fact]
    public async Task RecordAsync_ignores_blank_item_rows()
    {
        // Arrange
        var (service, _) = CreateSut();
        var items = new[] { new ItemInput(null, 1, null), new ItemInput("Pain", 1, 1.3m) };

        // Act
        var result = await service.RecordAsync(WithItems(1.3m, items));

        // Assert
        result.Receipt!.Items.Should().ContainSingle().Which.Name.Should().Be("Pain");
    }

    [Fact]
    public async Task RecordAsync_accepts_items_that_do_not_add_up_to_the_total()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(WithItems(50m, new ItemInput("Pain", 1, 1.3m)));

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task RecordAsync_refuses_a_non_blank_item_row_without_name_and_saves_nothing()
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        var result = await service.RecordAsync(WithItems(5m, new ItemInput(null, 1, 2m)));

        // Assert
        result.Errors.Should().Equal(ReceiptError.ItemNameMissing);
        (await repository.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task RecordAsync_refuses_an_item_row_without_price()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(WithItems(5m, new ItemInput("Pain", 1, null)));

        // Assert
        result.Errors.Should().Equal(ReceiptError.ItemPriceMissing);
    }

    [Fact]
    public async Task RecordAsync_refuses_an_item_row_with_only_a_box_ticked()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(WithItems(5m, new ItemInput(null, 1, null, TwoYearWarranty: true)));

        // Assert
        result.Errors.Should().Contain(ReceiptError.ItemNameMissing);
    }

    [Fact]
    public async Task RecordAsync_refuses_an_item_row_without_quantity()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.RecordAsync(WithItems(5m, new ItemInput("Pain", null, 1m)));

        // Assert
        result.Errors.Should().Equal(ReceiptError.ItemQuantityNotPositive);
    }

    [Fact]
    public async Task UpdateAsync_replaces_edits_and_removes_item_rows()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var created = (await service.RecordAsync(WithItems(10m, new ItemInput("A", 1, 4m), new ItemInput("B", 1, 6m)))).Receipt!;

        // Act
        var result = await service.UpdateAsync(created.Id, WithItems(10m, new ItemInput("A", 2, 5m)));

        // Assert
        result.Succeeded.Should().BeTrue();
        (await repository.GetAsync(created.Id))!.Items.Should().Equal(new ReceiptItem("A", 2, 500));
    }

    [Fact]
    public async Task UpdateAsync_refuses_an_invalid_item_and_keeps_the_stored_items()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var created = (await service.RecordAsync(WithItems(10m, new ItemInput("A", 1, 10m)))).Receipt!;

        // Act
        var result = await service.UpdateAsync(created.Id, WithItems(10m, new ItemInput("A", 0, 10m)));

        // Assert
        result.Errors.Should().Equal(ReceiptError.ItemQuantityNotPositive);
        (await repository.GetAsync(created.Id))!.Items.Should().Equal(new ReceiptItem("A", 1, 1000));
    }

    [Fact]
    public void ItemInput_LineTotalCents_is_null_while_quantity_or_price_is_missing()
    {
        // Arrange
        var noPrice = new ItemInput("A", 2, null);
        var noQuantity = new ItemInput("A", null, 3m);

        // Act
        var totals = (noPrice.LineTotalCents, noQuantity.LineTotalCents);

        // Assert
        totals.Should().Be(((long?)null, (long?)null));
    }

    [Fact]
    public void ItemInput_LineTotalCents_applies_quantity_price_and_discount()
    {
        // Arrange
        var input = new ItemInput("A", 3, 2.50m, 1m);

        // Act
        var total = input.LineTotalCents;

        // Assert
        total.Should().Be(650);
    }

    [Fact]
    public void ItemInput_LineTotalCents_does_not_overflow_on_absurd_input()
    {
        // Arrange
        var input = new ItemInput("A", decimal.MaxValue, decimal.MaxValue);

        // Act
        var total = input.LineTotalCents;

        // Assert
        total.Should().BeNull();
    }

    [Fact]
    public void ItemInput_IsBlank_only_when_nothing_was_typed_or_ticked()
    {
        // Arrange
        var blank = new ItemInput("  ", 1, null);
        var typed = new ItemInput(null, 1, 0m);

        // Act
        var flags = (blank.IsBlank, typed.IsBlank);

        // Assert
        flags.Should().Be((true, false));
    }
}
