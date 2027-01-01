namespace Wasl.Domain;

/// <summary>Fichier d'un ticket gardé dans la file : image déjà réduite ou PDF, en base 64.</summary>
public sealed record ScanFile(string Name, string MimeType, string Base64);

public enum PendingScanStatus
{
    /// <summary>Pas encore lu (ou lecture reportée : pas de réseau, clé verrouillée...). La dernière cause est gardée.</summary>
    Waiting,

    /// <summary>La lecture a échoué pour de bon (réponse inexploitable, clé refusée...). Elle ne repart que sur demande.</summary>
    Failed,

    /// <summary>Lu : le brouillon attend d'être relu et enregistré.</summary>
    Ready,
}

/// <summary>
/// Ticket pris en photo (ou importé) dont la lecture par l'IA est faite plus tard, par exemple parce qu'il n'y avait pas de réseau (US-021).
/// Données propres à l'appareil : jamais exportées. Les fichiers sont effacés dès que l'entrée disparaît de la file.
/// </summary>
public sealed class PendingScan : Entity
{
    /// <summary>Fichiers à envoyer à l'IA, dans l'ordre du ticket.</summary>
    public List<ScanFile> Files { get; set; } = [];

    /// <summary>PDF d'origine, gardé comme preuve d'achat (US-019) ; null pour des photos, ou si le PDF est trop lourd.</summary>
    public ScanFile? PdfSource { get; set; }

    /// <summary>Vrai si l'original est un PDF trop lourd pour être conservé.</summary>
    public bool OriginalsSkipped { get; set; }

    public PendingScanStatus Status { get; set; } = PendingScanStatus.Waiting;

    /// <summary>Cause de la dernière tentative ratée : nom d'un <c>ExtractionStatus</c>. Null si aucune tentative n'a échoué.</summary>
    public string? FailureStatus { get; set; }

    /// <summary>Précision réseau ou HTTP : nom d'un <c>AiTestOutcome</c> quand le fournisseur n'a pas répondu correctement.</summary>
    public string? FailureTransport { get; set; }

    public int? FailureHttpStatus { get; set; }

    /// <summary>Problèmes relevés dans une réponse inexploitable.</summary>
    public string? FailureDetail { get; set; }

    /// <summary>Nombre de tentatives de lecture.</summary>
    public int Attempts { get; set; }

    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>Ce que l'IA a lu (JSON du schéma d'extraction), une fois <see cref="Status"/> prêt.</summary>
    public string? ExtractedJson { get; set; }

    public string? Model { get; set; }

    public string? PromptVersion { get; set; }
}
