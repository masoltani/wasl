using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class AmountEntryTests
{
    /// <summary>Joue une suite de touches : chiffres, « , » pour la virgule, « &lt; » pour effacer.</summary>
    private static AmountEntry Type(string keys, AmountEntry? start = null)
    {
        var entry = start ?? AmountEntry.Empty;
        foreach (var key in keys)
        {
            entry = key switch
            {
                ',' => entry.Comma(),
                '<' => entry.Backspace(),
                _ => entry.Digit(key),
            };
        }

        return entry;
    }

    [Fact]
    public void Empty_shows_zero_and_is_worth_nothing()
    {
        // Arrange
        // Act
        var entry = AmountEntry.Empty;

        // Assert
        entry.Text.Should().Be("0");
        entry.Cents.Should().Be(0);
        entry.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData("1003", "1003", 100300)]
    [InlineData("10,03", "10,03", 1003)]
    [InlineData("10,5", "10,5", 1050)]
    [InlineData("10,", "10,", 1000)]
    [InlineData(",5", "0,5", 50)]
    [InlineData(",", "0,", 0)]
    [InlineData("0,05", "0,05", 5)]
    public void Typing_builds_the_amount_in_cents(string keys, string expectedText, long expectedCents)
    {
        // Arrange
        // Act
        var entry = Type(keys);

        // Assert
        entry.Text.Should().Be(expectedText);
        entry.Cents.Should().Be(expectedCents);
    }

    [Theory]
    [InlineData("007", "7")]
    [InlineData("00", "0")]
    [InlineData("05", "5")]
    public void Leading_zeros_are_not_kept(string keys, string expectedText)
    {
        // Arrange
        // Act
        var entry = Type(keys);

        // Assert
        entry.Text.Should().Be(expectedText);
    }

    [Fact]
    public void A_third_decimal_is_refused()
    {
        // Arrange
        var entry = Type("1,23");

        // Act
        var after = entry.Digit('4');

        // Assert
        after.Should().Be(entry);
        after.Text.Should().Be("1,23");
    }

    [Fact]
    public void A_second_comma_is_refused()
    {
        // Arrange
        var entry = Type("1,2");

        // Act
        var after = entry.Comma();

        // Assert
        after.Text.Should().Be("1,2");
    }

    [Fact]
    public void An_amount_above_the_maximum_is_refused_while_typing()
    {
        // Arrange
        var maximum = Type("1000000");

        // Act
        var tooBig = maximum.Digit('1');
        var withCents = Type(",01", maximum);

        // Assert
        maximum.Cents.Should().Be(Domain.Money.MaxTotalCents);
        tooBig.Text.Should().Be("1000000");
        withCents.Text.Should().Be("1000000,0");
    }

    [Fact]
    public void Backspace_removes_the_last_key_down_to_empty()
    {
        // Arrange
        var entry = Type("1,5");

        // Act
        var step1 = entry.Backspace();
        var step2 = step1.Backspace();
        var step3 = step2.Backspace();
        var step4 = step3.Backspace();

        // Assert
        step1.Text.Should().Be("1,");
        step2.Text.Should().Be("1");
        step3.Text.Should().Be("0");
        step3.IsEmpty.Should().BeTrue();
        step4.Should().Be(AmountEntry.Empty);
    }

    [Fact]
    public void A_key_that_is_not_a_digit_is_ignored()
    {
        // Arrange
        var entry = Type("12");

        // Act
        var after = entry.Digit('x');

        // Assert
        after.Should().Be(entry);
    }

    [Theory]
    [InlineData(1003, "10,03")]
    [InlineData(1050, "10,5")]
    [InlineData(1000, "10")]
    [InlineData(5, "0,05")]
    [InlineData(0, "0")]
    [InlineData(-300, "0")]
    public void FromCents_shows_the_known_amount_and_can_be_edited(long cents, string expectedText)
    {
        // Arrange
        // Act
        var entry = AmountEntry.FromCents(cents);

        // Assert
        entry.Text.Should().Be(expectedText);
        entry.Cents.Should().Be(Math.Max(cents, 0));
    }
}
