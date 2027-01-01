namespace Wasl.Application;

/// <summary>
/// Dit si l'appareil a du réseau et prévient quand cela change (US-021). Chaque hôte fait à sa façon : le navigateur écoute
/// les événements « online » et « offline ». Ce n'est qu'un indice : « en ligne » ne garantit pas que le fournisseur d'IA répond.
/// </summary>
public interface INetworkStatus
{
    /// <summary>Vrai si l'appareil se croit en ligne. Vrai aussi quand l'hôte ne sait pas le dire.</summary>
    bool IsOnline { get; }

    /// <summary>Déclenché quand <see cref="IsOnline"/> change.</summary>
    event Action? Changed;

    /// <summary>Commence à surveiller. Sans effet si déjà commencé ; ne lève pas d'exception si l'hôte ne sait pas faire.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);
}
