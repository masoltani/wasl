using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class ExtractionParserTests
{
    /// <summary>Un ticket cohérent : 6 × 1,05 € + 2 × 4,20 € = 14,70 €, réglé en deux paiements.</summary>
    private const string Valid = """
        {
          "ticket": {
            "date_achat": "2026-12-05T17:42:00+01:00", "enseigne": "Carrefour", "adresse": "1 rue X", "ville": "Lyon",
            "total_ttc_cts": 1470, "total_ht_cts": 1300, "total_tva_cts": 170, "remise_totale_cts": null, "solde_fidelite_cts": 1240
          },
          "lignes": [
            { "nom_technique": "LAIT XD2S 1L", "quantite": 6, "unite": "piece", "prix_unitaire_cts": 105, "remise_cts": 0, "gain_fidelite_cts": 12, "eligible_titre_resto": true, "garantie_2_ans": false, "confiance": 0.92 },
            { "nom_technique": "YAOURT", "quantite": 2, "unite": "piece", "prix_unitaire_cts": 420, "remise_cts": null, "gain_fidelite_cts": null, "eligible_titre_resto": null, "garantie_2_ans": false, "confiance": 0.5 }
          ],
          "paiements": [ { "methode": "CB", "montant_cts": 970 }, { "methode": "Titre-restaurant", "montant_cts": 500 } ]
        }
        """;

    [Fact]
    public void Parse_reads_a_consistent_ticket_without_warning()
    {
        // Arrange

        // Act
        var result = ExtractionParser.Parse(Valid);

        // Assert
        result.IsValid.Should().BeTrue();
        result.Problems.Should().BeEmpty();
        result.Warnings.Should().BeEmpty();
        var receipt = result.Receipt!;
        receipt.Header!.Store.Should().Be("Carrefour");
        receipt.Header.City.Should().Be("Lyon");
        receipt.Header.TotalCents.Should().Be(1470);
        receipt.Header.TotalDiscountCents.Should().BeNull();
        receipt.Header.LoyaltyBalanceCents.Should().Be(1240);
        receipt.Items.Should().HaveCount(2);
        receipt.Items![0].TechnicalName.Should().Be("LAIT XD2S 1L");
        receipt.Items[0].Quantity.Should().Be(6);
        receipt.Items[0].MealVoucherEligible.Should().BeTrue();
        receipt.Items[1].MealVoucherEligible.Should().BeNull();
        receipt.Items[0].LineTotalCents.Should().Be(630);
        receipt.Payments!.Select(payment => payment.AmountCents).Should().Equal(970L, 500L);
    }

    [Fact]
    public void Parse_tolerates_a_code_fence_and_text_around_the_object()
    {
        // Arrange
        var wrapped = "Voici le résultat :\n```json\n" + Valid + "\n```\nBonne journée.";

        // Act
        var result = ExtractionParser.Parse(wrapped);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pas du json")]
    [InlineData("{ \"ticket\": ")]
    [InlineData("[]")]
    public void Parse_refuses_a_response_without_a_usable_object(string? text)
    {
        // Arrange

        // Act
        var result = ExtractionParser.Parse(text);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Problems.Should().NotBeEmpty();
    }

    [Fact]
    public void Parse_refuses_an_unknown_field()
    {
        // Arrange
        var json = Valid.Replace("\"enseigne\": \"Carrefour\"", "\"enseigne\": \"Carrefour\", \"inventé\": 1");

        // Act
        var result = ExtractionParser.Parse(json);

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Parse_refuses_decimal_cents_and_text_instead_of_numbers()
    {
        // Arrange
        var decimalCents = Valid.Replace("\"total_ttc_cts\": 1470", "\"total_ttc_cts\": 14.7");
        var text = Valid.Replace("\"total_ttc_cts\": 1470", "\"total_ttc_cts\": \"1470\"");

        // Act
        var first = ExtractionParser.Parse(decimalCents);
        var second = ExtractionParser.Parse(text);

        // Assert
        first.IsValid.Should().BeFalse();
        second.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Parse_refuses_a_missing_section()
    {
        // Arrange
        var json = """{ "ticket": { "enseigne": "X" }, "lignes": [] }""";

        // Act
        var result = ExtractionParser.Parse(json);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Problems.Should().ContainSingle(problem => problem.Contains("paiements"));
    }

    [Fact]
    public void Parse_refuses_a_date_that_is_not_iso()
    {
        // Arrange
        var json = Valid.Replace("2026-12-05T17:42:00+01:00", "05/12/2026 17h42");

        // Act
        var result = ExtractionParser.Parse(json);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Problems.Should().ContainSingle(problem => problem.Contains("date_achat"));
    }

    [Fact]
    public void Parse_accepts_a_date_without_offset_and_a_null_date()
    {
        // Arrange
        var naive = Valid.Replace("2026-12-05T17:42:00+01:00", "2026-12-05T17:42:00");
        var unreadable = Valid.Replace("\"2026-12-05T17:42:00+01:00\"", "null");

        // Act
        var first = ExtractionParser.Parse(naive);
        var second = ExtractionParser.Parse(unreadable);

        // Assert
        first.IsValid.Should().BeTrue();
        second.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Parse_refuses_negative_amounts_quantities_and_out_of_range_confidence()
    {
        // Arrange
        var negativePrice = Valid.Replace("\"prix_unitaire_cts\": 105", "\"prix_unitaire_cts\": -105");
        var zeroQuantity = Valid.Replace("\"quantite\": 6", "\"quantite\": 0");
        var confidence = Valid.Replace("\"confiance\": 0.92", "\"confiance\": 92");

        // Act
        var results = new[] { negativePrice, zeroQuantity, confidence }.Select(ExtractionParser.Parse).ToList();

        // Assert
        results.Should().OnlyContain(result => !result.IsValid && result.Problems.Count == 1);
    }

    [Fact]
    public void Parse_warns_when_the_lines_do_not_add_up_to_the_total()
    {
        // Arrange
        var json = Valid.Replace("\"total_ttc_cts\": 1470", "\"total_ttc_cts\": 1999");

        // Act
        var result = ExtractionParser.Parse(json);

        // Assert
        result.IsValid.Should().BeTrue();
        result.Warnings.Should().Contain(ExtractionWarning.LinesDifferFromTotal);
        result.Warnings.Should().Contain(ExtractionWarning.PaymentsDifferFromTotal);
    }

    [Fact]
    public void Parse_accepts_a_global_discount_that_explains_the_gap()
    {
        // Arrange
        var json = Valid
            .Replace("\"total_ttc_cts\": 1470", "\"total_ttc_cts\": 1370")
            .Replace("\"remise_totale_cts\": null", "\"remise_totale_cts\": 100")
            .Replace("\"total_ht_cts\": 1300", "\"total_ht_cts\": 1200")
            .Replace("\"montant_cts\": 500", "\"montant_cts\": 400");

        // Act
        var result = ExtractionParser.Parse(json);

        // Assert
        result.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Parse_tolerates_two_cents_of_rounding()
    {
        // Arrange
        var json = Valid.Replace("\"total_ttc_cts\": 1470", "\"total_ttc_cts\": 1472").Replace("\"total_ht_cts\": 1300", "\"total_ht_cts\": 1302");

        // Act
        var result = ExtractionParser.Parse(json);

        // Assert
        result.Warnings.Should().NotContain(ExtractionWarning.LinesDifferFromTotal);
    }

    [Fact]
    public void Parse_warns_about_a_tax_gap_a_missing_total_missing_lines_and_incomplete_lines()
    {
        // Arrange
        var tax = Valid.Replace("\"total_tva_cts\": 170", "\"total_tva_cts\": 100");
        var noTotal = Valid.Replace("\"total_ttc_cts\": 1470", "\"total_ttc_cts\": null");
        var noLines = """{ "ticket": { "total_ttc_cts": 500 }, "lignes": [], "paiements": [] }""";
        var incomplete = Valid.Replace("\"prix_unitaire_cts\": 105", "\"prix_unitaire_cts\": null");

        // Act
        var taxResult = ExtractionParser.Parse(tax);
        var noTotalResult = ExtractionParser.Parse(noTotal);
        var noLinesResult = ExtractionParser.Parse(noLines);
        var incompleteResult = ExtractionParser.Parse(incomplete);

        // Assert
        taxResult.Warnings.Should().Contain(ExtractionWarning.TaxDiffersFromTotal);
        noTotalResult.Warnings.Should().Contain(ExtractionWarning.NoTotal);
        noLinesResult.Warnings.Should().Contain(ExtractionWarning.NoLines);
        incompleteResult.Warnings.Should().Contain(ExtractionWarning.IncompleteLines);
    }
}
