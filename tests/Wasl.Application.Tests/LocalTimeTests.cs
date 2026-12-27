using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class LocalTimeTests
{
    private static readonly TimeZoneInfo Plus1 = TimeZoneInfo.CreateCustomTimeZone("test-utc+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1");

    [Fact]
    public void Format_shows_the_local_day_and_time()
    {
        // Arrange
        var utc = new DateTimeOffset(2026, 12, 26, 23, 5, 0, TimeSpan.Zero);

        // Act
        var text = LocalTime.Format(utc, Plus1);

        // Assert
        text.Should().Be("27/12/2026 00:05");
    }

    [Fact]
    public void ToLocal_round_trips_with_the_zone_offset()
    {
        // Arrange
        var utc = new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero);

        // Act
        var local = LocalTime.ToLocal(utc, Plus1);

        // Assert
        local.Should().Be(new DateTime(2026, 1, 2, 4, 4, 0));
    }

    [Theory]
    [InlineData(2026, 1, "janvier 2026")]
    [InlineData(2026, 2, "février 2026")]
    [InlineData(2026, 8, "août 2026")]
    [InlineData(2026, 12, "décembre 2026")]
    public void FormatMonth_writes_the_french_month_name(int year, int month, string expected)
    {
        // Arrange
        // (aucun préparatif)

        // Act
        var text = LocalTime.FormatMonth(year, month);

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public void ToUtc_subtracts_the_zone_offset()
    {
        // Arrange
        var local = new DateTime(2026, 12, 1, 0, 30, 0);

        // Act
        var utc = LocalTime.ToUtc(local, Plus1);

        // Assert
        utc.Should().Be(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
    }
}
