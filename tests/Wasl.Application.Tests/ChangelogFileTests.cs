using System.Text.RegularExpressions;
using AwesomeAssertions;
using Wasl.Domain;

namespace Wasl.Application.Tests;

/// <summary>Contrôles du vrai <c>CHANGELOG.md</c> : il est la source unique de la version et des nouveautés affichées.</summary>
public class ChangelogFileTests
{
    private static IReadOnlyList<ChangelogRelease> LoadReleases()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CHANGELOG.md")))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull("le CHANGELOG.md du dépôt doit se trouver au-dessus du dossier des tests");
        return ChangelogParser.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "CHANGELOG.md")));
    }

    [Fact]
    public void The_app_version_is_the_latest_version_of_the_changelog()
    {
        // Arrange
        var releases = LoadReleases();

        // Act
        var latest = releases.First(release => !release.IsUnreleased).Version;

        // Assert
        AppInfo.Version.Should().Be(latest, "Directory.Build.props lit la version dans CHANGELOG.md : un seul endroit à modifier");
    }

    [Fact]
    public void Versions_are_numbered_and_strictly_decreasing_from_top_to_bottom()
    {
        // Arrange
        var versions = LoadReleases().Where(release => !release.IsUnreleased).Select(release => release.Version).ToList();

        // Act
        var parsed = versions.Select(version => Version.TryParse(version, out var value) ? value : null).ToList();

        // Assert
        parsed.Should().NotContainNulls();
        versions.Should().OnlyContain(version => Regex.IsMatch(version, @"^\d+\.\d+\.\d+$"));
        parsed.Zip(parsed.Skip(1), (newer, older) => newer! > older!).Should().OnlyContain(ok => ok);
    }

    [Fact]
    public void Every_version_has_at_least_one_entry()
    {
        // Arrange
        var releases = LoadReleases();

        // Act
        var empty = releases.Where(release => release.Sections.Count == 0).Select(release => release.Version).ToList();

        // Assert
        empty.Should().BeEmpty();
    }

    [Fact]
    public void Entries_speak_to_the_end_user_and_never_mention_stories_or_bug_numbers()
    {
        // Arrange
        var entries = LoadReleases().SelectMany(release => release.Sections).SelectMany(section => section.Items).ToList();

        // Act
        var technical = entries.Where(entry => Regex.IsMatch(entry, @"\b(US|BUG|FIX)-?\d+\b")).ToList();

        // Assert
        technical.Should().BeEmpty();
    }
}
