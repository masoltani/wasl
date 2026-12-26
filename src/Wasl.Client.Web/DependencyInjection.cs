using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Wasl.Application;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Web;

public static class DependencyInjection
{
    /// <summary>
    /// Enregistre le stockage du navigateur (IndexedDB) : le magasin de documents et l'initialiseur appelé au démarrage.
    /// À combiner avec <c>AddDocumentRepository</c> pour chaque type d'entité.
    /// </summary>
    public static IServiceCollection AddWaslBrowserStorage(this IServiceCollection services)
    {
        services.TryAddSingleton<IndexedDbConnection>();
        services.TryAddSingleton<IStorageInitializer>(provider => provider.GetRequiredService<IndexedDbConnection>());
        services.TryAddSingleton<IDocumentStore, IndexedDbDocumentStore>();
        return services;
    }
}
