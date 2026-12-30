using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Wasl.Application;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Client.Core;

public static class DependencyInjection
{
    /// <summary>Enregistre les services du client : horloge système, sauvegarde (qui demande le dépôt de <see cref="AppSettings"/>). Les dépôts s'ajoutent avec <see cref="AddRepository{T}"/>.</summary>
    public static IServiceCollection AddWaslClientCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IBackupService, BackupService>();
        services.TryAddSingleton<IReceiptOriginals, ReceiptOriginals>();
        return services;
    }

    /// <summary>Enregistre le dépôt d'un type d'entité en mémoire (tests, démonstration). Les données disparaissent au rechargement.</summary>
    public static IServiceCollection AddRepository<T>(this IServiceCollection services) where T : Entity
    {
        services.TryAddSingleton<IRepository<T>, InMemoryRepository<T>>();
        return services;
    }

    /// <summary>
    /// Enregistre le dépôt persistant d'un type d'entité, rangé dans la collection indiquée.
    /// La collection doit être créée par une migration (<see cref="SchemaMigrations"/>) et l'hôte doit fournir un
    /// <see cref="IDocumentStore"/> (voir <c>AddWaslBrowserStorage</c> pour le web).
    /// </summary>
    public static IServiceCollection AddDocumentRepository<T>(this IServiceCollection services, string collection) where T : Entity
    {
        services.TryAddSingleton<IRepository<T>>(provider => new DocumentRepository<T>(
            provider.GetRequiredService<IDocumentStore>(), collection, provider.GetRequiredService<TimeProvider>()));
        return services;
    }
}
