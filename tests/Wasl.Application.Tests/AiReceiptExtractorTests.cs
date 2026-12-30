using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class AiReceiptExtractorTests
{
    private const string ValidTicket = """{"ticket":{"date_achat":null,"enseigne":"Carrefour","adresse":null,"ville":null,"total_ttc_cts":630,"total_ht_cts":null,"total_tva_cts":null,"remise_totale_cts":null,"solde_fidelite_cts":null},"lignes":[{"nom_technique":"LAIT","quantite":6,"unite":"piece","prix_unitaire_cts":105,"remise_cts":null,"gain_fidelite_cts":null,"eligible_titre_resto":true,"garantie_2_ans":false,"confiance":0.9}],"paiements":[{"methode":"CB","montant_cts":630}]}""";

    private sealed class FakeCipher : ISecretCipher
    {
        public Task<string> EncryptAsync(string passphrase, string plaintext, CancellationToken cancellationToken = default) =>
            Task.FromResult("enc:" + plaintext);

        public Task<string?> DecryptAsync(string passphrase, string encrypted, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(encrypted["enc:".Length..]);
    }

    private sealed class ScriptedHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] replies) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, JsonNode? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            Calls.Add((request, body));
            var reply = replies[Math.Min(Calls.Count, replies.Length) - 1];
            return reply(request);
        }
    }

    private static HttpResponseMessage OpenAiAnswer(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = content } }),
        }.ToJsonString(), Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage AnthropicAnswer(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = content }),
        }.ToJsonString(), Encoding.UTF8, "application/json"),
    };

    private static readonly ExtractionImage Image = new("QUJD", "image/jpeg");

    private static async Task<AiReceiptExtractor> CreateAsync(
        ScriptedHandler handler,
        AiProtocol protocol = AiProtocol.OpenAiCompatible,
        bool readsImages = true,
        bool readsPdf = false,
        bool structured = false,
        bool unlock = true,
        bool withKey = true,
        TimeSpan? timeout = null,
        HttpMessageHandler? extractorHandler = null)
    {
        var settings = new InMemoryRepository<AppSettings>(TimeProvider.System);
        var config = new AiConfigService(settings, new FakeCipher(), new AiConnectionTester(new HttpClient(handler)));
        var endpoint = protocol == AiProtocol.AnthropicMessages ? "https://api.anthropic.com" : "https://api.example.com/v1";
        await config.SaveAsync(new AiConfigInput("custom", protocol, endpoint, "mon-modele", readsImages, readsPdf, structured,
            withKey ? "cle-secrete" : null, withKey ? "phrase-secrete" : null));
        if (!unlock)
        {
            config.Lock();
        }

        return new AiReceiptExtractor(config, new HttpClient(extractorHandler ?? handler), timeout);
    }

    [Fact]
    public async Task ExtractAsync_sends_the_prompt_the_image_and_the_key_then_returns_the_ticket()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Receipt!.Header!.Store.Should().Be("Carrefour");
        result.Model.Should().Be("mon-modele");
        result.PromptVersion.Should().Be(ExtractionSchema.PromptVersion);
        result.Attempts.Should().Be(1);
        result.RawResponse.Should().Be(ValidTicket);
        var (request, body) = handler.Calls.Single();
        request.RequestUri!.ToString().Should().Be("https://api.example.com/v1/chat/completions");
        request.Headers.GetValues("Authorization").Should().Equal("Bearer cle-secrete");
        var content = body!["messages"]![0]!["content"]!.AsArray();
        content[0]!["type"]!.GetValue<string>().Should().Be("image_url");
        content[0]!["image_url"]!["url"]!.GetValue<string>().Should().Be("data:image/jpeg;base64,QUJD");
        content[1]!["text"]!.GetValue<string>().Should().Be(ExtractionSchema.BuildPrompt());
        body["response_format"].Should().BeNull("le modèle ne déclare pas de sortie structurée");
    }

    [Fact]
    public async Task ExtractAsync_asks_for_the_strict_schema_when_the_model_supports_structured_output()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler, structured: true);

        // Act
        await sut.ExtractAsync(Image);

        // Assert
        var format = handler.Calls.Single().Body!["response_format"]!;
        format["type"]!.GetValue<string>().Should().Be("json_schema");
        format["json_schema"]!["strict"]!.GetValue<bool>().Should().BeTrue();
        format["json_schema"]!["schema"]!["additionalProperties"]!.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task ExtractAsync_uses_the_anthropic_shape()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => AnthropicAnswer(ValidTicket));
        var sut = await CreateAsync(handler, AiProtocol.AnthropicMessages, structured: true);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var (request, body) = handler.Calls.Single();
        request.RequestUri!.ToString().Should().Be("https://api.anthropic.com/v1/messages");
        request.Headers.GetValues("x-api-key").Should().Equal("cle-secrete");
        var content = body!["messages"]![0]!["content"]!.AsArray();
        content[0]!["type"]!.GetValue<string>().Should().Be("image");
        content[0]!["source"]!["media_type"]!.GetValue<string>().Should().Be("image/jpeg");
        content[0]!["source"]!["data"]!.GetValue<string>().Should().Be("QUJD");
        body["max_tokens"]!.GetValue<int>().Should().BeGreaterThan(1000);
        body["response_format"].Should().BeNull();
    }

    [Fact]
    public async Task ExtractAsync_retries_once_with_the_problems_when_the_response_is_invalid()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer("Je n'ai pas compris."), _ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Attempts.Should().Be(2);
        handler.Calls.Should().HaveCount(2);
        var turns = handler.Calls[1].Body!["messages"]!.AsArray();
        turns.Select(turn => turn!["role"]!.GetValue<string>()).Should().Equal("user", "assistant", "user");
        turns[1]!["content"]![0]!["text"]!.GetValue<string>().Should().Be("Je n'ai pas compris.");
        turns[2]!["content"]![0]!["text"]!.GetValue<string>().Should().Contain("Ta réponse est invalide").And.Contain("JSON");
        turns[2]!["content"]!.AsArray().Should().HaveCount(1, "l'image n'est envoyée qu'une fois");
    }

    [Fact]
    public async Task ExtractAsync_stops_after_one_retry_and_reports_the_problems_and_the_raw_text()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer("pas du json"), _ => OpenAiAnswer("toujours pas"));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Status.Should().Be(ExtractionStatus.InvalidResponse);
        result.Attempts.Should().Be(2);
        handler.Calls.Should().HaveCount(2);
        result.Problems.Should().NotBeEmpty();
        result.RawResponse.Should().Be("toujours pas");
        result.Receipt.Should().BeNull();
    }

    [Fact]
    public async Task ExtractAsync_does_not_retry_a_provider_error()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Status.Should().Be(ExtractionStatus.ProviderError);
        result.Transport.Should().Be(AiTestOutcome.QuotaOrRateLimit);
        result.HttpStatus.Should().Be(429);
        handler.Calls.Should().ContainSingle();
    }

    private sealed class SilentHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task ExtractAsync_reports_an_unreachable_provider()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => throw new HttpRequestException("Failed to fetch"));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Status.Should().Be(ExtractionStatus.ProviderError);
        result.Transport.Should().Be(AiTestOutcome.Blocked);
    }

    [Fact]
    public async Task ExtractAsync_reports_a_timeout()
    {
        // Arrange
        var sut = await CreateAsync(new ScriptedHandler(), timeout: TimeSpan.FromMilliseconds(50), extractorHandler: new SilentHandler());

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Status.Should().Be(ExtractionStatus.ProviderError);
        result.Transport.Should().Be(AiTestOutcome.Timeout);
    }

    [Fact]
    public async Task ExtractAsync_refuses_before_any_call_when_the_setup_does_not_allow_it()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var noImages = await CreateAsync(handler, readsImages: false);
        var locked = await CreateAsync(handler, unlock: false);
        var noKey = await CreateAsync(handler, withKey: false);

        // Act
        var noImagesResult = await noImages.ExtractAsync(Image);
        var lockedResult = await locked.ExtractAsync(Image);
        var noKeyResult = await noKey.ExtractAsync(Image);

        // Assert
        noImagesResult.Status.Should().Be(ExtractionStatus.ImagesNotSupported);
        lockedResult.Status.Should().Be(ExtractionStatus.KeyLocked);
        noKeyResult.Status.Should().Be(ExtractionStatus.NoKey);
        handler.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_reports_an_unconfigured_ai()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var config = new AiConfigService(new InMemoryRepository<AppSettings>(TimeProvider.System), new FakeCipher(), new AiConnectionTester(new HttpClient(handler)));
        var sut = new AiReceiptExtractor(config, new HttpClient(handler));

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Status.Should().Be(ExtractionStatus.NotConfigured);
        handler.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_never_puts_the_key_in_the_body_or_the_result()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer("pas du json"), _ => OpenAiAnswer("toujours pas"));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        handler.Calls.Select(call => call.Body!.ToJsonString()).Should().OnlyContain(body => !body.Contains("cle-secrete"));
        (result.RawResponse + string.Join(' ', result.Problems)).Should().NotContain("cle-secrete");
    }

    [Theory]
    [InlineData("""{"choices":[{"message":{"content":"texte"}}]}""", AiProtocol.OpenAiCompatible, "texte")]
    [InlineData("""{"choices":[{"message":{"content":[{"type":"text","text":"a"},{"type":"text","text":"b"}]}}]}""", AiProtocol.OpenAiCompatible, "ab")]
    [InlineData("""{"content":[{"type":"text","text":"x"},{"type":"tool_use"}]}""", AiProtocol.AnthropicMessages, "x")]
    [InlineData("""{"choices":[]}""", AiProtocol.OpenAiCompatible, null)]
    [InlineData("pas du json", AiProtocol.AnthropicMessages, null)]
    public void ReadText_follows_the_protocol(string body, AiProtocol protocol, string? expected)
    {
        // Arrange

        // Act
        var text = AiReceiptExtractor.ReadText(protocol, body);

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public async Task ExtractAsync_adds_up_the_tokens_of_every_call()
    {
        // Arrange
        static HttpResponseMessage WithUsage(string content, int input, int output)
        {
            var response = OpenAiAnswer(content);
            var body = JsonNode.Parse(response.Content.ReadAsStringAsync().Result)!.AsObject();
            body["usage"] = new JsonObject { ["prompt_tokens"] = input, ["completion_tokens"] = output };
            response.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            return response;
        }

        var handler = new ScriptedHandler(_ => WithUsage("pas du json", 1000, 50), _ => WithUsage(ValidTicket, 1200, 300));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Usage.Should().Be(new ExtractionUsage(2200, 350));
    }

    [Theory]
    [InlineData("""{"usage":{"prompt_tokens":10,"completion_tokens":5}}""", AiProtocol.OpenAiCompatible, 10, 5)]
    [InlineData("""{"usage":{"input_tokens":7,"output_tokens":3}}""", AiProtocol.AnthropicMessages, 7, 3)]
    [InlineData("""{"usage":{"input_tokens":7}}""", AiProtocol.OpenAiCompatible, 0, 0)]
    [InlineData("""{"choices":[]}""", AiProtocol.OpenAiCompatible, 0, 0)]
    [InlineData("pas du json", AiProtocol.OpenAiCompatible, 0, 0)]
    public void ReadUsage_follows_the_protocol_and_defaults_to_zero(string body, AiProtocol protocol, long input, long output)
    {
        // Arrange

        // Act
        var usage = AiReceiptExtractor.ReadUsage(protocol, body);

        // Assert
        usage.Should().Be(new ExtractionUsage(input, output));
    }

    private static readonly ExtractionImage SecondImage = new("REVG", "image/png");

    [Fact]
    public async Task ExtractAsync_sends_several_images_in_one_call_in_order()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler);

        // Act
        var result = await sut.ExtractAsync(new[] { Image, SecondImage });

        // Assert
        result.IsSuccess.Should().BeTrue();
        var content = handler.Calls.Single().Body!["messages"]![0]!["content"]!.AsArray();
        content.Count.Should().Be(3);
        content[0]!["image_url"]!["url"]!.GetValue<string>().Should().Be("data:image/jpeg;base64,QUJD");
        content[1]!["image_url"]!["url"]!.GetValue<string>().Should().Be("data:image/png;base64,REVG");
        content[2]!["text"]!.GetValue<string>().Should().Be(ExtractionSchema.BuildPrompt(2));
        content[2]!["text"]!.GetValue<string>().Should().Contain("2 images").And.EndWith(ExtractionSchema.BuildPrompt());
    }

    [Fact]
    public async Task ExtractAsync_sends_several_images_with_the_anthropic_shape()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => AnthropicAnswer(ValidTicket));
        var sut = await CreateAsync(handler, AiProtocol.AnthropicMessages);

        // Act
        await sut.ExtractAsync(new[] { Image, SecondImage });

        // Assert
        var content = handler.Calls.Single().Body!["messages"]![0]!["content"]!.AsArray();
        content[0]!["source"]!["data"]!.GetValue<string>().Should().Be("QUJD");
        content[1]!["source"]!["media_type"]!.GetValue<string>().Should().Be("image/png");
        content[2]!["type"]!.GetValue<string>().Should().Be("text");
    }

    [Fact]
    public async Task ExtractAsync_keeps_the_usual_prompt_for_a_single_image_in_a_list()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler);

        // Act
        await sut.ExtractAsync(new[] { Image });

        // Assert
        var content = handler.Calls.Single().Body!["messages"]![0]!["content"]!.AsArray();
        content[1]!["text"]!.GetValue<string>().Should().Be(ExtractionSchema.BuildPrompt());
    }

    [Fact]
    public async Task ExtractAsync_refuses_an_empty_list_of_images()
    {
        // Arrange
        var sut = await CreateAsync(new ScriptedHandler(_ => OpenAiAnswer(ValidTicket)));

        // Act
        var act = () => sut.ExtractAsync(Array.Empty<ExtractionImage>());

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    private static readonly ExtractionImage Pdf = new("JVBERg==", ExtractionImage.PdfMimeType);

    [Fact]
    public async Task ExtractAsync_sends_a_pdf_as_a_file_part_with_the_openai_shape()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler, readsImages: false, readsPdf: true);

        // Act
        var result = await sut.ExtractAsync(Pdf);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var content = handler.Calls.Single().Body!["messages"]![0]!["content"]!.AsArray();
        content[0]!["type"]!.GetValue<string>().Should().Be("file");
        content[0]!["file"]!["file_data"]!.GetValue<string>().Should().Be("data:application/pdf;base64,JVBERg==");
        content[0]!["file"]!["filename"]!.GetValue<string>().Should().EndWith(".pdf");
        content[1]!["text"]!.GetValue<string>().Should().Be(ExtractionSchema.BuildPrompt());
    }

    [Fact]
    public async Task ExtractAsync_sends_a_pdf_as_a_document_block_with_the_anthropic_shape()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => AnthropicAnswer(ValidTicket));
        var sut = await CreateAsync(handler, AiProtocol.AnthropicMessages, readsImages: false, readsPdf: true);

        // Act
        await sut.ExtractAsync(Pdf);

        // Assert
        var block = handler.Calls.Single().Body!["messages"]![0]!["content"]![0]!;
        block["type"]!.GetValue<string>().Should().Be("document");
        block["source"]!["media_type"]!.GetValue<string>().Should().Be("application/pdf");
        block["source"]!["data"]!.GetValue<string>().Should().Be("JVBERg==");
    }

    [Fact]
    public async Task ExtractAsync_refuses_a_pdf_before_any_call_when_the_model_does_not_read_pdfs()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler, readsImages: true, readsPdf: false);

        // Act
        var result = await sut.ExtractAsync(Pdf);

        // Assert
        result.Status.Should().Be(ExtractionStatus.PdfNotSupported);
        handler.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_refuses_an_image_before_any_call_when_only_pdfs_are_declared()
    {
        // Arrange
        var handler = new ScriptedHandler(_ => OpenAiAnswer(ValidTicket));
        var sut = await CreateAsync(handler, readsImages: false, readsPdf: true);

        // Act
        var result = await sut.ExtractAsync(Image);

        // Assert
        result.Status.Should().Be(ExtractionStatus.ImagesNotSupported);
        handler.Calls.Should().BeEmpty();
    }
}
