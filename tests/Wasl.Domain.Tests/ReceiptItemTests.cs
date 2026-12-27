using AwesomeAssertions;

namespace Wasl.Domain.Tests;

public class ReceiptItemTests
{
    [Fact]
    public void LineTotalCents_multiplies_quantity_by_unit_price()
    {
        // Arrange
        var item = new ReceiptItem("Lait", 3, 125);

        // Act
        var total = item.LineTotalCents;

        // Assert
        total.Should().Be(375);
    }

    [Fact]
    public void LineTotalCents_rounds_a_weighed_quantity_to_the_nearest_cent()
    {
        // Arrange
        var item = new ReceiptItem("Comté", 0.734m, 2390); // 17,5426 €

        // Act
        var total = item.LineTotalCents;

        // Assert
        total.Should().Be(1754);
    }

    [Fact]
    public void LineTotalCents_deducts_the_discount()
    {
        // Arrange
        var item = new ReceiptItem("Café", 2, 500, DiscountCents: 150);

        // Act
        var total = item.LineTotalCents;

        // Assert
        total.Should().Be(850);
    }

    [Fact]
    public void Optional_fields_default_to_not_specified()
    {
        // Arrange
        var item = new ReceiptItem("Pain", 1, 130);

        // Act
        var flags = (item.DiscountCents, item.MealVoucherEligible, item.LoyaltyGainCents, item.TwoYearWarranty);

        // Assert
        flags.Should().Be((0L, false, (long?)null, false));
    }
}
