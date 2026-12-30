using Wasl.Domain;

namespace Wasl.ExtractionBenchmark;

/// <summary>Fichier de configuration de la mesure. Les clés ne s'y trouvent jamais : on y nomme la variable d'environnement qui les contient.</summary>
internal sealed class BenchmarkConfig
{
    /// <summary>Dossier des tickets de test : images et saisies de référence. Doit être hors de tout dépôt Git.</summary>
    public string Tickets { get; set; } = string.Empty;

    public List<ModelConfig> Models { get; set; } = [];
}

internal sealed class ModelConfig
{
    /// <summary>Nom court pour le rapport.</summary>
    public string Name { get; set; } = string.Empty;

    public AiProtocol Protocol { get; set; } = AiProtocol.OpenAiCompatible;

    public string Endpoint { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public bool ReadsImages { get; set; } = true;

    public bool StructuredOutput { get; set; }

    /// <summary>Nom de la variable d'environnement qui contient la clé d'API.</summary>
    public string ApiKeyVariable { get; set; } = string.Empty;

    /// <summary>Prix par million de jetons d'entrée, en devise. Laisser vide pour ne pas estimer le coût.</summary>
    public decimal? InputPricePerMillion { get; set; }

    public decimal? OutputPricePerMillion { get; set; }

    public string Currency { get; set; } = "EUR";
}
