using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class TextSearchTests
{
    [Theory]
    [InlineData("  PÂTES   Coquillettes ", "pates coquillettes")]
    [InlineData("Lait demi-écrémé 1 L", "lait demi-ecreme 1 l")]
    [InlineData("Œuf", "oeuf")]
    [InlineData("Crème fraîche çà et là", "creme fraiche ca et la")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Normalize_lowers_case_removes_accents_and_collapses_spaces(string? input, string expected)
    {
        // Arrange
        // Act
        var result = TextSearch.Normalize(input);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Pâtes coquillettes 500 g", "pate coq", true)]
    [InlineData("Pâtes coquillettes 500 g", "500 PATES", true)]
    [InlineData("Pâtes coquillettes 500 g", "spaghetti", false)]
    [InlineData("Pâtes coquillettes 500 g", "pates spaghetti", false)]
    [InlineData("Pâtes coquillettes 500 g", "", false)]
    [InlineData("Pâtes coquillettes 500 g", null, false)]
    [InlineData(null, "pates", false)]
    public void ContainsAllWords_needs_every_word_of_the_query(string? text, string? query, bool expected)
    {
        // Arrange
        // Act
        var result = TextSearch.ContainsAllWords(text, query);

        // Assert
        result.Should().Be(expected);
    }
}
