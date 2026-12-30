using AwesomeAssertions;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class ReceiptDraftTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 26, 12, 7, 30, TimeSpan.Zero));

    [Fact]
    public void From_maps_header_lines_payments_and_ticket_details()
    {
        // Arrange
        var extracted = new ExtractedReceipt
        {
            Header = new ExtractedHeader
            {
                PurchasedAt = "2026-12-05T17:42:00+01:00",
                Store = " Carrefour ",
                Address = "1 rue X",
                City = "Lyon",
                TotalCents = 1470,
                TotalExcludingTaxCents = 1300,
                TaxCents = 170,
                TotalDiscountCents = 50,
                LoyaltyBalanceCents = 320,
            },
            Items =
            [
                new ExtractedItem { TechnicalName = " LAIT XD2S ", Quantity = 2, UnitPriceCents = 109, DiscountCents = 10, LoyaltyGainCents = 5, MealVoucherEligible = true },
            ],
            Payments = [new ExtractedPayment { Method = "CB", AmountCents = 1470 }],
        };

        // Act
        var draft = ReceiptDraft.From(extracted, "modele", "1", Clock);

        // Assert
        draft.StoreName.Should().Be("Carrefour");
        draft.LocalDateTime.Should().Be(new DateTime(2026, 12, 5, 17, 42, 0));
        draft.Amount.Should().Be(14.70m);
        draft.Payments.Should().Equal(new PaymentInput(PaymentMethod.Card, 14.70m));
        var item = draft.Items.Single();
        item.Name.Should().Be("LAIT XD2S");
        item.Quantity.Should().Be(2m);
        item.UnitPrice.Should().Be(1.09m);
        item.Discount.Should().Be(0.10m);
        item.LoyaltyGain.Should().Be(0.05m);
        item.MealVoucherEligible.Should().BeTrue();
        draft.Ticket.Should().Be(new TicketInput("1 rue X", "Lyon", 13.00m, 1.70m, 0.50m, 3.20m, "modele", "1"));
    }

    [Fact]
    public void From_uses_the_current_minute_when_the_date_is_unreadable()
    {
        // Arrange
        var extracted = new ExtractedReceipt { Header = new ExtractedHeader { PurchasedAt = "hier soir" } };

        // Act
        var draft = ReceiptDraft.From(extracted, null, null, Clock);

        // Assert
        draft.LocalDateTime.Should().Be(new DateTime(2026, 12, 26, 13, 7, 0));
        draft.StoreName.Should().BeNull();
        draft.Amount.Should().BeNull();
    }

    [Fact]
    public void From_defaults_a_missing_quantity_to_one_and_ignores_a_zero_discount()
    {
        // Arrange
        var extracted = new ExtractedReceipt
        {
            Items = [new ExtractedItem { TechnicalName = "PAIN", UnitPriceCents = 120, DiscountCents = 0 }],
        };

        // Act
        var draft = ReceiptDraft.From(extracted, null, null, Clock);

        // Assert
        var item = draft.Items.Single();
        item.Quantity.Should().Be(1m);
        item.Discount.Should().BeNull();
        item.MealVoucherEligible.Should().BeFalse();
        item.TwoYearWarranty.Should().BeFalse();
    }

    [Theory]
    [InlineData("CB", PaymentMethod.Card)]
    [InlineData("Carte bancaire", PaymentMethod.Card)]
    [InlineData("VISA", PaymentMethod.Card)]
    [InlineData("Espèces", PaymentMethod.Cash)]
    [InlineData("Titre-restaurant", PaymentMethod.MealVoucher)]
    [InlineData("SWILE", PaymentMethod.MealVoucher)]
    [InlineData("Cheque", PaymentMethod.Other)]
    [InlineData(null, PaymentMethod.Other)]
    public void FromLabel_recognises_the_printed_payment_method(string? label, PaymentMethod expected)
    {
        // Arrange / Act
        var method = PaymentMethods.FromLabel(label);

        // Assert
        method.Should().Be(expected);
    }

    [Fact]
    public void Store_keeps_the_draft_until_it_is_cleared()
    {
        // Arrange
        var store = new ReceiptDraftStore();
        var draft = ReceiptDraft.From(new ExtractedReceipt(), null, null, Clock);

        // Act
        store.Set(draft);
        var held = store.Current;
        store.Clear();

        // Assert
        held.Should().BeSameAs(draft);
        store.Current.Should().BeNull();
    }

    [Fact]
    public void From_keeps_the_confidence_of_each_line_in_order()
    {
        // Arrange
        var extracted = new ExtractedReceipt
        {
            Items =
            [
                new ExtractedItem { TechnicalName = "A", UnitPriceCents = 100, Confidence = 0.95 },
                new ExtractedItem { TechnicalName = "B", UnitPriceCents = 200 },
                new ExtractedItem { TechnicalName = "C", UnitPriceCents = 300, Confidence = 0.4 },
            ],
        };

        // Act
        var draft = ReceiptDraft.From(extracted, null, null, Clock);

        // Assert
        draft.ItemConfidences.Should().Equal(0.95, null, 0.4);
    }
}
