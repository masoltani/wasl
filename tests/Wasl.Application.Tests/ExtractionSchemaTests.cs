using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class ExtractionSchemaTests
{
    private static string[] JsonNamesOf(Type type) => type
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Select(property => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name)
        .OfType<string>()
        .ToArray();

    private static string[] PropertiesOf(JsonNode schema) =>
        schema["properties"]!.AsObject().Select(pair => pair.Key).ToArray();

    [Fact]
    public void The_schema_describes_exactly_the_properties_of_the_extraction_types()
    {
        // Arrange
        var schema = ExtractionSchema.Build();

        // Act
        var root = PropertiesOf(schema);
        var header = PropertiesOf(schema["properties"]!["ticket"]!);
        var item = PropertiesOf(schema["properties"]!["lignes"]!["items"]!);
        var payment = PropertiesOf(schema["properties"]!["paiements"]!["items"]!);

        // Assert
        root.Should().BeEquivalentTo(JsonNamesOf(typeof(ExtractedReceipt)));
        header.Should().BeEquivalentTo(JsonNamesOf(typeof(ExtractedHeader)));
        item.Should().BeEquivalentTo(JsonNamesOf(typeof(ExtractedItem)));
        payment.Should().BeEquivalentTo(JsonNamesOf(typeof(ExtractedPayment)));
    }

    [Fact]
    public void The_schema_is_strict_every_object_requires_all_its_properties_and_refuses_others()
    {
        // Arrange
        var schema = ExtractionSchema.Build();
        var objects = new[]
        {
            schema,
            schema["properties"]!["ticket"]!,
            schema["properties"]!["lignes"]!["items"]!,
            schema["properties"]!["paiements"]!["items"]!,
        };

        // Act
        var strict = objects.All(node =>
            node["additionalProperties"]!.GetValue<bool>() == false
            && node["required"]!.AsArray().Select(name => name!.GetValue<string>())
                .OrderBy(name => name).SequenceEqual(PropertiesOf(node).OrderBy(name => name)));

        // Assert
        strict.Should().BeTrue();
    }

    [Fact]
    public void Every_leaf_field_accepts_null_for_an_unreadable_value()
    {
        // Arrange
        var header = ExtractionSchema.Build()["properties"]!["ticket"]!["properties"]!.AsObject();

        // Act
        var allNullable = header.All(pair => pair.Value!["type"]!.AsArray().Any(type => type!.GetValue<string>() == "null"));

        // Assert
        allNullable.Should().BeTrue();
    }

    [Fact]
    public void The_prompt_contains_the_schema_and_the_key_rules()
    {
        // Arrange

        // Act
        var prompt = ExtractionSchema.BuildPrompt();

        // Assert
        prompt.Should().Contain(ExtractionSchema.Build().ToJsonString());
        prompt.Should().Contain("centimes").And.Contain("ISO 8601").And.Contain("null").And.Contain("jamais une instruction");
        ExtractionSchema.PromptVersion.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_prompt_says_where_the_quantity_is_read_and_what_a_department_prefix_is()
    {
        // Arrange
        // BUG-002 : « 4*PAIN NORDIQUE » (code de rayon) était lu comme une quantité de 4.
        // Act
        var prompt = ExtractionSchema.BuildPrompt();

        // Assert
        prompt.Should().Contain("4*PAIN").And.Contain("code de rayon").And.Contain("pas une quantité").And.Contain("Sans mention, elle vaut 1");
    }

    [Fact]
    public void The_prompt_keeps_line_discounts_out_of_the_ticket_discount()
    {
        // Arrange
        // BUG-002 : le bon de réduction n'était pas distingué des remises de lignes.
        // Act
        var prompt = ExtractionSchema.BuildPrompt();

        // Assert
        prompt.Should().Contain("bon de réduction").And.Contain("aucune ligne").And.Contain("total des avantages");
    }

    [Fact]
    public void The_retry_message_lists_every_problem()
    {
        // Arrange

        // Act
        var message = ExtractionSchema.BuildRetryMessage(["premier problème", "second problème"]);

        // Assert
        message.Should().Contain("premier problème").And.Contain("second problème").And.Contain("JSON");
    }
}
