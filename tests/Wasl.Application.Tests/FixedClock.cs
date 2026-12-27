namespace Wasl.Application.Tests;

/// <summary>Horloge dont l'heure et le fuseau local (UTC+1, sans heure d'été) sont fixés par le test.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public static readonly TimeZoneInfo Plus1 =
        TimeZoneInfo.CreateCustomTimeZone("test-utc+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1");

    public override DateTimeOffset GetUtcNow() => now;

    public override TimeZoneInfo LocalTimeZone => Plus1;
}
