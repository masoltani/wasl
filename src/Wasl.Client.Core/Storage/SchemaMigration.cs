namespace Wasl.Client.Core.Storage;

/// <summary>Types d'opérations qu'une migration peut demander au stockage.</summary>
public static class MigrationKinds
{
    public const string CreateCollection = "createCollection";
    public const string AddIndex = "addIndex";
}

/// <summary>Une opération de migration. <see cref="Property"/> et <see cref="Unique"/> ne servent qu'à <see cref="MigrationKinds.AddIndex"/>.</summary>
public sealed record MigrationOperation(string Kind, string Collection, string? Property = null, bool Unique = false);

/// <summary>
/// Une évolution du schéma local. Décrite en données pour que chaque hôte (IndexedDB, SQLite) l'applique à sa façon.
/// Une migration livrée ne se modifie jamais : on en ajoute une nouvelle.
/// </summary>
public sealed record SchemaMigration(int Version, string Description, IReadOnlyList<MigrationOperation> Operations);
