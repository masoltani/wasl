using AwesomeAssertions;

namespace Wasl.Domain.Tests;

public class ReceiptRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static Receipt ValidReceipt() => new()
    {
        StoreName = "Carrefour",
        PurchasedAt = Now.AddHours(-1),
        TotalCents = 2500,
    };

    [Fact]
    public void Validate_accepts_a_complete_receipt_without_payments()
    {
        // Arrange
        var receipt = ValidReceipt();

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_accepts_a_purchase_made_exactly_now()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.PurchasedAt = Now;

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_rejects_a_blank_store_name(string name)
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.StoreName = name;

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.StoreNameMissing);
    }

    [Fact]
    public void Validate_rejects_a_date_in_the_future()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.PurchasedAt = Now.AddMinutes(1);

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.DateInFuture);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-5000)]
    public void Validate_rejects_a_total_that_is_not_positive(long cents)
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.TotalCents = cents;

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.TotalNotPositive);
    }

    [Fact]
    public void Validate_rejects_a_total_above_the_maximum()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.TotalCents = Money.MaxTotalCents + 1;

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.TotalTooLarge);
    }

    [Fact]
    public void Validate_accepts_payments_that_add_up_to_the_total_with_several_amounts_for_one_method()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Payments =
        [
            new Payment(PaymentMethod.MealVoucher, 1000),
            new Payment(PaymentMethod.MealVoucher, 500),
            new Payment(PaymentMethod.Card, 1000),
        ];

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_rejects_payments_that_do_not_add_up_to_the_total()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Payments = [new Payment(PaymentMethod.Card, 2000)];

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.PaymentsDifferFromTotal);
    }

    [Fact]
    public void Validate_rejects_a_payment_that_is_not_positive()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Payments = [new Payment(PaymentMethod.Card, 2500), new Payment(PaymentMethod.Cash, 0)];

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.PaymentNotPositive);
    }

    [Fact]
    public void Validate_reports_every_problem_once_in_a_stable_order()
    {
        // Arrange
        var receipt = new Receipt { StoreName = " ", PurchasedAt = Now.AddDays(1), TotalCents = 0 };

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.StoreNameMissing, ReceiptError.DateInFuture, ReceiptError.TotalNotPositive);
    }

    private static Receipt WithItem(ReceiptItem item)
    {
        var receipt = ValidReceipt();
        receipt.Items = [item];
        return receipt;
    }

    [Fact]
    public void Validate_accepts_a_receipt_without_items()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Items = [];

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_accepts_items_whose_total_differs_from_the_receipt_total()
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem("Lait", 1, 100));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().BeEmpty("l'écart est affiché, pas refusé");
    }

    [Fact]
    public void Validate_accepts_a_free_item_and_a_full_discount()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Items = [new ReceiptItem("Offert", 1, 0), new ReceiptItem("Gratuit", 1, 300, DiscountCents: 300)];

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_rejects_an_item_without_name()
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem(" ", 1, 100));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemNameMissing);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Validate_rejects_a_quantity_that_is_not_positive(string quantity)
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem("Lait", decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture), 100));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemQuantityNotPositive);
    }

    [Fact]
    public void Validate_rejects_a_negative_unit_price()
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem("Lait", 1, -100));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemPriceNegative);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_rejects_a_discount_that_is_negative_or_exceeds_the_line_amount(long discount)
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem("Lait", 1, 100, DiscountCents: discount));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemDiscountInvalid);
    }

    [Fact]
    public void Validate_rejects_a_negative_loyalty_gain()
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem("Lait", 1, 100, LoyaltyGainCents: -5));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemLoyaltyNegative);
    }

    [Fact]
    public void Validate_rejects_an_absurd_quantity_without_overflowing()
    {
        // Arrange
        var receipt = WithItem(new ReceiptItem("Lait", decimal.MaxValue, long.MaxValue));

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemTooLarge);
    }

    [Fact]
    public void Validate_reports_each_item_problem_once_even_when_several_items_share_it()
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Items = [new ReceiptItem("", 1, 100), new ReceiptItem(" ", 1, 100)];

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Equal(ReceiptError.ItemNameMissing);
    }

    [Fact]
    public void ItemsTotalCents_adds_the_lines_net_of_discounts()
    {
        // Arrange
        ReceiptItem[] items = [new("A", 2, 100), new("B", 1, 500, DiscountCents: 100)];

        // Act
        var total = ReceiptRules.ItemsTotalCents(items);

        // Assert
        total.Should().Be(600);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Money.MaxTotalCents + 1)]
    public void Validate_refuses_a_ticket_amount_out_of_range(long cents)
    {
        // Arrange
        var receipt = ValidReceipt();
        receipt.Ticket = new TicketDetails { TaxCents = cents };

        // Act
        var errors = ReceiptRules.Validate(receipt, Now);

        // Assert
        errors.Should().Contain(ReceiptError.TicketAmountInvalid);
    }
}
