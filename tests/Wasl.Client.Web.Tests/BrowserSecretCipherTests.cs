using AwesomeAssertions;
using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web.Tests;

public class BrowserSecretCipherTests
{
    private static (BrowserSecretCipher Cipher, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut()
    {
        var module = new FakeJsModule();
        var runtime = new FakeJsRuntime(module);
        return (new BrowserSecretCipher(runtime), runtime, module);
    }

    [Fact]
    public async Task EncryptAsync_calls_the_secrets_module()
    {
        // Arrange
        var (cipher, runtime, module) = CreateSut();
        module.Handlers["encrypt"] = _ => "{\"v\":1}";

        // Act
        var result = await cipher.EncryptAsync("phrase", "secret");

        // Assert
        result.Should().Be("{\"v\":1}");
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-secrets.js");
        var call = module.Calls.Single();
        call.Function.Should().Be("encrypt");
        call.Args.Should().Equal("phrase", "secret");
    }

    [Fact]
    public async Task DecryptAsync_returns_the_text_or_null()
    {
        // Arrange
        var (cipher, _, module) = CreateSut();
        module.Handlers["decrypt"] = args => (string)args[0]! == "bonne" ? "secret" : null;

        // Act
        var right = await cipher.DecryptAsync("bonne", "blob");
        var wrong = await cipher.DecryptAsync("mauvaise", "blob");

        // Assert
        right.Should().Be("secret");
        wrong.Should().BeNull();
        module.Calls.Select(call => call.Function).Should().OnlyContain(name => name == "decrypt");
    }

    [Fact]
    public async Task The_module_is_imported_once()
    {
        // Arrange
        var (cipher, runtime, module) = CreateSut();
        module.Handlers["encrypt"] = _ => "x";

        // Act
        await cipher.EncryptAsync("p", "a");
        await cipher.EncryptAsync("p", "b");

        // Assert
        runtime.Imports.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_javascript_failure_becomes_a_cipher_exception()
    {
        // Arrange
        var (cipher, _, module) = CreateSut();
        module.Handlers["encrypt"] = _ => throw new JSException("WebCrypto indisponible");
        module.Handlers["decrypt"] = _ => throw new JSException("WebCrypto indisponible");

        // Act
        var encrypt = () => cipher.EncryptAsync("p", "a");
        var decrypt = () => cipher.DecryptAsync("p", "a");

        // Assert
        await encrypt.Should().ThrowAsync<SecretCipherException>();
        await decrypt.Should().ThrowAsync<SecretCipherException>();
    }
}
