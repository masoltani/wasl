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
}
