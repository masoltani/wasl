namespace Wasl.Domain;

/// <summary>
/// Réglages locaux de l'application, un seul document par appareil. Jamais exportés ni synchronisés :
/// ils décrivent cet appareil (dernière sauvegarde faite ici, rappel choisi ici).
/// </summary>
public sealed class AppSettings : Entity
{
    /// <summary>Identifiant fixe du document unique, pour le retrouver sans le chercher.</summary>
    public static readonly Guid SingletonId = new("00000000-0000-7000-8000-000000000001");

    public AppSettings()
    {
        Id = SingletonId;
    }

    /// <summary>Délai, en jours, après lequel l'application rappelle de sauvegarder. 0 désactive le rappel.</summary>
    public int BackupReminderDays { get; set; } = 30;

    /// <summary>Dernier export réussi depuis cet appareil ; null s'il n'y en a jamais eu.</summary>
    public DateTimeOffset? LastExportAt { get; set; }

    /// <summary>Le rappel est reporté jusqu'à cette date (bouton « Plus tard »).</summary>
    public DateTimeOffset? ReminderSnoozedUntil { get; set; }

    /// <summary>Seuil de confiance (0 à 1) sous lequel une ligne lue par l'IA est signalée « à relire » (US-016).</summary>
    public double ReviewConfidenceThreshold { get; set; } = 0.8;

    /// <summary>IA choisie pour lire les tickets (US-011). La clé y est chiffrée ; ce document n'est jamais exporté.</summary>
    public AiSettings Ai { get; set; } = new();
}
