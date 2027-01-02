namespace Wasl.Client.Core.Storage;

/// <summary>
/// Historique des migrations du schéma local. La version de la base est celle de la dernière migration.
/// <b>Règle : ne jamais modifier une migration déjà livrée.</b> Une évolution = une nouvelle entrée à la fin, avec la
/// version suivante. Le test <c>SchemaMigrationsTests</c> fige le contenu des migrations existantes.
/// </summary>
public static class SchemaMigrations
{
    public const string DatabaseName = "wasl";

    public static IReadOnlyList<SchemaMigration> All { get; } =
    [
        new(1, "Collection des tickets de caisse",
        [
            new(MigrationKinds.CreateCollection, "receipts"),
        ]),
        new(2, "Collection des reglages locaux",
        [
            new(MigrationKinds.CreateCollection, "settings"),
        ]),
        new(3, "Collection des originaux de tickets",
        [
            new(MigrationKinds.CreateCollection, "receiptOriginals"),
        ]),
        new(4, "Collection des tickets a extraire plus tard",
        [
            new(MigrationKinds.CreateCollection, "pendingScans"),
        ]),
        new(5, "Collection des produits du catalogue",
        [
            new(MigrationKinds.CreateCollection, "products"),
        ]),
    ];

    /// <summary>Toutes les collections créées par les migrations.</summary>
    public static IReadOnlyList<string> Collections { get; } = All
        .SelectMany(migration => migration.Operations)
        .Where(operation => operation.Kind == MigrationKinds.CreateCollection)
        .Select(operation => operation.Collection)
        .ToList();

    public static int CurrentVersion => All[^1].Version;

    /// <summary>Vérifie qu'un historique est cohérent : versions 1, 2, 3... sans trou, opérations valides.</summary>
    /// <exception cref="InvalidOperationException">L'historique est incohérent.</exception>
    public static void Validate(IReadOnlyList<SchemaMigration> migrations)
    {
        if (migrations.Count == 0)
        {
            throw new InvalidOperationException("Aucune migration définie.");
        }

        for (var index = 0; index < migrations.Count; index++)
        {
            var migration = migrations[index];
            var expected = index + 1;

            if (migration.Version != expected)
            {
                throw new InvalidOperationException(
                    $"La migration en position {expected} porte la version {migration.Version} ; les versions doivent se suivre (1, 2, 3...).");
            }

            if (migration.Operations.Count == 0)
            {
                throw new InvalidOperationException($"La migration {migration.Version} ne contient aucune opération.");
            }

            foreach (var operation in migration.Operations)
            {
                ValidateOperation(migration.Version, operation);
            }
        }
    }

    private static void ValidateOperation(int version, MigrationOperation operation)
    {
        if (string.IsNullOrWhiteSpace(operation.Collection))
        {
            throw new InvalidOperationException($"Migration {version} : une opération n'a pas de collection.");
        }

        switch (operation.Kind)
        {
            case MigrationKinds.CreateCollection:
                break;
            case MigrationKinds.AddIndex when !string.IsNullOrWhiteSpace(operation.Property):
                break;
            case MigrationKinds.AddIndex:
                throw new InvalidOperationException($"Migration {version} : un index sur « {operation.Collection} » n'a pas de propriété.");
            default:
                throw new InvalidOperationException($"Migration {version} : type d'opération inconnu « {operation.Kind} ».");
        }
    }
}
