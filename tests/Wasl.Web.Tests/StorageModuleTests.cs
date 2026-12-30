using AwesomeAssertions;

namespace Wasl.Web.Tests;

/// <summary>
/// Contrôle statique du module JavaScript de stockage. Son comportement réel est vérifié dans un navigateur (voir
/// docs/specifications-techniques.md, « Tests du stockage ») ; ici on s'assure que le contrat appelé par C# existe.
/// </summary>
public class StorageModuleTests
{
    private static readonly string ModulePath = Path.Combine(
        RepoPaths.Root, "src", "Wasl.Client.Web", "wwwroot", "js", "wasl-storage.js");

    [Theory]
    [InlineData("open")]
    [InlineData("get")]
    [InlineData("getAll")]
    [InlineData("add")]
    [InlineData("put")]
    [InlineData("requestPersistence")]
    public void The_module_exports_the_function_called_from_csharp(string function)
    {
        // Arrange
        var source = File.ReadAllText(ModulePath);

        // Act
        var exported = source.Contains($"export function {function}(") || source.Contains($"export async function {function}(");

        // Assert
        exported.Should().BeTrue($"IndexedDbDocumentStore et IndexedDbConnection appellent « {function} »");
    }

    [Fact]
    public void The_module_has_no_external_dependency()
    {
        // Arrange
        var source = File.ReadAllText(ModulePath);

        // Act
        var imports = source.Contains("import ") || source.Contains("require(");

        // Assert
        imports.Should().BeFalse("un module sans dépendance garde le contrôle des licences simple");
    }

    [Theory]
    [InlineData("canShareFiles")]
    [InlineData("download")]
    [InlineData("share")]
    public void The_files_module_exports_the_function_called_from_csharp(string function)
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Wasl.Client.Web", "wwwroot", "js", "wasl-files.js"));

        // Act
        var exported = source.Contains($"export function {function}(") || source.Contains($"export async function {function}(");

        // Assert
        exported.Should().BeTrue($"BrowserFileSaver appelle « {function} »");
    }

    [Theory]
    [InlineData("watch")]
    [InlineData("apply")]
    public void The_updates_module_exports_the_function_called_from_csharp(string function)
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Wasl.Client.Web", "wwwroot", "js", "wasl-updates.js"));

        // Act
        var exported = source.Contains($"export function {function}(") || source.Contains($"export async function {function}(");

        // Assert
        exported.Should().BeTrue($"BrowserUpdateNotifier appelle « {function} »");
    }

    [Theory]
    [InlineData("encrypt")]
    [InlineData("decrypt")]
    public void The_secrets_module_exports_the_function_called_from_csharp(string function)
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Wasl.Client.Web", "wwwroot", "js", "wasl-secrets.js"));

        // Act
        var exported = source.Contains($"export function {function}(") || source.Contains($"export async function {function}(");

        // Assert
        exported.Should().BeTrue($"BrowserSecretCipher appelle « {function} »");
    }

    [Fact]
    public void The_secrets_module_has_no_external_dependency_and_no_network_call()
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Wasl.Client.Web", "wwwroot", "js", "wasl-secrets.js"));

        // Act
        var forbidden = new[] { "import ", "require(", "fetch(", "XMLHttpRequest", "localStorage", "console." }
            .Where(source.Contains)
            .ToList();

        // Assert
        forbidden.Should().BeEmpty("le module chiffre seulement : il ne lit pas le réseau et n'écrit ni journal ni stockage");
    }

    [Fact]
    public void The_images_module_exports_resize_and_has_no_external_dependency()
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Wasl.Client.Web", "wwwroot", "js", "wasl-images.js"));

        // Act
        var exported = source.Contains("export async function resize(");
        var forbidden = new[] { "import ", "require(", "fetch(", "XMLHttpRequest", "localStorage" }.Where(source.Contains).ToList();

        // Assert
        exported.Should().BeTrue("BrowserImageResizer appelle « resize »");
        forbidden.Should().BeEmpty("l'image ne doit ni quitter l'appareil ni être gardée par ce module");
    }
}
