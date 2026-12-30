using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Résultat d'un test de connexion à l'IA. Jamais de texte venant du fournisseur ni de la clé.</summary>
public enum AiTestOutcome
{
    Success,
    InvalidEndpoint,
    ModelMissing,
    NoKey,
    WrongPassphrase,

    /// <summary>Clé refusée (401 ou 403).</summary>
    KeyRejected,

    /// <summary>Quota ou débit dépassé (429), ou paiement requis (402).</summary>
    QuotaOrRateLimit,

    /// <summary>Adresse ou modèle inconnu (404).</summary>
    NotFound,

    /// <summary>Requête refusée (400 ou 422) : en général le nom du modèle ou ses options.</summary>
    BadRequest,

    ServerError,

    /// <summary>Pas de réponse : réseau coupé, ou le fournisseur refuse les appels depuis un navigateur (CORS). Le navigateur ne permet pas de distinguer les deux.</summary>
    Blocked,

    Timeout,

    /// <summary>Autre code de réponse.</summary>
    Unexpected,
}

public sealed record AiTestResult(AiTestOutcome Outcome, int? HttpStatus = null)
{
    public bool IsSuccess => Outcome == AiTestOutcome.Success;
}

/// <summary>Envoie une requête minimale au fournisseur pour vérifier l'adresse, le modèle et la clé.</summary>
public sealed class AiConnectionTester(HttpClient http, TimeSpan? timeout = null)
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    public async Task<AiTestResult> TestAsync(AiSettings settings, string apiKey, CancellationToken cancellationToken = default)
    {
        if (!AiEndpoint.IsAcceptable(settings.Endpoint))
        {
            return new AiTestResult(AiTestOutcome.InvalidEndpoint);
        }

        if (string.IsNullOrWhiteSpace(settings.Model))
        {
            return new AiTestResult(AiTestOutcome.ModelMissing);
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new AiTestResult(AiTestOutcome.NoKey);
        }

        using var request = BuildRequest(settings, apiKey.Trim());
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout ?? DefaultTimeout);

        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return new AiTestResult(Classify(response.StatusCode), (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AiTestResult(AiTestOutcome.Timeout);
        }
        catch (HttpRequestException)
        {
            return new AiTestResult(AiTestOutcome.Blocked);
        }
    }

    internal static HttpRequestMessage BuildRequest(AiSettings settings, string apiKey)
    {
        var model = settings.Model!.Trim();
        var body = new JsonObject { ["model"] = model, ["messages"] = Messages() };
        if (settings.Protocol == AiProtocol.AnthropicMessages)
        {
            body["max_tokens"] = 16;
        }

        var request = new HttpRequestMessage(HttpMethod.Post, RequestUrl(settings)) { Content = Json(body) };
        Authenticate(request, settings, apiKey);
        return request;
    }

    /// <summary>Adresse de l'appel « conversation » selon le protocole.</summary>
    internal static string RequestUrl(AiSettings settings)
    {
        var baseUrl = settings.Endpoint!.Trim().TrimEnd('/');
        return settings.Protocol == AiProtocol.AnthropicMessages ? $"{baseUrl}/v1/messages" : $"{baseUrl}/chat/completions";
    }

    /// <summary>Ajoute la clé dans l'en-tête que le protocole attend. La clé ne va nulle part ailleurs.</summary>
    internal static void Authenticate(HttpRequestMessage request, AiSettings settings, string apiKey)
    {
        if (settings.Protocol == AiProtocol.AnthropicMessages)
        {
            request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            request.Headers.TryAddWithoutValidation("anthropic-dangerous-direct-browser-access", "true");
        }
        else
        {
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {apiKey}");
        }
    }

    internal static AiTestOutcome Classify(HttpStatusCode status) => (int)status switch
    {
        >= 200 and < 300 => AiTestOutcome.Success,
        401 or 403 => AiTestOutcome.KeyRejected,
        402 or 429 => AiTestOutcome.QuotaOrRateLimit,
        404 => AiTestOutcome.NotFound,
        400 or 422 => AiTestOutcome.BadRequest,
        >= 500 => AiTestOutcome.ServerError,
        _ => AiTestOutcome.Unexpected,
    };

    private static JsonArray Messages() =>
        [new JsonObject { ["role"] = "user", ["content"] = "Réponds seulement : ok" }];

    // JsonObject s'écrit sans réflexion : sûr même quand l'application est réduite à la publication.
    internal static StringContent Json(JsonObject body) =>
        new(body.ToJsonString(), Encoding.UTF8, "application/json");
}
