using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class ChangelogParserTests
{
    private const string Sample = """
        # Journal des changements

        Introduction ignorée.

        ## [Non publié]

        ### Ajouté

        - Première **nouveauté** avec `code`.
        - Deuxième, voir [la page](https://exemple.fr/page).

        ### Corrigé

        - Un correctif.

        ## [1.2.0] - 2026-12-01

        ### Modifié

        - Un changement écrit
          sur deux lignes.

        ## Liens

        - Ne doit pas être lu.
        """;

    [Fact]
    public void Parse_reads_each_release_with_its_version_and_date()
    {
        // Arrange
        // Act
        var releases = ChangelogParser.Parse(Sample);

        // Assert
        releases.Select(r => r.Version).Should().Equal("Non publié", "1.2.0");
        releases[0].IsUnreleased.Should().BeTrue();
        releases[0].Date.Should().BeNull();
        releases[1].IsUnreleased.Should().BeFalse();
        releases[1].Date.Should().Be("2026-12-01");
    }

    [Fact]
    public void Parse_groups_items_by_section_in_order()
    {
        // Arrange
        // Act
        var unreleased = ChangelogParser.Parse(Sample)[0];

        // Assert
        unreleased.Sections.Select(s => s.Title).Should().Equal("Ajouté", "Corrigé");
        unreleased.Sections[0].Items.Should().HaveCount(2);
        unreleased.Sections[1].Items.Should().Equal("Un correctif.");
    }

    [Fact]
    public void Parse_removes_markdown_markup_from_items()
    {
        // Arrange
        // Act
        var items = ChangelogParser.Parse(Sample)[0].Sections[0].Items;

        // Assert
        items.Should().Equal("Première nouveauté avec code.", "Deuxième, voir la page.");
    }

    [Fact]
    public void Parse_joins_an_item_written_on_several_lines()
    {
        // Arrange
        // Act
        var items = ChangelogParser.Parse(Sample)[1].Sections[0].Items;

        // Assert
        items.Should().Equal("Un changement écrit sur deux lignes.");
    }

    [Fact]
    public void Parse_ignores_what_is_not_a_release()
    {
        // Arrange
        // Act
        var releases = ChangelogParser.Parse(Sample);

        // Assert
        releases.SelectMany(r => r.Sections).SelectMany(s => s.Items).Should().NotContain(item => item.Contains("Ne doit pas"));
    }

    [Fact]
    public void Parse_accepts_windows_line_endings()
    {
        // Arrange
        var text = Sample.Replace("\n", "\r\n");

        // Act
        var releases = ChangelogParser.Parse(text);

        // Assert
        releases.Should().HaveCount(2);
        releases[0].Sections[1].Items.Should().Equal("Un correctif.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Juste du texte.")]
    public void Parse_returns_nothing_for_a_file_without_releases(string text)
    {
        // Arrange
        // Act
        var releases = ChangelogParser.Parse(text);

        // Assert
        releases.Should().BeEmpty();
    }

    [Fact]
    public void Parse_skips_a_section_without_items()
    {
        // Arrange
        var text = "## [1.0.0] - 2026-01-01\n\n### Ajouté\n\n### Corrigé\n\n- Un correctif.\n";

        // Act
        var release = ChangelogParser.Parse(text).Single();

        // Assert
        release.Sections.Select(s => s.Title).Should().Equal("Corrigé");
    }
}
