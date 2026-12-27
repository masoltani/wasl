using Microsoft.Extensions.DependencyInjection;

namespace Wasl.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Enregistre les services de la couche application. Elle attend de l'hôte un <see cref="TimeProvider"/>
    /// (fourni par <c>AddWaslClientCore</c>) et un <c>IRepository&lt;Receipt&gt;</c>.
    /// </summary>
    public static IServiceCollection AddWaslApplication(this IServiceCollection services)
    {
        services.AddSingleton<PurchaseService>();
        services.AddSingleton<SpendingService>();
        return services;
    }
}
