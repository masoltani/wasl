using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class ItemSuggestionTests
{
    private sealed class ControlledTimeProvider(DateTimeOffset start, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => start;

        public override TimeZoneInfo LocalTimeZone => zone;
    }

    private static readonly TimeZoneInfo Paris = TimeZoneInfo.CreateCustomTimeZone("test-utc+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1");
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static PurchaseService CreateSut()
    {
        var clock = new ControlledTimeProvider(Now, Paris);
        return new PurchaseService(new InMemoryRepository<Receipt>(clock), clock);
    }

    private static ItemInput Line(string name, decimal price, bool mealVoucher = false) =>
        new(name, 1, price, MealVoucherEligible: mealVoucher);

    private static async Task Add(PurchaseService service, string store, int day, ItemInput[] items)
    {
        var result = await service.RecordAsync(new RecordPurchaseCommand(store, new DateTime(2026, 12, day, 10, 0, 0), 50m, [], items));
        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SuggestItemsAsync_proposes_nothing_for_an_empty_search(string? query)
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Carrefour", 20, [Line("Lait demi-écrémé 1 L", 1.09m)]);

        // Act
        var suggestions = await service.SuggestItemsAsync(query);

        // Assert
        suggestions.Should().BeEmpty();
    }

    [Fact]
    public async Task SuggestItemsAsync_ignores_accents_and_case_and_needs_every_word()
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Carrefour", 20, [Line("Pâtes coquillettes 500 g", 1.39m), Line("Lait demi-écrémé 1 L", 1.09m)]);

        // Act
        var pasta = await service.SuggestItemsAsync("PATE coq");
        var none = await service.SuggestItemsAsync("pates lait");

        // Assert
        pasta.Select(s => s.Name).Should().Equal("Pâtes coquillettes 500 g");
        none.Should().BeEmpty();
    }

    [Fact]
    public async Task SuggestItemsAsync_gives_the_last_price_from_the_same_store_when_there_is_one()
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Carrefour", 20, [Line("Lait demi-écrémé 1 L", 1.09m)]);
        await Add(service, "Lidl", 22, [Line("Lait demi-écrémé 1 L", 0.99m)]);

        // Act
        var atCarrefour = (await service.SuggestItemsAsync("lait", "carrefour")).Single();
        var atLidl = (await service.SuggestItemsAsync("lait", "Lidl")).Single();
        var elsewhere = (await service.SuggestItemsAsync("lait", "Auchan")).Single();
        var noStore = (await service.SuggestItemsAsync("lait")).Single();

        // Assert
        atCarrefour.Should().Match<ItemSuggestion>(s => s.LastUnitPriceCents == 109 && s.SameStore && s.LastStore == "Carrefour");
        atLidl.Should().Match<ItemSuggestion>(s => s.LastUnitPriceCents == 99 && s.SameStore && s.LastStore == "Lidl");
        elsewhere.Should().Match<ItemSuggestion>(s => s.LastUnitPriceCents == 99 && !s.SameStore && s.LastStore == "Lidl");
        noStore.Should().Match<ItemSuggestion>(s => s.LastUnitPriceCents == 99 && !s.SameStore);
    }

    [Fact]
    public async Task SuggestItemsAsync_counts_the_same_article_written_with_other_accents_or_case()
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Carrefour", 20, [Line("LAIT DEMI-ECREME 1 L", 1.09m)]);
        await Add(service, "Carrefour", 21, [Line("Lait demi-écrémé 1 L", 1.10m)]);

        // Act
        var suggestions = await service.SuggestItemsAsync("lait");

        // Assert
        var suggestion = suggestions.Should().ContainSingle().Subject;
        suggestion.TimesBought.Should().Be(2);
        suggestion.Name.Should().Be("Lait demi-écrémé 1 L");
        suggestion.LastUnitPriceCents.Should().Be(110);
    }

    [Fact]
    public async Task SuggestItemsAsync_takes_the_meal_voucher_flag_from_the_most_recent_purchase()
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Carrefour", 20, [Line("Sandwich jambon", 3.50m)]);
        await Add(service, "Carrefour", 22, [Line("Sandwich jambon", 3.60m, mealVoucher: true)]);

        // Act
        var suggestion = (await service.SuggestItemsAsync("sandwich")).Single();

        // Assert
        suggestion.MealVoucherEligible.Should().BeTrue();
    }

    [Fact]
    public async Task SuggestItemsAsync_puts_names_starting_with_the_search_first_then_the_same_store_then_the_most_bought()
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Lidl", 18, [Line("Pain au beurre", 1m)]);
        await Add(service, "Lidl", 19, [Line("Pain au beurre", 1m)]);
        await Add(service, "Carrefour", 20, [Line("Beurre doux 250 g", 2m)]);
        await Add(service, "Lidl", 21, [Line("Beurre salé 250 g", 2m)]);
        await Add(service, "Lidl", 22, [Line("Beurre salé 250 g", 2m)]);

        // Act
        var atCarrefour = await service.SuggestItemsAsync("beurre", "Carrefour");
        var atLidl = await service.SuggestItemsAsync("beurre", "Lidl");

        // Assert
        atCarrefour.Select(s => s.Name).Should().Equal("Beurre doux 250 g", "Beurre salé 250 g", "Pain au beurre");
        atLidl.Select(s => s.Name).Should().Equal("Beurre salé 250 g", "Beurre doux 250 g", "Pain au beurre");
    }

    [Fact]
    public async Task SuggestItemsAsync_limits_the_number_of_results()
    {
        // Arrange
        var service = CreateSut();
        await Add(service, "Carrefour", 20, [Line("Pomme A", 1m), Line("Pomme B", 1m), Line("Pomme C", 1m)]);

        // Act
        var two = await service.SuggestItemsAsync("pomme", maxResults: 2);
        var none = await service.SuggestItemsAsync("pomme", maxResults: 0);

        // Assert
        two.Should().HaveCount(2);
        none.Should().BeEmpty();
    }

    [Fact]
    public async Task SuggestItemsAsync_ignores_deleted_purchases()
    {
        // Arrange
        var service = CreateSut();
        var result = await service.RecordAsync(new RecordPurchaseCommand("Carrefour", new DateTime(2026, 12, 20, 10, 0, 0), 5m, [], [Line("Lait", 1m)]));
        await service.DeleteAsync(result.Receipt!.Id);

        // Act
        var suggestions = await service.SuggestItemsAsync("lait");

        // Assert
        suggestions.Should().BeEmpty();
    }
}
