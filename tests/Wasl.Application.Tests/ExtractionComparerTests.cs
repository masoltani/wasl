using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class ExtractionComparerTests
{
    private static ExtractedReceipt Ticket() => new()
    {
        Header = new ExtractedHeader
        {
            PurchasedAt = "2026-12-05T17:42:00+01:00",
            Store = "Carrefour",
            TotalCents = 1470,
            TotalExcludingTaxCents = 1300,
            TaxCents = 170,
            LoyaltyBalanceCents = 1240,
        },
        Items =
        [
            new ExtractedItem { TechnicalName = "LAIT XD2S 1L", Quantity = 6, UnitPriceCents = 105 },
            new ExtractedItem { TechnicalName = "YAOURT", Quantity = 2, UnitPriceCents = 420, DiscountCents = 0 },
        ],
        Payments = [new ExtractedPayment { Method = "Carte bancaire", AmountCents = 1470 }],
    };

    [Fact]
    public void Compare_finds_nothing_to_correct_on_an_identical_ticket()
    {
        // Arrange
        var expected = Ticket();
        var actual = Ticket();

        // Act
        var comparison = ExtractionComparer.Compare(expected, actual);

        // Assert
        comparison.NeedsNoCorrection.Should().BeTrue();
        comparison.LinesExact.Should().Be(2);
        comparison.Differences.Should().BeEmpty();
    }

    [Fact]
    public void Compare_ignores_accents_case_line_order_a_missing_discount_and_the_payment_name()
    {
        // Arrange
        var expected = Ticket();
        var actual = Ticket();
        actual.Items!.Reverse();
        actual.Items[1].TechnicalName = "lait  xd2s 1l";
        actual.Items[0].DiscountCents = null;
        actual.Payments![0].Method = "CB";
        actual.Header!.Store = "CARREFOUR";

        // Act
        var comparison = ExtractionComparer.Compare(expected, actual);

        // Assert
        comparison.NeedsNoCorrection.Should().BeTrue();
    }

    [Fact]
    public void Compare_counts_a_wrong_price_as_a_missing_line_and_an_extra_line()
    {
        // Arrange
        var actual = Ticket();
        actual.Items![0].UnitPriceCents = 150;

        // Act
        var comparison = ExtractionComparer.Compare(Ticket(), actual);

        // Assert
        comparison.LinesExpected.Should().Be(2);
        comparison.LinesReturned.Should().Be(2);
        comparison.LinesExact.Should().Be(1);
        comparison.AllLinesExact.Should().BeFalse();
        comparison.NeedsNoCorrection.Should().BeFalse();
        comparison.Differences.Should().HaveCount(2);
    }

    [Fact]
    public void Compare_penalizes_invented_lines_and_missing_lines()
    {
        // Arrange
        var invented = Ticket();
        invented.Items!.Add(new ExtractedItem { TechnicalName = "INVENTÉ", Quantity = 1, UnitPriceCents = 99 });
        var missing = Ticket();
        missing.Items!.RemoveAt(1);

        // Act
        var withExtra = ExtractionComparer.Compare(Ticket(), invented);
        var withLoss = ExtractionComparer.Compare(Ticket(), missing);

        // Assert
        (withExtra.LinesExact, withExtra.LinesReturned, withExtra.AllLinesExact).Should().Be((2, 3, false));
        (withLoss.LinesExact, withLoss.LinesReturned, withLoss.AllLinesExact).Should().Be((1, 1, false));
    }

    [Fact]
    public void Compare_does_not_match_two_expected_lines_with_the_same_extracted_line()
    {
        // Arrange
        var expected = Ticket();
        expected.Items = [new ExtractedItem { TechnicalName = "PAIN", Quantity = 1, UnitPriceCents = 100 }, new ExtractedItem { TechnicalName = "PAIN", Quantity = 1, UnitPriceCents = 100 }];
        var actual = Ticket();
        actual.Items = [new ExtractedItem { TechnicalName = "PAIN", Quantity = 1, UnitPriceCents = 100 }];

        // Act
        var comparison = ExtractionComparer.Compare(expected, actual);

        // Assert
        comparison.LinesExact.Should().Be(1);
    }

    [Fact]
    public void Compare_flags_each_wrong_total()
    {
        // Arrange
        var actual = Ticket();
        actual.Header!.TotalCents = 1407;
        actual.Header.TaxCents = null;
        actual.Header.TotalDiscountCents = 50;

        // Act
        var comparison = ExtractionComparer.Compare(Ticket(), actual);

        // Assert
        comparison.TotalsExact.Should().BeFalse();
        comparison.Differences.Should().Contain(difference => difference.StartsWith("total TTC"))
            .And.Contain(difference => difference.StartsWith("TVA"))
            .And.Contain(difference => difference.StartsWith("remise totale"));
    }

    [Fact]
    public void Compare_treats_a_missing_total_discount_as_zero()
    {
        // Arrange
        var expected = Ticket();
        expected.Header!.TotalDiscountCents = 0;

        // Act
        var comparison = ExtractionComparer.Compare(expected, Ticket());

        // Assert
        comparison.TotalsExact.Should().BeTrue();
    }

    [Theory]
    [InlineData("2026-12-05T17:42:30+01:00", true)]
    [InlineData("2026-12-05T17:42:00", true)]
    [InlineData("2026-12-05T17:43:00+01:00", false)]
    [InlineData("2026-12-06T17:42:00+01:00", false)]
    [InlineData(null, false)]
    public void Compare_checks_the_date_to_the_minute_on_the_printed_clock_time(string? read, bool exact)
    {
        // Arrange
        var actual = Ticket();
        actual.Header!.PurchasedAt = read;

        // Act
        var comparison = ExtractionComparer.Compare(Ticket(), actual);

        // Assert
        comparison.DateExact.Should().Be(exact);
    }

    [Fact]
    public void Compare_checks_payment_amounts_whatever_their_order()
    {
        // Arrange
        var expected = Ticket();
        expected.Payments = [new ExtractedPayment { AmountCents = 970 }, new ExtractedPayment { AmountCents = 500 }];
        var swapped = Ticket();
        swapped.Payments = [new ExtractedPayment { AmountCents = 500 }, new ExtractedPayment { AmountCents = 970 }];
        var wrong = Ticket();
        wrong.Payments = [new ExtractedPayment { AmountCents = 1470 }];

        // Act
        var same = ExtractionComparer.Compare(expected, swapped);
        var different = ExtractionComparer.Compare(expected, wrong);

        // Assert
        same.PaymentsExact.Should().BeTrue();
        different.PaymentsExact.Should().BeFalse();
    }

    [Fact]
    public void CompareFailed_counts_every_expected_line_as_wrong()
    {
        // Arrange

        // Act
        var comparison = ExtractionComparer.CompareFailed(Ticket());

        // Assert
        (comparison.LinesExpected, comparison.LinesReturned, comparison.LinesExact).Should().Be((2, 0, 0));
        comparison.NeedsNoCorrection.Should().BeFalse();
        comparison.TotalsExact.Should().BeFalse();
    }
}
