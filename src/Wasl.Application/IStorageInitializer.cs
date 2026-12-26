namespace Wasl.Application;

/// <summary>Prépare le stockage local (ouverture, migrations, demande de persistance) avant que l'interface n'en dépende.</summary>
public interface IStorageInitializer
{
    /// <summary>
    /// Initialise le stockage et renvoie son état. Ne lève jamais d'exception : un échec devient un <see cref="StorageStatus"/>
    /// non disponible. Un succès est mémorisé ; après un échec, un nouvel appel retente l'initialisation.
    /// </summary>
    Task<StorageStatus> InitializeAsync(CancellationToken cancellationToken = default);
}
