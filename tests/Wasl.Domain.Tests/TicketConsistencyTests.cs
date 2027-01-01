using AwesomeAssertions;

namespace Wasl.Domain.Tests;

public class TicketConsistencyTests
{
    [Fact]
    public void Check_accepts_a_gap_of_exactly_two_cents()
    {
        // Arrange / Act
        var check = TicketConsistency.Check(1002, 1000, null, null, null);

        // Assert
        check.LinesGapCents.Should().Be(2);
        check.NeedsReview.Should().BeFalse();
    }

    [Fact]
    public void Check_flags_a_gap_of_three_cents_on_the_lines()
    {
        // Arrange / Act
        var check = TicketConsistency.Check(1003, 1000, null, null, null);

        // Assert
        check.LinesDiffer.Should().BeTrue();
        check.NeedsReview.Should().BeTrue();
    }

    [Fact]
    public void Check_admits_a_global_discount_that_explains_the_gap()
    {
        // Arrange / Act
        var check = TicketConsistency.Check(950, 1000, 50, null, null);

        // Assert
        check.LinesGapCents.Should().Be(0);
        check.NeedsReview.Should().BeFalse();
    }

    [Fact]
    public void Check_keeps_the_plain_gap_when_the_discount_does_not_help()
    {
        // Arrange / Act
        var check = TicketConsistency.Check(1100, 1000, 50, null, null);

        // Assert
        check.LinesGapCents.Should().Be(100);
        check.LinesDiffer.Should().BeTrue();
    }

    [Fact]
    public void Check_compares_total_with_excluding_tax_plus_tax()
    {
        // Arrange / Act
        var ok = TicketConsistency.Check(1470, null, null, 1300, 170);
        var wrong = TicketConsistency.Check(1470, null, null, 1300, 100);

        // Assert
        ok.NeedsReview.Should().BeFalse();
        wrong.TaxGapCents.Should().Be(70);
        wrong.TaxDiffers.Should().BeTrue();
    }

    [Fact]
    public void Check_admits_a_coupon_on_both_the_lines_and_the_tax_comparison()
    {
        // Arrange
        // Ticket Carrefour : lignes nettes 127,67, bon de réduction 1,50, à payer 126,17 ; bases de TVA 118,48 + TVA 9,19 = 127,67.
        // Act
        var check = TicketConsistency.Check(12617, 12767, 150, 11848, 919);
        var without = TicketConsistency.Check(12617, 12767, null, 11848, 919);

        // Assert
        check.LinesGapCents.Should().Be(0);
        check.TaxGapCents.Should().Be(0);
        check.NeedsReview.Should().BeFalse();
        without.LinesGapCents.Should().Be(-150);
        without.TaxGapCents.Should().Be(-150);
        without.NeedsReview.Should().BeTrue();
    }

    [Fact]
    public void Check_keeps_the_plain_tax_gap_when_the_discount_does_not_help()
    {
        // Arrange / Act
        var check = TicketConsistency.Check(1470, null, 50, 1300, 100);

        // Assert
        check.TaxGapCents.Should().Be(70);
        check.TaxDiffers.Should().BeTrue();
    }

    [Fact]
    public void Check_skips_what_cannot_be_compared()
    {
        // Arrange / Act
        var check = TicketConsistency.Check(1470, null, null, 1300, null);

        // Assert
        check.LinesGapCents.Should().BeNull();
        check.TaxGapCents.Should().BeNull();
        check.NeedsReview.Should().BeFalse();
    }

    [Fact]
    public void Check_of_a_receipt_uses_its_lines_and_ticket_details()
    {
        // Arrange
        var receipt = new Receipt
        {
            TotalCents = 1500,
            Ticket = new TicketDetails(),
            Items = [new ReceiptItem("Lait", 2, 109, 0), new ReceiptItem("Pain", 1, 120, 0)],
        };

        // Act
        var check = TicketConsistency.Check(receipt);

        // Assert
        check.LinesGapCents.Should().Be(1500 - 338);
        check.NeedsReview.Should().BeTrue();
    }

    [Fact]
    public void Check_of_a_receipt_without_ticket_is_never_to_review()
    {
        // Arrange
        var receipt = new Receipt { TotalCents = 1500, Items = [new ReceiptItem("Lait", 1, 109, 0)] };

        // Act
        var check = TicketConsistency.Check(receipt);

        // Assert
        check.NeedsReview.Should().BeFalse();
    }
}
