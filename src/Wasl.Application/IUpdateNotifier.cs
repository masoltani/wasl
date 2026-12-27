namespace Wasl.Application;

/// <summary>
/// Prévient quand une nouvelle version de l'application est prête, et l'active sur demande (US-010).
/// Chaque hôte fait à sa façon : le navigateur passe par le service worker, MAUI par le magasin d'applications.
/// </summary>
public interface IUpdateNotifier
{
    /// <summary>Vrai quand une nouvelle version est téléchargée et attend l'accord de l'utilisateur.</summary>
    bool IsUpdateReady { get; }

    /// <summary>Déclenché une fois, quand <see cref="IsUpdateReady"/> devient vrai.</summary>
    event Action? UpdateReady;

    /// <summary>Commence à surveiller les mises à jour. Sans effet si déjà commencé ; ne lève pas d'exception si l'hôte ne sait pas faire.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Active la nouvelle version : l'application se recharge. Renvoie false s'il n'y en avait pas à activer.</summary>
    Task<bool> ApplyAsync(CancellationToken cancellationToken = default);
}
