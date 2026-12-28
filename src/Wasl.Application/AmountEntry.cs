using Wasl.Domain;

namespace Wasl.Application;

/// <summary>
/// Montant en cours de frappe sur le pavé numérique (US-062). Valeur immuable : chaque touche renvoie un nouveau montant.
/// Une touche refusée (troisième décimale, montant au-dessus du maximum, deuxième virgule) laisse le montant tel quel.
/// </summary>
public sealed record AmountEntry
{
    private readonly string _text;

    private AmountEntry(string text) => _text = text;

    /// <summary>Rien n'est encore tapé.</summary>
    public static AmountEntry Empty { get; } = new(string.Empty);

    /// <summary>Montant déjà connu, par exemple pour reprendre un achat existant.</summary>
    public static AmountEntry FromCents(long cents)
    {
        if (cents <= 0)
        {
            return Empty;
        }

        var text = $"{cents / 100}";
        var remainder = cents % 100;
        return new AmountEntry(remainder == 0 ? text : $"{text},{remainder:00}".TrimEnd('0'));
    }

    /// <summary>Texte affiché, à la française : « 10,03 », « 0 » quand rien n'est tapé, « 12, » juste après la virgule.</summary>
    public string Text => _text.Length == 0 ? "0" : _text;

    /// <summary>Montant en centimes.</summary>
    public long Cents
    {
        get
        {
            if (_text.Length == 0)
            {
                return 0;
            }

            var separator = _text.IndexOf(',');
            var integerPart = separator < 0 ? _text : _text[..separator];
            var decimalPart = separator < 0 ? string.Empty : _text[(separator + 1)..];
            var euros = integerPart.Length == 0 ? 0 : long.Parse(integerPart, System.Globalization.CultureInfo.InvariantCulture);
            var cents = decimalPart.Length == 0 ? 0 : long.Parse(decimalPart.PadRight(2, '0'), System.Globalization.CultureInfo.InvariantCulture);
            return euros * 100 + cents;
        }
    }

    public bool IsEmpty => Cents == 0;

    /// <summary>Touche chiffre : '0' à '9'.</summary>
    public AmountEntry Digit(char digit)
    {
        if (digit is < '0' or > '9')
        {
            return this;
        }

        var separator = _text.IndexOf(',');
        string next;
        if (separator >= 0)
        {
            if (_text.Length - separator - 1 >= 2)
            {
                return this;
            }

            next = _text + digit;
        }
        else if (_text == "0")
        {
            // Pas de zéro en tête : « 0 » puis « 5 » donne « 5 ».
            next = digit.ToString();
        }
        else
        {
            next = _text + digit;
        }

        return With(next);
    }

    /// <summary>Touche virgule. Sans chiffre devant, elle écrit « 0, ».</summary>
    public AmountEntry Comma()
    {
        if (_text.Contains(','))
        {
            return this;
        }

        return With(_text.Length == 0 ? "0," : _text + ",");
    }

    /// <summary>Touche effacer : enlève le dernier caractère tapé.</summary>
    public AmountEntry Backspace() => _text.Length == 0 ? this : new AmountEntry(_text[..^1]);

    // Un montant au-dessus du maximum accepté par l'application est refusé dès la frappe.
    private AmountEntry With(string next)
    {
        var candidate = new AmountEntry(next);
        return candidate.Cents > Money.MaxTotalCents ? this : candidate;
    }
}
