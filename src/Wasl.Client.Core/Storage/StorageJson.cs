using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wasl.Client.Core.Storage;

/// <summary>
/// Format JSON des documents stockés. Les noms sont en camelCase : <c>Entity.Id</c> devient la clé <c>id</c> du document.
/// Les énumérations sont écrites en texte (« card », « mealVoucher »), pas en numéro : réordonner une énumération ne casse pas les données.
/// Changer ce format demande une migration des données.
/// </summary>
public static class StorageJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
