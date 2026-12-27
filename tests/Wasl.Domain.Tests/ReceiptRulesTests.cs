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
}
