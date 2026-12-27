using System.Text.RegularExpressions;

namespace Wasl.Application;

/// <summary>Une rubrique d'une version (« Ajouté », « Corrigé »...) et ses puces.</summary>
public sealed record ChangelogSection(string Title, IReadOnlyList<string> Items);

/// <summary>Une version du journal. <see cref="Version"/> vaut « Non publié » pour les changements pas encore livrés.</summary>
public sealed record ChangelogRelease(string Version, string? Date, bool IsUnreleased, IReadOnlyList<ChangelogSection> Sections);

/// <summary>
/// Lit <c>CHANGELOG.md</c> (format Keep a Changelog) : « ## [version] - date », « ### Rubrique », puces « - texte ».
/// Le texte des puces est rendu sans balisage Markdown. Tout ce qui ne suit pas ce format est ignoré.
/// </summary>
public static partial class ChangelogParser
{
    [GeneratedRegex(@"^##\s+\[(?<version>[^\]]+)\](?:\s*-\s*(?<date>\S+))?\s*$")]
    private static partial Regex ReleaseHeading();

    [GeneratedRegex(@"^###\s+(?<title>.+?)\s*$")]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"^-\s+(?<text>.+)$")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"\[(?<label>[^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();

    public const string UnreleasedName = "Non publié";

    public static IReadOnlyList<ChangelogRelease> Parse(string markdown)
    {
        var releases = new List<ChangelogRelease>();
        string? version = null;
        string? date = null;
        var sections = new List<ChangelogSection>();
        string? sectionTitle = null;
        var items = new List<string>();

        void CloseSection()
        {
            if (sectionTitle is not null && items.Count > 0)
            {
                sections.Add(new ChangelogSection(sectionTitle, items.ToList()));
            }

            sectionTitle = null;
            items.Clear();
        }

        void CloseRelease()
        {
            CloseSection();
            if (version is not null)
            {
                releases.Add(new ChangelogRelease(version, date, version.Equals(UnreleasedName, StringComparison.OrdinalIgnoreCase), sections.ToList()));
            }

            version = null;
            date = null;
            sections.Clear();
        }

        foreach (var rawLine in markdown.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (ReleaseHeading().Match(line) is { Success: true } release)
            {
                CloseRelease();
                version = release.Groups["version"].Value.Trim();
                date = release.Groups["date"].Success ? release.Groups["date"].Value : null;
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                // Un titre de niveau 2 qui n'est pas une version termine la version en cours.
                CloseRelease();
            }
            else if (version is not null && SectionHeading().Match(line) is { Success: true } section)
            {
                CloseSection();
                sectionTitle = section.Groups["title"].Value;
            }
            else if (sectionTitle is not null && Bullet().Match(line) is { Success: true } bullet)
            {
                items.Add(StripMarkdown(bullet.Groups["text"].Value));
            }
            else if (sectionTitle is not null && items.Count > 0 && line.StartsWith("  ", StringComparison.Ordinal) && line.Trim().Length > 0)
            {
                // Suite d'une puce écrite sur plusieurs lignes.
                items[^1] = items[^1] + " " + StripMarkdown(line.Trim());
            }
        }

        CloseRelease();
        return releases;
    }

    private static string StripMarkdown(string text) =>
        Link().Replace(text, "${label}").Replace("`", string.Empty).Replace("**", string.Empty);
}
