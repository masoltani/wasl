using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class AiEndpointTests
{
    [Theory]
    [InlineData("https://api.openai.com/v1")]
    [InlineData("  https://api.anthropic.com  ")]
    [InlineData("http://localhost:11434/v1")]
    [InlineData("http://127.0.0.1:8080")]
    public void IsAcceptable_accepts_https_and_local_http(string endpoint)
    {
        // Arrange

        // Act
        var acceptable = AiEndpoint.IsAcceptable(endpoint);

        // Assert
        acceptable.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("api.openai.com/v1")]
    [InlineData("http://api.example.com/v1")]
    [InlineData("ftp://example.com")]
    [InlineData("https://user:secret@example.com")]
    public void IsAcceptable_refuses_other_addresses(string? endpoint)
    {
        // Arrange

        // Act
        var acceptable = AiEndpoint.IsAcceptable(endpoint);

        // Assert
        acceptable.Should().BeFalse("la clé ne doit pas partir en clair sur le réseau");
    }

    [Fact]
    public void Presets_have_unique_ids_acceptable_endpoints_and_no_model()
    {
        // Arrange

        // Act
        var presets = AiPresets.All;

        // Assert
        presets.Select(preset => preset.Id).Should().OnlyHaveUniqueItems().And.NotContain(AiPresets.CustomId);
        presets.Should().OnlyContain(preset => AiEndpoint.IsAcceptable(preset.Endpoint));
        AiPresets.Find("openai").Should().NotBeNull();
        AiPresets.Find("inconnu").Should().BeNull();
    }
}
