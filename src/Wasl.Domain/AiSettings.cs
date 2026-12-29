namespace Wasl.Domain;

/// <summary>
/// Réglages de l'IA choisie par l'utilisateur (US-011). Aucun fournisseur ni modèle n'est imposé.
/// Vit dans <see cref="AppSettings"/> : propre à l'appareil, jamais exporté ni synchronisé.
/// </summary>
public sealed class AiSettings
{
    /// <summary>Préréglage choisi (« openai », « custom »…), pour réafficher le formulaire. Vide : aucun.</summary>
    public string? PresetId { get; set; }

    public AiProtocol Protocol { get; set; } = AiProtocol.OpenAiCompatible;

    /// <summary>Adresse de base de l'API (https, ou http vers cet appareil pour un modèle local).</summary>
    public string? Endpoint { get; set; }

    public string? Model { get; set; }

    /// <summary>Le modèle sait lire des images.</summary>
    public bool ReadsImages { get; set; }

    /// <summary>Le modèle sait lire des PDF.</summary>
    public bool ReadsPdf { get; set; }

    /// <summary>Le modèle sait répondre selon un schéma JSON imposé.</summary>
    public bool StructuredOutput { get; set; }

    /// <summary>
    /// Clé d'API chiffrée (texte opaque produit par le chiffrement de l'hôte). Jamais la clé en clair.
    /// Null : aucune clé enregistrée.
    /// </summary>
    public string? EncryptedKey { get; set; }

    public AiSettings Copy() => (AiSettings)MemberwiseClone();
}
