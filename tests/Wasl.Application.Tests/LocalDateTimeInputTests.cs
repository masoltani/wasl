using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class LocalDateTimeInputTests
{
    [Theory]
    [InlineData("2026-12-30T14:05")]
    [InlineData("2026-12-30T14:05:00")]
    [InlineData("2026-12-30T14:05:37")]
    [InlineData("2026-12-30T14:05:37.123")]
    [InlineData("2026-12-30 14:05")]
    [InlineData("  2026-12-30T14:05  ")]
    public void TryParse_accepts_the_browser_formats_and_drops_seconds(string text)
    {
        // Arrange
        // Act
        var ok = LocalDateTimeInput.TryParse(text, out var value);

        // Assert
        ok.Should().BeTrue();
        value.Should().Be(new DateTime(2026, 12, 30, 14, 5, 0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("30/12/2026 14:05")]
    [InlineData("2026-13-01T10:00")]
    [InlineData("n'importe quoi")]
    public void TryParse_refuses_empty_or_unreadable_text(string? text)
    {
        // Arrange
        // Act
        var ok = LocalDateTimeInput.TryParse(text, out _);

        // Assert
        ok.Should().BeFalse();
    }

    [Fact]
    public void Format_is_independent_of_the_current_culture()
    {
        // Arrange
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
        try
        {
            // Act
            var text = LocalDateTimeInput.Format(new DateTime(2026, 1, 2, 3, 4, 59));

            // Assert
            text.Should().Be("2026-01-02T03:04");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Format_then_TryParse_round_trips_to_the_minute()
    {
        // Arrange
        var original = new DateTime(2026, 7, 9, 23, 59, 0);

        // Act
        var ok = LocalDateTimeInput.TryParse(LocalDateTimeInput.Format(original), out var back);

        // Assert
        ok.Should().BeTrue();
        back.Should().Be(original);
    }
}
