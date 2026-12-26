using System.Text.Json;

namespace Wasl.Client.Core.Storage;

/// <summary>
/// Format JSON des documents stockés. Les noms sont en camelCase : <c>Entity.Id</c> devient la clé <c>id</c> du document.
/// Changer ce format demande une migration des données.
/// </summary>
public static class StorageJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);
}
