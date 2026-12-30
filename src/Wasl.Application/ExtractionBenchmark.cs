using System.Globalization;
using System.Text;

namespace Wasl.Application;

/// <summary>Seuils de décision du jalon de faisabilité (US-013), à confirmer par l'utilisateur.</summary>
public static class BenchmarkThresholds
{
    /// <summary>Part minimale de lignes exactes.</summary>
    public const double MinLinesExactRate = 0.90;

    /// <summary>Durée moyenne maximale par ticket.</summary>
    public static readonly TimeSpan MaxMeanDuration = TimeSpan.FromMinutes(2);
}

/// <summary>Tarif d'un modèle, saisi par l'utilisateur (les prix changent : rien n'est préenregistré).</summary>
public sealed record ModelPricing(decimal InputPerMillionTokens, decimal OutputPerMillionTokens, string Currency)
{
    public decimal Cost(ExtractionUsage usage) =>
        (usage.InputTokens * InputPerMillionTokens + usage.OutputTokens * OutputPerMillionTokens) / 1_000_000m;
}

/// <summary>Une extraction d'un ticket de test par un modèle, avec sa durée et sa comparaison à la référence.</summary>
public sealed record TicketRun(string Ticket, ExtractionResult Result, TimeSpan Duration, TicketComparison Comparison);

/// <summary>Mesures d'un modèle sur l'ensemble des tickets de test.</summary>
public sealed record ModelSummary(
    string Name,
    string Model,
    int Tickets,
    int Extracted,
    int Retried,
    int LinesExpected,
    int LinesReturned,
    int LinesExact,
    int TicketsTotalsExact,
    int TicketsWithoutCorrection,
    TimeSpan MeanDuration,
    TimeSpan MaxDuration,
    long InputTokens,
    long OutputTokens,
    decimal? TotalCost,
    string? Currency)
{
    /// <summary>Lignes exactes sur le plus grand du nombre de lignes attendues et lues : pénalise les lignes manquantes comme les lignes inventées.</summary>
    public double LinesExactRate
    {
        get
        {
            var denominator = TotalLinesCounted;
            return denominator == 0 ? 1 : (double)LinesExact / denominator;
        }
    }

    /// <summary>Dénominateur du taux de lignes exactes.</summary>
    public int TotalLinesCounted { get; init; }

    public double ExtractedRate => Tickets == 0 ? 0 : (double)Extracted / Tickets;

    public double TotalsExactRate => Tickets == 0 ? 0 : (double)TicketsTotalsExact / Tickets;

    public double WithoutCorrectionRate => Tickets == 0 ? 0 : (double)TicketsWithoutCorrection / Tickets;

    public decimal? CostPerTicket => TotalCost is { } cost && Tickets > 0 ? cost / Tickets : null;

    /// <summary>Atteint le seuil de décision : assez de lignes exactes, et assez rapide.</summary>
    public bool MeetsThreshold =>
        Tickets > 0 && LinesExactRate >= BenchmarkThresholds.MinLinesExactRate && MeanDuration < BenchmarkThresholds.MaxMeanDuration;

    public static ModelSummary From(string name, string model, IReadOnlyList<TicketRun> runs, ModelPricing? pricing)
    {
        var counted = runs.Sum(run => Math.Max(run.Comparison.LinesExpected, run.Comparison.LinesReturned));
        var usage = runs.Aggregate(ExtractionUsage.None, (sum, run) => sum + run.Result.Usage);
        var durations = runs.Select(run => run.Duration).ToList();

        return new ModelSummary(
            name,
            model,
            runs.Count,
            runs.Count(run => run.Result.IsSuccess),
            runs.Count(run => run.Result.Attempts > 1),
            runs.Sum(run => run.Comparison.LinesExpected),
            runs.Sum(run => run.Comparison.LinesReturned),
            runs.Sum(run => run.Comparison.LinesExact),
            runs.Count(run => run.Comparison.TotalsExact),
            runs.Count(run => run.Comparison.NeedsNoCorrection),
            durations.Count == 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)durations.Average(duration => duration.Ticks)),
            durations.Count == 0 ? TimeSpan.Zero : durations.Max(),
            usage.InputTokens,
            usage.OutputTokens,
            pricing?.Cost(usage),
            pricing?.Currency)
        {
            TotalLinesCounted = counted,
        };
    }
}

/// <summary>Écrit le rapport de mesure en Markdown : tableau comparatif, décision, puis le détail des écarts par ticket.</summary>
public static class BenchmarkReport
{
    public static string Build(DateTimeOffset when, IReadOnlyList<(ModelSummary Summary, IReadOnlyList<TicketRun> Runs)> models)
    {
        var text = new StringBuilder();
        var culture = CultureInfo.InvariantCulture;
        text.AppendLine($"# Mesure de la qualité d'extraction du {when.ToString("yyyy-MM-dd HH:mm", culture)}");
        text.AppendLine();
        text.AppendLine($"Version du prompt : {ExtractionSchema.PromptVersion}. Seuil : au moins {Percent(BenchmarkThresholds.MinLinesExactRate, 0)} de lignes exactes et moins de {BenchmarkThresholds.MaxMeanDuration.TotalMinutes.ToString("0", culture)} minutes par ticket en moyenne.");
        text.AppendLine();
        text.AppendLine("| Modèle | Tickets | Lus | Relancés | Lignes exactes | Totaux exacts | Sans correction | Durée moyenne | Durée max | Coût par ticket | Seuil |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var (summary, _) in models)
        {
            text.AppendLine(string.Join(" | ", new[]
            {
                $"| {summary.Name} ({summary.Model})",
                summary.Tickets.ToString(culture),
                $"{summary.Extracted} ({Percent(summary.ExtractedRate, 0)})",
                summary.Retried.ToString(culture),
                $"{summary.LinesExact}/{summary.TotalLinesCounted} ({Percent(summary.LinesExactRate, 1)})",
                $"{summary.TicketsTotalsExact} ({Percent(summary.TotalsExactRate, 0)})",
                $"{summary.TicketsWithoutCorrection} ({Percent(summary.WithoutCorrectionRate, 0)})",
                Seconds(summary.MeanDuration),
                Seconds(summary.MaxDuration),
                Cost(summary),
                summary.MeetsThreshold ? "atteint" : "non atteint",
            }) + " |");
        }

        text.AppendLine();
        text.AppendLine("Lignes exactes : lignes identiques à la saisie (nom, quantité, prix unitaire, remise) sur le plus grand du nombre de lignes attendues et lues. Sans correction : enseigne, date, totaux, paiements et lignes tous exacts.");
        text.AppendLine();

        foreach (var (summary, runs) in models)
        {
            text.AppendLine($"## {summary.Name}");
            text.AppendLine();
            text.AppendLine($"Jetons : {summary.InputTokens} en entrée, {summary.OutputTokens} en sortie.");
            text.AppendLine();
            foreach (var run in runs)
            {
                var status = run.Result.IsSuccess ? (run.Comparison.NeedsNoCorrection ? "exact" : "à corriger") : $"échec ({run.Result.Status})";
                text.AppendLine($"- **{run.Ticket}** : {status}, {Seconds(run.Duration)}, {run.Result.Attempts} appel(s)");
                foreach (var difference in run.Comparison.Differences)
                {
                    text.AppendLine($"  - {difference}");
                }
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    private static string Percent(double rate, int decimals) =>
        (rate * 100).ToString("F" + decimals, CultureInfo.InvariantCulture) + " %";

    private static string Seconds(TimeSpan duration) =>
        duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";

    private static string Cost(ModelSummary summary) =>
        summary.CostPerTicket is { } cost ? $"{cost.ToString("0.0000", CultureInfo.InvariantCulture)} {summary.Currency}" : "non renseigné";
}
