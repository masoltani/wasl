using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class ReviewSettingsTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));

    private static ReviewSettingsService CreateSut() => new(new InMemoryRepository<AppSettings>(Clock));

    [Theory]
    [InlineData(0.79, 0.8, true)]
    [InlineData(0.8, 0.8, false)]
    [InlineData(0.95, 0.8, false)]
    [InlineData(0.0, 0.0, false)]
    public void IsDoubtful_is_true_strictly_under_the_threshold(double confidence, double threshold, bool expected)
    {
        // Arrange / Act
        var doubtful = LineDoubt.IsDoubtful(confidence, threshold);

        // Assert
        doubtful.Should().Be(expected);
    }

    [Fact]
    public void IsDoubtful_ignores_a_line_without_score()
    {
        // Arrange / Act
        var doubtful = LineDoubt.IsDoubtful(null, 1.0);

        // Assert
        doubtful.Should().BeFalse();
    }

    [Fact]
    public async Task GetThresholdAsync_defaults_to_the_standard_threshold()
    {
        // Arrange
        var service = CreateSut();

        // Act
        var threshold = await service.GetThresholdAsync();

        // Assert
        threshold.Should().Be(LineDoubt.DefaultThreshold);
    }

    [Fact]
    public async Task SetThresholdAsync_persists_the_value_and_can_change_it_again()
    {
        // Arrange
        var service = CreateSut();

        // Act
        await service.SetThresholdAsync(0.6);
        await service.SetThresholdAsync(0.9);

        // Assert
        (await service.GetThresholdAsync()).Should().Be(0.9);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public async Task SetThresholdAsync_refuses_a_value_outside_zero_to_one(double value)
    {
        // Arrange
        var service = CreateSut();

        // Act
        var act = () => service.SetThresholdAsync(value);

        // Assert
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
}
