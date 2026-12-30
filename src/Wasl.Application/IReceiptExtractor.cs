namespace Wasl.Application;

/// <summary>Image d'un ticket prête à être envoyée : déjà réduite, en base 64 (voir <see cref="IImageResizer"/>).</summary>
public sealed record ExtractionImage(string Base64, string MimeType);

public enum ExtractionStatus
{
    Success,

    /// <summary>Adresse ou modèle non renseignés : l'IA n'est pas configurée (US-011).</summary>
    NotConfigured,

    /// <summary>Le modèle n'est pas déclaré comme lisant les images.</summary>
    ImagesNotSupported,

    /// <summary>La clé est enregistrée mais pas déverrouillée : la phrase secrète est demandée.</summary>
    KeyLocked,

    /// <summary>Pas de clé du tout.</summary>
    NoKey,

    /// <summary>Le fournisseur n'a pas répondu correctement (voir <see cref="ExtractionResult.Transport"/>).</summary>
    ProviderError,

    /// <summary>Réponse inexploitable, même après la relance.</summary>
    InvalidResponse,
}

/// <summary>Jetons consommés, tels que le fournisseur les annonce. Sert à estimer le coût (US-013).</summary>
public readonly record struct ExtractionUsage(long InputTokens, long OutputTokens)
{
    public static ExtractionUsage None => default;

    public static ExtractionUsage operator +(ExtractionUsage left, ExtractionUsage right) =>
        new(left.InputTokens + right.InputTokens, left.OutputTokens + right.OutputTokens);
}

/// <summary>Résultat d'une extraction. Le modèle et la version du prompt accompagnent toujours le résultat.</summary>
public sealed class ExtractionResult
{
    public required ExtractionStatus Status { get; init; }

    public ExtractedReceipt? Receipt { get; init; }

    public IReadOnlyList<ExtractionWarning> Warnings { get; init; } = [];

    /// <summary>Texte exact renvoyé par l'IA lors de la dernière tentative, pour juger la qualité.</summary>
    public string? RawResponse { get; init; }

    /// <summary>Problèmes de la dernière réponse invalide.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    /// <summary>Cause réseau ou HTTP quand <see cref="Status"/> vaut <see cref="ExtractionStatus.ProviderError"/>.</summary>
    public AiTestOutcome? Transport { get; init; }

    public int? HttpStatus { get; init; }

    public string? Model { get; init; }

    public string PromptVersion { get; init; } = ExtractionSchema.PromptVersion;

    /// <summary>Nombre d'appels faits au fournisseur : 1, ou 2 après une relance.</summary>
    public int Attempts { get; init; }

    /// <summary>Jetons de tous les appels faits (zéro si le fournisseur ne les annonce pas).</summary>
    public ExtractionUsage Usage { get; init; }

    public bool IsSuccess => Status == ExtractionStatus.Success;
}

/// <summary>Lit un ticket avec l'IA choisie par l'utilisateur. Rien n'est enregistré : le résultat est un brouillon.</summary>
public interface IReceiptExtractor
{
    Task<ExtractionResult> ExtractAsync(ExtractionImage image, CancellationToken cancellationToken = default);

    /// <summary>Lit un ticket photographié en plusieurs images (ticket long, US-017), dans l'ordre du haut vers le bas. Elles partent dans le même appel.</summary>
    Task<ExtractionResult> ExtractAsync(IReadOnlyList<ExtractionImage> images, CancellationToken cancellationToken = default);
}

/// <summary>Image réduite, prête à envoyer.</summary>
public sealed record ResizedImage(string Base64, string MimeType, int Width, int Height);

/// <summary>Réduit une image avant l'envoi. Fourni par l'hôte (canvas du navigateur sur le web).</summary>
public interface IImageResizer
{
    /// <summary>Image réduite à <paramref name="maxSide"/> pixels sur le grand côté (jamais agrandie), en JPEG ; null si le format n'est pas lisible par cet appareil.</summary>
    Task<ResizedImage?> ResizeAsync(byte[] content, string mimeType, int maxSide, CancellationToken cancellationToken = default);
}
