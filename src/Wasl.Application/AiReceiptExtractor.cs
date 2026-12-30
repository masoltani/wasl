using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wasl.Domain;

namespace Wasl.Application;

/// <summary>
/// Extraction d'un ticket par l'IA de l'utilisateur (US-012) : un appel avec le prompt fixe, l'image et le schéma,
/// lecture stricte de la réponse, et une seule relance si elle est invalide.
/// La clé ne sert qu'à l'en-tête de la requête vers le fournisseur choisi.
/// </summary>
public sealed class AiReceiptExtractor(AiConfigService config, HttpClient http, TimeSpan? timeout = null) : IReceiptExtractor
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    public async Task<ExtractionResult> ExtractAsync(ExtractionImage image, CancellationToken cancellationToken = default)
    {
        var settings = await config.GetAsync(cancellationToken);
        if (!AiEndpoint.IsAcceptable(settings.Endpoint) || string.IsNullOrWhiteSpace(settings.Model))
        {
            return new ExtractionResult { Status = ExtractionStatus.NotConfigured };
        }

        if (!settings.ReadsImages)
        {
            return new ExtractionResult { Status = ExtractionStatus.ImagesNotSupported, Model = settings.Model };
        }

        var key = config.GetUnlockedKey();
        if (key is null)
        {
            return new ExtractionResult
            {
                Status = settings.EncryptedKey is null ? ExtractionStatus.NoKey : ExtractionStatus.KeyLocked,
                Model = settings.Model,
            };
        }

        var turns = new List<Turn> { new("user", ExtractionSchema.BuildPrompt(), image) };
        var attempts = 0;
        ExtractionParseResult parsed = new(null, [], []);
        string? raw = null;

        while (attempts < 2)
        {
            attempts++;
            var (text, failure) = await SendAsync(settings, key, turns, cancellationToken);
            if (failure is not null)
            {
                return new ExtractionResult
                {
                    Status = ExtractionStatus.ProviderError,
                    Transport = failure.Outcome,
                    HttpStatus = failure.HttpStatus,
                    Model = settings.Model,
                    Attempts = attempts,
                    RawResponse = raw,
                };
            }

            raw = text;
            parsed = ExtractionParser.Parse(text);
            if (parsed.IsValid)
            {
                return new ExtractionResult
                {
                    Status = ExtractionStatus.Success,
                    Receipt = parsed.Receipt,
                    Warnings = parsed.Warnings,
                    RawResponse = raw,
                    Model = settings.Model,
                    Attempts = attempts,
                };
            }

            turns.Add(new Turn("assistant", text ?? string.Empty, null));
            turns.Add(new Turn("user", ExtractionSchema.BuildRetryMessage(parsed.Problems), null));
        }

        return new ExtractionResult
        {
            Status = ExtractionStatus.InvalidResponse,
            Problems = parsed.Problems,
            RawResponse = raw,
            Model = settings.Model,
            Attempts = attempts,
        };
    }

    private sealed record Turn(string Role, string Text, ExtractionImage? Image);

    private async Task<(string? Text, AiTestResult? Failure)> SendAsync(
        AiSettings settings, string key, List<Turn> turns, CancellationToken cancellationToken)
    {
        using var request = BuildRequest(settings, key, turns);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout ?? DefaultTimeout);

        try
        {
            using var response = await http.SendAsync(request, limit.Token);
            if (!response.IsSuccessStatusCode)
            {
                return (null, new AiTestResult(AiConnectionTester.Classify(response.StatusCode), (int)response.StatusCode));
            }

            var body = await response.Content.ReadAsStringAsync(limit.Token);
            return (ReadText(settings.Protocol, body), null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, new AiTestResult(AiTestOutcome.Timeout));
        }
        catch (HttpRequestException)
        {
            return (null, new AiTestResult(AiTestOutcome.Blocked));
        }
    }

    private static HttpRequestMessage BuildRequest(AiSettings settings, string key, List<Turn> turns)
    {
        var anthropic = settings.Protocol == AiProtocol.AnthropicMessages;
        var messages = new JsonArray();
        foreach (var turn in turns)
        {
            var content = new JsonArray();
            if (turn.Image is { } image)
            {
                content.Add(anthropic
                    ? new JsonObject
                    {
                        ["type"] = "image",
                        ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = image.MimeType, ["data"] = image.Base64 },
                    }
                    : new JsonObject
                    {
                        ["type"] = "image_url",
                        ["image_url"] = new JsonObject { ["url"] = $"data:{image.MimeType};base64,{image.Base64}" },
                    });
            }

            content.Add(new JsonObject { ["type"] = "text", ["text"] = turn.Text });
            messages.Add(new JsonObject { ["role"] = turn.Role, ["content"] = content });
        }

        var body = new JsonObject { ["model"] = settings.Model!.Trim(), ["messages"] = messages };
        if (anthropic)
        {
            body["max_tokens"] = 8192;
        }
        else if (settings.StructuredOutput)
        {
            body["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject
                {
                    ["name"] = "ticket_de_caisse",
                    ["strict"] = true,
                    ["schema"] = ExtractionSchema.Build(),
                },
            };
        }

        var request = new HttpRequestMessage(HttpMethod.Post, AiConnectionTester.RequestUrl(settings))
        {
            Content = AiConnectionTester.Json(body),
        };
        AiConnectionTester.Authenticate(request, settings, key);
        return request;
    }

    /// <summary>Texte de la réponse de l'IA selon le protocole ; null si la forme n'est pas celle attendue.</summary>
    public static string? ReadText(AiProtocol protocol, string responseBody)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(responseBody);
        }
        catch (JsonException)
        {
            return null;
        }

        if (protocol == AiProtocol.AnthropicMessages)
        {
            return JoinText(root?["content"] as JsonArray);
        }

        var choices = root?["choices"] as JsonArray;
        if (choices is null || choices.Count == 0)
        {
            return null;
        }

        var content = choices[0]?["message"]?["content"];
        return content is JsonArray parts ? JoinText(parts) : content?.GetValueKind() == JsonValueKind.String ? content.GetValue<string>() : null;
    }

    private static string? JoinText(JsonArray? parts)
    {
        if (parts is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            if (part?["text"]?.GetValueKind() == JsonValueKind.String)
            {
                builder.Append(part["text"]!.GetValue<string>());
            }
        }

        return builder.Length == 0 ? null : builder.ToString();
    }
}
