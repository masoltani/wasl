using System.Text;

namespace Wasl.Application;

/// <summary>Comparaison de textes sans tenir compte de la casse ni des accents (« Pâtes » trouve « pates »).</summary>
public static class TextSearch
{
    /// <summary>
    /// Minuscules, accents français retirés, espaces réduits. Écrit à la main plutôt qu'avec la normalisation Unicode,
    /// qui n'est pas garantie dans le navigateur selon la configuration des données de langue.
    /// </summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var previousWasSpace = true;
        foreach (var raw in text.Trim())
        {
            if (char.IsWhiteSpace(raw))
            {
                if (!previousWasSpace)
                {
                    builder.Append(' ');
                    previousWasSpace = true;
                }

                continue;
            }

            previousWasSpace = false;
            var character = char.ToLowerInvariant(raw);
            switch (character)
            {
                case 'à' or 'á' or 'â' or 'ã' or 'ä' or 'å':
                    builder.Append('a');
                    break;
                case 'ç':
                    builder.Append('c');
                    break;
                case 'è' or 'é' or 'ê' or 'ë':
                    builder.Append('e');
                    break;
                case 'ì' or 'í' or 'î' or 'ï':
                    builder.Append('i');
                    break;
                case 'ñ':
                    builder.Append('n');
                    break;
                case 'ò' or 'ó' or 'ô' or 'õ' or 'ö':
                    builder.Append('o');
                    break;
                case 'ù' or 'ú' or 'û' or 'ü':
                    builder.Append('u');
                    break;
                case 'ý' or 'ÿ':
                    builder.Append('y');
                    break;
                case 'œ':
                    builder.Append("oe");
                    break;
                case 'æ':
                    builder.Append("ae");
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>Vrai si chaque mot de la recherche apparaît dans le texte (dans n'importe quel ordre).</summary>
    public static bool ContainsAllWords(string? text, string? query)
    {
        var haystack = Normalize(text);
        var words = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && words.All(word => haystack.Contains(word, StringComparison.Ordinal));
    }
}
