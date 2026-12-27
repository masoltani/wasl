using System.Globalization;
using AwesomeAssertions;

namespace Wasl.Domain.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData(12.34, 1234)]
    [InlineData(0.01, 1)]
    [InlineData(5, 500)]
    [InlineData(-3.5, -350)]
    public void ToCents_converts_euros(double euros, long expected)
    {
        // Arrange
        var amount = (decimal)euros;

        // Act
        var cents = Money.ToCents(amount);

        // Assert
        cents.Should().Be(expected);
    }

    [Theory]
    [InlineData("0.005", 1)]
    [InlineData("0.004", 0)]
    [InlineData("19.999", 2000)]
    public void ToCents_rounds_to_the_nearest_cent_with_halves_going_up(string euros, long expected)
    {
        // Arrange
        var amount = decimal.Parse(euros, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var cents = Money.ToCents(amount);

        // Assert
        cents.Should().Be(expected);
    }

    [Fact]
    public void ToCents_caps_absurd_values_instead_of_overflowing()
    {
        // Arrange
        var amount = decimal.MaxValue;

        // Act
        var cents = Money.ToCents(amount);

        // Assert
        cents.Should().BeGreaterThan(Money.MaxTotalCents);
    }

    [Theory]
    [InlineData(0, "0,00 €")]
    [InlineData(5, "0,05 €")]
    [InlineData(1250, "12,50 €")]
    [InlineData(123456, "1234,56 €")]
    [InlineData(-250, "-2,50 €")]
    public void Format_writes_euros_with_a_comma_whatever_the_culture(long cents, string expected)
    {
        // Arrange
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        try
        {
            // Act
            var text = Money.Format(cents);

            // Assert
            text.Should().Be(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("2.50", "2,5")]
    [InlineData("0.734", "0,734")]
    [InlineData("0.7344", "0,734")]
    [InlineData("12", "12")]
    public void FormatQuantity_drops_useless_zeros_and_uses_a_comma(string quantity, string expected)
    {
        // Arrange
        var value = decimal.Parse(quantity, CultureInfo.InvariantCulture);

        // Act
        var text = Money.FormatQuantity(value);

        // Assert
        text.Should().Be(expected);
    }
}
