using System.Reflection;
using Wasl.Application;

namespace Wasl.UI.Resources;

/// <summary>Journal des nouveautés embarqué dans l'application (le <c>CHANGELOG.md</c> du dépôt).</summary>
public static class ChangelogSource
{
    public static IReadOnlyList<ChangelogRelease> Load()
    {
        using var stream = typeof(ChangelogSource).Assembly.GetManifestResourceStream("CHANGELOG.md");
        if (stream is null)
        {
            return [];
        }

        using var reader = new StreamReader(stream);
        return ChangelogParser.Parse(reader.ReadToEnd());
    }
}
