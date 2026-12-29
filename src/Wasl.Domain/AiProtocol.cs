namespace Wasl.Domain;

/// <summary>Façon de parler au fournisseur d'IA. Deux protocoles couvrent la plupart des services.</summary>
public enum AiProtocol
{
    /// <summary>API « chat completions » compatible OpenAI (OpenAI, Mistral, Gemini, OpenRouter, Ollama…). Clé en <c>Authorization: Bearer</c>.</summary>
    OpenAiCompatible,

    /// <summary>API « messages » d'Anthropic. Clé en <c>x-api-key</c>.</summary>
    AnthropicMessages,
}
