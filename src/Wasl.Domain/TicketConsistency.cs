namespace Wasl.Domain;

/// <summary>
/// Écarts entre les montants d'un ticket (RG-02, US-015). Un écart est <c>total TTC − ce qui devrait le former</c>, en centimes ;
/// null quand la comparaison n'est pas possible (pas de lignes, HT ou TVA absent).
/// </summary>
/// <param name="LinesGapCents">Total TTC moins la somme des lignes (remises de ligne déjà retranchées), remise globale du ticket admise.</param>
/// <param name="TaxGapCents">Total TTC moins (total HT + TVA), remise globale du ticket admise (bon de réduction non répercuté sur la TVA).</param>
public sealed record TicketCheck(long? LinesGapCents, long? TaxGapCents)
{
    public bool LinesDiffer => LinesGapCents is { } gap && Math.Abs(gap) > TicketConsistency.ToleranceCents;

    public bool TaxDiffers => TaxGapCents is { } gap && Math.Abs(gap) > TicketConsistency.ToleranceCents;

    /// <summary>Le ticket est « à vérifier » tant qu'un des écarts dépasse la tolérance.</summary>
    public bool NeedsReview => LinesDiffer || TaxDiffers;
}

/// <summary>Calcul des écarts d'un ticket. Rien n'est stocké : l'état « à vérifier » se déduit des montants, donc disparaît dès que l'écart est corrigé.</summary>
public static class TicketConsistency
{
    /// <summary>Tolérance de 0,02 € (RG-02), en centimes.</summary>
    public const long ToleranceCents = 2;

    /// <param name="totalCents">Total TTC.</param>
    /// <param name="linesCents">Somme des lignes ; null s'il n'y a pas de ligne ou si l'une est incalculable.</param>
    /// <param name="totalDiscountCents">Remise totale du ticket : si elle explique mieux l'écart, elle est admise (remise globale, RG-03).</param>
    public static TicketCheck Check(long totalCents, long? linesCents, long? totalDiscountCents, long? excludingTaxCents, long? taxCents)
    {
        long? linesGap = null;
        if (linesCents is { } lines)
        {
            linesGap = totalCents - lines;
            if (totalDiscountCents is > 0)
            {
                var withDiscount = totalCents - (lines - totalDiscountCents.Value);
                if (Math.Abs(withDiscount) < Math.Abs(linesGap.Value))
                {
                    linesGap = withDiscount;
                }
            }
        }

        // Un bon de réduction ou un coupon se déduit du total sans changer les bases de TVA imprimées : le même écart s'admet côté TVA.
        long? taxGap = null;
        if (excludingTaxCents is { } excluding && taxCents is { } tax)
        {
            taxGap = totalCents - (excluding + tax);
            if (totalDiscountCents is > 0)
            {
                var withDiscount = totalCents + totalDiscountCents.Value - (excluding + tax);
                if (Math.Abs(withDiscount) < Math.Abs(taxGap.Value))
                {
                    taxGap = withDiscount;
                }
            }
        }

        return new TicketCheck(linesGap, taxGap);
    }

    /// <summary>Vérifie un achat enregistré. Un achat sans ticket n'est jamais « à vérifier » (son écart de lignes reste informatif, US-007).</summary>
    public static TicketCheck Check(Receipt receipt)
    {
        if (receipt.Ticket is not { } ticket)
        {
            return new TicketCheck(null, null);
        }

        long? lines = receipt.Items.Count > 0 ? receipt.Items.Sum(item => item.LineTotalCents) : null;
        return Check(receipt.TotalCents, lines, ticket.TotalDiscountCents, ticket.TotalExcludingTaxCents, ticket.TaxCents);
    }
}
