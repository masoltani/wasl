using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Préréglage de fournisseur : pré-remplit le protocole et l'adresse. Le modèle reste au choix de l'utilisateur.</summary>
public sealed record AiPreset(string Id, string Name, AiProtocol Protocol, string Endpoint);

/// <summary>
/// Fournisseurs courants, proposés sans être imposés. Aucun nom de modèle n'est enregistré ici : ils changent
/// trop souvent. L'utilisateur peut toujours choisir « Personnalisé » et tout saisir.
/// </summary>
public static class AiPresets
{
    public const string CustomId = "custom";

    public static IReadOnlyList<AiPreset> All { get; } =
    [
        new("openai", "OpenAI", AiProtocol.OpenAiCompatible, "https://api.openai.com/v1"),
        new("anthropic", "Anthropic", AiProtocol.AnthropicMessages, "https://api.anthropic.com"),
        new("gemini", "Google Gemini", AiProtocol.OpenAiCompatible, "https://generativelanguage.googleapis.com/v1beta/openai"),
        new("mistral", "Mistral", AiProtocol.OpenAiCompatible, "https://api.mistral.ai/v1"),
        new("openrouter", "OpenRouter", AiProtocol.OpenAiCompatible, "https://openrouter.ai/api/v1"),
        new("ollama", "Ollama (sur cet appareil)", AiProtocol.OpenAiCompatible, "http://localhost:11434/v1"),
    ];

    public static AiPreset? Find(string? id) => All.FirstOrDefault(preset => preset.Id == id);
}

/// <summary>Contrôle de l'adresse de l'API : la clé ne part jamais en clair sur le réseau.</summary>
public static class AiEndpoint
{
    /// <summary>Adresse https, ou http vers cet appareil (localhost) pour un modèle local.</summary>
    public static bool IsAcceptable(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || !Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return true;
        }

        return uri.Scheme == Uri.UriSchemeHttp
            && (uri.Host is "localhost" or "127.0.0.1" or "[::1]" or "::1");
    }
}
