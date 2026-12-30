using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class ExtractionBenchmarkTests
{
    private static ExtractedReceipt Truth() => new()
    {
        Header = new ExtractedHeader { Store = "X", TotalCents = 200 },
        Items = [new ExtractedItem { TechnicalName = "A", Quantity = 1, UnitPriceCents = 100 }, new ExtractedItem { TechnicalName = "B", Quantity = 1, UnitPriceCents = 100 }],
        Payments = [new ExtractedPayment { AmountCents = 200 }],
    };

    private static TicketRun Run(string name, ExtractionResult result, double seconds, TicketComparison comparison) =>
        new(name, result, TimeSpan.FromSeconds(seconds), comparison);

    private static TicketRun Perfect(string name, double seconds = 10, int attempts = 1, long input = 1000, long output = 200) =>
        Run(name,
            new ExtractionResult { Status = ExtractionStatus.Success, Receipt = Truth(), Attempts = attempts, Usage = new ExtractionUsage(input, output) },
            seconds,
            ExtractionComparer.Compare(Truth(), Truth()));

    private static TicketRun Failed(string name, double seconds = 30) =>
        Run(name,
            new ExtractionResult { Status = ExtractionStatus.InvalidResponse, Attempts = 2, Usage = new ExtractionUsage(2000, 100) },
            seconds,
            ExtractionComparer.CompareFailed(Truth()));

    [Fact]
    public void From_computes_the_measures_of_the_story()
    {
        // Arrange
        var half = Truth();
        half.Items!.RemoveAt(1);
        var runs = new[]
        {
            Perfect("t1", 10),
            Run("t2", new ExtractionResult { Status = ExtractionStatus.Success, Receipt = half, Attempts = 2, Usage = new ExtractionUsage(3000, 400) }, 20, ExtractionComparer.Compare(Truth(), half)),
            Failed("t3", 30),
        };

        // Act
        var summary = ModelSummary.From("Modèle A", "m-a", runs, new ModelPricing(2m, 10m, "EUR"));

        // Assert
        summary.Tickets.Should().Be(3);
        summary.Extracted.Should().Be(2);
        summary.Retried.Should().Be(2);
        summary.LinesExpected.Should().Be(6);
        summary.LinesExact.Should().Be(3);
        summary.TotalLinesCounted.Should().Be(6);
        summary.LinesExactRate.Should().BeApproximately(0.5, 0.0001);
        summary.TicketsWithoutCorrection.Should().Be(1);
        summary.TicketsTotalsExact.Should().Be(2);
        summary.MeanDuration.Should().Be(TimeSpan.FromSeconds(20));
        summary.MaxDuration.Should().Be(TimeSpan.FromSeconds(30));
        (summary.InputTokens, summary.OutputTokens).Should().Be((6000L, 700L));
        summary.TotalCost.Should().Be(0.019m);
        summary.CostPerTicket!.Value.Should().BeApproximately(0.019m / 3, 0.0000001m);
        summary.MeetsThreshold.Should().BeFalse();
    }

    [Fact]
    public void MeetsThreshold_needs_both_enough_exact_lines_and_a_fast_enough_model()
    {
        // Arrange
        var good = Enumerable.Range(1, 10).Select(index => Perfect($"t{index}", 20)).ToList();
        var slow = Enumerable.Range(1, 10).Select(index => Perfect($"t{index}", 150)).ToList();

        // Act
        var fast = ModelSummary.From("A", "a", good, null);
        var tooSlow = ModelSummary.From("B", "b", slow, null);

        // Assert
        fast.LinesExactRate.Should().Be(1);
        fast.MeetsThreshold.Should().BeTrue();
        tooSlow.MeetsThreshold.Should().BeFalse();
    }

    [Fact]
    public void MeetsThreshold_is_false_without_any_ticket()
    {
        // Arrange

        // Act
        var summary = ModelSummary.From("A", "a", [], null);

        // Assert
        summary.MeetsThreshold.Should().BeFalse();
        summary.TotalCost.Should().BeNull();
        summary.CostPerTicket.Should().BeNull();
    }

    [Fact]
    public void Cost_is_not_estimated_without_pricing()
    {
        // Arrange

        // Act
        var summary = ModelSummary.From("A", "a", [Perfect("t1")], null);

        // Assert
        summary.TotalCost.Should().BeNull();
    }

    [Fact]
    public void Pricing_converts_tokens_per_million_into_a_cost()
    {
        // Arrange
        var pricing = new ModelPricing(3m, 15m, "USD");

        // Act
        var cost = pricing.Cost(new ExtractionUsage(1_000_000, 200_000));

        // Assert
        cost.Should().Be(6m);
    }

    [Fact]
    public void Report_compares_the_models_and_lists_the_differences_in_invariant_format()
    {
        // Arrange
        var half = Truth();
        half.Items!.RemoveAt(1);
        var runsA = new[] { Perfect("ticket-1", 12.5), Failed("ticket-2") };
        var runsB = new[] { Run("ticket-1", new ExtractionResult { Status = ExtractionStatus.Success, Receipt = half, Attempts = 1 }, 8, ExtractionComparer.Compare(Truth(), half)) };
        var models = new (ModelSummary, IReadOnlyList<TicketRun>)[]
        {
            (ModelSummary.From("Alpha", "m-a", runsA, new ModelPricing(1m, 1m, "EUR")), runsA),
            (ModelSummary.From("Beta", "m-b", runsB, null), runsB),
        };

        // Act
        var markdown = BenchmarkReport.Build(new DateTimeOffset(2026, 12, 29, 9, 30, 0, TimeSpan.Zero), models);

        // Assert
        markdown.Should().Contain("# Mesure de la qualité d'extraction du 2026-12-29 09:30");
        markdown.Should().Contain("| Alpha (m-a) |").And.Contain("| Beta (m-b) |");
        markdown.Should().Contain("90 %").And.Contain("2 minutes");
        markdown.Should().Contain("non renseigné", "Beta n'a pas de tarif");
        markdown.Should().Contain("0.0017 EUR");
        markdown.Should().Contain("- **ticket-1** : exact, 12.5 s, 1 appel(s)");
        markdown.Should().Contain("- **ticket-2** : échec (InvalidResponse)");
        markdown.Should().Contain("ligne attendue sans correspondance exacte : B");
        markdown.Should().Contain("non atteint");
    }
}
