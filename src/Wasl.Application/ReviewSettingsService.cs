using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Règles pour repérer les lignes douteuses (US-016).</summary>
public static class LineDoubt
{
    public const double DefaultThreshold = 0.8;

    /// <summary>Une ligne est douteuse si l'IA a donné une confiance strictement inférieure au seuil. Sans score, elle n'est pas signalée.</summary>
    public static bool IsDoubtful(double? confidence, double threshold) => confidence is { } value && value < threshold;
}

/// <summary>Réglage local du seuil de confiance (US-016). Stocké dans les réglages de l'appareil, jamais exporté.</summary>
public sealed class ReviewSettingsService(IRepository<AppSettings> settings)
{
    /// <summary>Seuil actuel, entre 0 et 1.</summary>
    public async Task<double> GetThresholdAsync(CancellationToken cancellationToken = default)
    {
        var current = await settings.GetAsync(AppSettings.SingletonId, cancellationToken);
        var value = current?.ReviewConfidenceThreshold ?? LineDoubt.DefaultThreshold;
        return double.IsNaN(value) ? LineDoubt.DefaultThreshold : Math.Clamp(value, 0, 1);
    }

    /// <summary>Enregistre le seuil. Une valeur hors de 0 à 1 est refusée.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Le seuil n'est pas entre 0 et 1.</exception>
    public async Task SetThresholdAsync(double threshold, CancellationToken cancellationToken = default)
    {
        if (double.IsNaN(threshold) || threshold is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), "Le seuil doit être compris entre 0 et 1.");
        }

        var current = await settings.GetAsync(AppSettings.SingletonId, cancellationToken);
        if (current is null)
        {
            try
            {
                await settings.AddAsync(new AppSettings { ReviewConfidenceThreshold = threshold }, cancellationToken);
                return;
            }
            catch (InvalidOperationException)
            {
                current = await settings.GetAsync(AppSettings.SingletonId, cancellationToken)
                    ?? throw new InvalidOperationException("Réglages locaux illisibles.");
            }
        }

        current.ReviewConfidenceThreshold = threshold;
        await settings.UpdateAsync(current, cancellationToken);
    }
}
