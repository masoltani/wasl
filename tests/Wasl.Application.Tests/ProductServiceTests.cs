using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class ProductServiceTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero));

    private static (ProductService Service, InMemoryRepository<Receipt> Receipts) CreateSut()
    {
        var receipts = new InMemoryRepository<Receipt>(Clock);
        return (new ProductService(new InMemoryRepository<Product>(Clock), receipts), receipts);
    }

    private static ProductInput Input(string? name = "Lait GrandLait 1L", string? brand = "GrandLait", decimal? content = 1m, ProductUnit unit = ProductUnit.Litre) =>
        new(name, brand, unit, content, true, false);

    private static async Task<Guid> UseAsync(InMemoryRepository<Receipt> receipts, Guid productId, int lines)
    {
        var receipt = new Receipt { StoreName = "Carrefour", PurchasedAt = Clock.GetUtcNow(), TotalCents = 1000 };
        for (var index = 0; index < lines; index++)
        {
            receipt.Items.Add(new ReceiptItem($"LAIT {index}", 1, 109, ProductId: productId));
        }

        await receipts.AddAsync(receipt);
        return receipt.Id;
    }

    [Fact]
    public async Task CreateAsync_stores_the_trimmed_product()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.CreateAsync(Input("  Lait GrandLait 1L  ", "  GrandLait "));

        // Assert
        result.IsSuccess.Should().BeTrue();
        var stored = await service.GetAsync(result.Product!.Id);
        stored!.Name.Should().Be("Lait GrandLait 1L");
        stored.Brand.Should().Be("GrandLait");
        stored.Unit.Should().Be(ProductUnit.Litre);
        stored.Content.Should().Be(1m);
        stored.MealVoucherEligible.Should().BeTrue();
        stored.TwoYearWarranty.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_turns_a_blank_brand_into_no_brand_and_accepts_an_unknown_content()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.CreateAsync(Input("Baguette", "   ", null, ProductUnit.Piece));

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Product!.Brand.Should().BeNull();
        result.Product.Content.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_refuses_a_missing_name(string? name)
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.CreateAsync(Input(name));

        // Assert
        result.Errors.Should().Equal(ProductError.NameMissing);
        (await service.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_refuses_too_long_texts()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.CreateAsync(Input(new string('a', ProductService.MaxNameLength + 1), new string('b', ProductService.MaxBrandLength + 1)));

        // Assert
        result.Errors.Should().BeEquivalentTo([ProductError.NameTooLong, ProductError.BrandTooLong]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1_000_001)]
    public async Task CreateAsync_refuses_an_invalid_content(int content)
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.CreateAsync(Input(content: content));

        // Assert
        result.Errors.Should().Equal(ProductError.ContentInvalid);
    }

    [Fact]
    public async Task CreateAsync_refuses_a_duplicate_name_and_brand_ignoring_case_and_accents()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.CreateAsync(Input("Pâtes Penne", "Panzani"));

        // Act
        var duplicate = await service.CreateAsync(Input("  pates penne ", "PANZANI"));
        var otherBrand = await service.CreateAsync(Input("Pâtes Penne", "Barilla"));

        // Assert
        duplicate.Errors.Should().Equal(ProductError.Duplicate);
        otherBrand.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_changes_the_product_and_does_not_flag_itself_as_a_duplicate()
    {
        // Arrange
        var (service, _) = CreateSut();
        var created = (await service.CreateAsync(Input())).Product!;

        // Act
        var result = await service.UpdateAsync(created.Id, Input("Lait GrandLait 1L", "GrandLait", 1.5m));

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await service.GetAsync(created.Id))!.Content.Should().Be(1.5m);
    }

    [Fact]
    public async Task UpdateAsync_refuses_a_name_taken_by_another_product()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.CreateAsync(Input("Farine", "Francine"));
        var other = (await service.CreateAsync(Input("Sucre", "Béghin"))).Product!;

        // Act
        var result = await service.UpdateAsync(other.Id, Input("Farine", "Francine"));

        // Assert
        result.Errors.Should().Equal(ProductError.Duplicate);
        (await service.GetAsync(other.Id))!.Name.Should().Be("Sucre");
    }

    [Fact]
    public async Task UpdateAsync_throws_for_an_unknown_product()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var act = () => service.UpdateAsync(Guid.NewGuid(), Input());

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task ListAsync_sorts_by_name_and_finds_words_in_name_or_brand_ignoring_case_and_accents()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.CreateAsync(Input("Œufs plein air", "Loué", 6, ProductUnit.Piece));
        await service.CreateAsync(Input("Lait GrandLait 1L", "GrandLait"));
        await service.CreateAsync(Input("Lait Candia 1L", "Candia"));

        // Act
        var all = await service.ListAsync();
        var milk = await service.ListAsync("lait grand");
        var byBrand = await service.ListAsync("CANDIA");
        var none = await service.ListAsync("chocolat");

        // Assert
        all.Select(product => product.Name).Should().Equal("Lait Candia 1L", "Lait GrandLait 1L", "Œufs plein air");
        milk.Select(product => product.Name).Should().Equal("Lait GrandLait 1L");
        byBrand.Select(product => product.Name).Should().Equal("Lait Candia 1L");
        none.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAsync_removes_an_unused_product()
    {
        // Arrange
        var (service, _) = CreateSut();
        var product = (await service.CreateAsync(Input())).Product!;

        // Act
        var result = await service.DeleteAsync(product.Id);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await service.GetAsync(product.Id)).Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_refuses_a_used_product_and_reports_its_usage()
    {
        // Arrange
        var (service, receipts) = CreateSut();
        var product = (await service.CreateAsync(Input())).Product!;
        await UseAsync(receipts, product.Id, 2);
        await UseAsync(receipts, product.Id, 1);

        // Act
        var result = await service.DeleteAsync(product.Id);

        // Assert
        result.Errors.Should().Equal(ProductError.InUse);
        result.Usage.Should().Be(new ProductUsage(2, 3));
        (await service.GetAsync(product.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task DeleteAsync_moves_the_lines_to_the_replacement_product()
    {
        // Arrange
        var (service, receipts) = CreateSut();
        var product = (await service.CreateAsync(Input())).Product!;
        var replacement = (await service.CreateAsync(Input("Lait Candia 1L", "Candia"))).Product!;
        var receiptId = await UseAsync(receipts, product.Id, 2);

        // Act
        var result = await service.DeleteAsync(product.Id, replacement.Id);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await service.GetAsync(product.Id)).Should().BeNull();
        (await receipts.GetAsync(receiptId))!.Items.Should().OnlyContain(item => item.ProductId == replacement.Id);
        (await service.UsageAsync(replacement.Id)).Should().Be(new ProductUsage(1, 2));
    }

    [Fact]
    public async Task DeleteAsync_refuses_an_unknown_or_identical_replacement_and_changes_nothing()
    {
        // Arrange
        var (service, receipts) = CreateSut();
        var product = (await service.CreateAsync(Input())).Product!;
        var receiptId = await UseAsync(receipts, product.Id, 1);

        // Act
        var unknown = await service.DeleteAsync(product.Id, Guid.NewGuid());
        var itself = await service.DeleteAsync(product.Id, product.Id);

        // Assert
        unknown.Errors.Should().Equal(ProductError.ReplacementInvalid);
        itself.Errors.Should().Equal(ProductError.ReplacementInvalid);
        (await service.GetAsync(product.Id)).Should().NotBeNull();
        (await receipts.GetAsync(receiptId))!.Items.Should().OnlyContain(item => item.ProductId == product.Id);
    }

    [Fact]
    public async Task UsageAsync_ignores_deleted_purchases()
    {
        // Arrange
        var (service, receipts) = CreateSut();
        var product = (await service.CreateAsync(Input())).Product!;
        var receiptId = await UseAsync(receipts, product.Id, 1);
        await receipts.DeleteAsync(receiptId);

        // Act
        var usage = await service.UsageAsync(product.Id);

        // Assert
        usage.Should().Be(new ProductUsage(0, 0));
        (await service.DeleteAsync(product.Id)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_ignores_an_unknown_product()
    {
        // Arrange
        var (service, _) = CreateSut();

        // Act
        var result = await service.DeleteAsync(Guid.NewGuid());

        // Assert
        result.IsSuccess.Should().BeTrue();
    }
}
