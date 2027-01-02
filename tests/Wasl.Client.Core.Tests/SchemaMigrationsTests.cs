using System.Text.Json;
using AwesomeAssertions;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Core.Tests;

public class SchemaMigrationsTests
{
    private static SchemaMigration Migration(int version, params MigrationOperation[] operations) =>
        new(version, $"Migration {version}", operations);

    private static MigrationOperation Create(string collection) => new(MigrationKinds.CreateCollection, collection);

    [Fact]
    public void The_shipped_history_is_valid()
    {
        // Arrange
        var migrations = SchemaMigrations.All;

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void CurrentVersion_is_the_version_of_the_last_migration()
    {
        // Arrange
        var last = SchemaMigrations.All[^1];

        // Act
        var current = SchemaMigrations.CurrentVersion;

        // Assert
        current.Should().Be(last.Version);
    }

    [Fact]
    public void Migration_1_is_frozen()
    {
        // Arrange
        // Une migration livrée ne change jamais. Si ce test échoue, ne pas l'adapter : ajouter une migration 2.
        var expected = """{"version":1,"description":"Collection des tickets de caisse","operations":[{"kind":"createCollection","collection":"receipts","property":null,"unique":false}]}""";

        // Act
        var actual = JsonSerializer.Serialize(SchemaMigrations.All[0], StorageJson.Options);

        // Assert
        actual.Should().Be(expected);
    }

    [Fact]
    public void Migration_2_is_frozen()
    {
        // Arrange
        // Une migration livrée ne change jamais. Si ce test échoue, ne pas l'adapter : ajouter une migration 3.
        var expected = """{"version":2,"description":"Collection des reglages locaux","operations":[{"kind":"createCollection","collection":"settings","property":null,"unique":false}]}""";

        // Act
        var actual = JsonSerializer.Serialize(SchemaMigrations.All[1], StorageJson.Options);

        // Assert
        actual.Should().Be(expected);
    }

    [Fact]
    public void Migration_3_is_frozen()
    {
        // Arrange
        // Une migration livrée ne change jamais. Si ce test échoue, ne pas l'adapter : ajouter une migration 4.
        var expected = """{"version":3,"description":"Collection des originaux de tickets","operations":[{"kind":"createCollection","collection":"receiptOriginals","property":null,"unique":false}]}""";

        // Act
        var actual = JsonSerializer.Serialize(SchemaMigrations.All[2], StorageJson.Options);

        // Assert
        actual.Should().Be(expected);
    }

    [Fact]
    public void Migration_4_is_frozen()
    {
        // Arrange
        // Une migration livrée ne change jamais. Si ce test échoue, ne pas l'adapter : ajouter une migration 5.
        var expected = """{"version":4,"description":"Collection des tickets a extraire plus tard","operations":[{"kind":"createCollection","collection":"pendingScans","property":null,"unique":false}]}""";

        // Act
        var actual = JsonSerializer.Serialize(SchemaMigrations.All[3], StorageJson.Options);

        // Assert
        actual.Should().Be(expected);
    }

    [Fact]
    public void Migration_5_is_frozen()
    {
        // Arrange
        // Une migration livrée ne change jamais. Si ce test échoue, ne pas l'adapter : ajouter une migration 6.
        var expected = """{"version":5,"description":"Collection des produits du catalogue","operations":[{"kind":"createCollection","collection":"products","property":null,"unique":false}]}""";

        // Act
        var actual = JsonSerializer.Serialize(SchemaMigrations.All[4], StorageJson.Options);

        // Assert
        actual.Should().Be(expected);
    }

    [Fact]
    public void Every_collection_is_classified_for_backup_exactly_once()
    {
        // Arrange
        // Une collection oubliée ici ne serait jamais sauvegardée : ajouter chaque nouvelle collection à BackupFormat.
        var collections = SchemaMigrations.Collections;

        // Act
        var classified = BackupFormat.BackedUpCollections.Concat(BackupFormat.OptionalCollections).Concat(BackupFormat.LocalOnlyCollections).ToList();

        // Assert
        classified.Should().BeEquivalentTo(collections);
        classified.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Validate_rejects_an_empty_history()
    {
        // Arrange
        var migrations = Array.Empty<SchemaMigration>();

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Validate_rejects_a_history_that_does_not_start_at_1()
    {
        // Arrange
        var migrations = new[] { Migration(2, Create("a")) };

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*version 2*");
    }

    [Fact]
    public void Validate_rejects_a_gap_between_versions()
    {
        // Arrange
        var migrations = new[] { Migration(1, Create("a")), Migration(3, Create("b")) };

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*version 3*");
    }

    [Fact]
    public void Validate_rejects_a_migration_without_operations()
    {
        // Arrange
        var migrations = new[] { Migration(1) };

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*aucune opération*");
    }

    [Fact]
    public void Validate_rejects_an_index_without_property()
    {
        // Arrange
        var migrations = new[] { Migration(1, new MigrationOperation(MigrationKinds.AddIndex, "a")) };

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*propriété*");
    }

    [Fact]
    public void Validate_rejects_an_unknown_operation_kind()
    {
        // Arrange
        var migrations = new[] { Migration(1, new MigrationOperation("dropEverything", "a")) };

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*dropEverything*");
    }

    [Fact]
    public void Validate_accepts_an_index_added_by_a_later_migration()
    {
        // Arrange
        var migrations = new[]
        {
            Migration(1, Create("a")),
            Migration(2, new MigrationOperation(MigrationKinds.AddIndex, "a", "name")),
        };

        // Act
        var act = () => SchemaMigrations.Validate(migrations);

        // Assert
        act.Should().NotThrow();
    }
}
