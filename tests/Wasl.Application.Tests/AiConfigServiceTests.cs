using System.Net;
using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class AiConfigServiceTests
{
    /// <summary>Faux chiffrement réversible : assez pour vérifier que seul le texte chiffré est écrit.</summary>
    private sealed class FakeCipher : ISecretCipher
    {
        public Task<string> EncryptAsync(string passphrase, string plaintext, CancellationToken cancellationToken = default) =>
            Task.FromResult($"enc[{passphrase}]{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plaintext))}");

        public Task<string?> DecryptAsync(string passphrase, string encrypted, CancellationToken cancellationToken = default)
        {
            var prefix = $"enc[{passphrase}]";
            return Task.FromResult(encrypted.StartsWith(prefix, StringComparison.Ordinal)
                ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(encrypted[prefix.Length..]))
                : null);
        }
    }

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public List<string?> Keys { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Keys.Add(request.Headers.TryGetValues("Authorization", out var values) ? values.Single() : null);
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }

    private sealed record Sut(AiConfigService Service, InMemoryRepository<AppSettings> Settings, RecordingHandler Handler);

    private static Sut Create(HttpStatusCode status = HttpStatusCode.OK)
    {
        var settings = new InMemoryRepository<AppSettings>(TimeProvider.System);
        var handler = new RecordingHandler(status);
        var service = new AiConfigService(settings, new FakeCipher(), new AiConnectionTester(new HttpClient(handler)));
        return new Sut(service, settings, handler);
    }

    private static AiConfigInput Input(string? key = "cle-secrete", string? passphrase = "phrase-secrete", string? model = "mon-modele", string? endpoint = "https://api.example.com/v1") =>
        new("custom", AiProtocol.OpenAiCompatible, endpoint, model, true, false, true, key, passphrase);

    [Fact]
    public async Task SaveAsync_stores_the_settings_and_only_the_encrypted_key()
    {
        // Arrange
        var sut = Create();

        // Act
        var result = await sut.Service.SaveAsync(Input());

        // Assert
        result.Saved.Should().BeTrue();
        var stored = (await sut.Settings.GetAsync(AppSettings.SingletonId))!.Ai;
        stored.Endpoint.Should().Be("https://api.example.com/v1");
        stored.Model.Should().Be("mon-modele");
        stored.ReadsImages.Should().BeTrue();
        stored.ReadsPdf.Should().BeFalse();
        stored.StructuredOutput.Should().BeTrue();
        stored.EncryptedKey.Should().NotBeNull().And.NotContain("cle-secrete");
        (await sut.Service.HasKeyAsync()).Should().BeTrue();
        sut.Service.IsUnlocked.Should().BeTrue("la clé vient d'être saisie");
    }

    [Fact]
    public async Task SaveAsync_refuses_a_bad_endpoint_a_missing_model_and_a_short_passphrase()
    {
        // Arrange
        var sut = Create();

        // Act
        var result = await sut.Service.SaveAsync(Input(passphrase: "court", model: " ", endpoint: "http://exemple.org"));

        // Assert
        result.Errors.Should().Equal(AiConfigError.EndpointInvalid, AiConfigError.ModelMissing, AiConfigError.PassphraseTooShort);
        (await sut.Service.HasKeyAsync()).Should().BeFalse();
        (await sut.Settings.GetAsync(AppSettings.SingletonId))?.Ai.Endpoint.Should().BeNull("rien n'est écrit en cas de refus");
    }

    [Fact]
    public async Task SaveAsync_keeps_the_stored_key_when_none_is_typed()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input());
        var before = (await sut.Service.GetAsync()).EncryptedKey;

        // Act
        var result = await sut.Service.SaveAsync(Input(key: null, passphrase: null, model: "autre-modele"));

        // Assert
        result.Saved.Should().BeTrue();
        var after = await sut.Service.GetAsync();
        after.EncryptedKey.Should().Be(before);
        after.Model.Should().Be("autre-modele");
    }

    [Fact]
    public async Task SaveAsync_without_any_key_is_allowed()
    {
        // Arrange
        var sut = Create();

        // Act
        var result = await sut.Service.SaveAsync(Input(key: null, passphrase: null));

        // Assert
        result.Saved.Should().BeTrue();
        (await sut.Service.HasKeyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task SaveAsync_keeps_the_other_local_settings()
    {
        // Arrange
        var sut = Create();
        await sut.Settings.AddAsync(new AppSettings { BackupReminderDays = 12 });

        // Act
        await sut.Service.SaveAsync(Input());

        // Assert
        (await sut.Settings.GetAsync(AppSettings.SingletonId))!.BackupReminderDays.Should().Be(12);
    }

    [Fact]
    public async Task GetAsync_returns_a_copy()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input());

        // Act
        var copy = await sut.Service.GetAsync();
        copy.Model = "modifié sans enregistrer";

        // Assert
        (await sut.Service.GetAsync()).Model.Should().Be("mon-modele");
    }

    [Fact]
    public async Task UnlockAsync_accepts_the_right_passphrase_only()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input());
        sut.Service.Lock();

        // Act
        var wrong = await sut.Service.UnlockAsync("mauvaise phrase");
        var lockedAfterWrong = !sut.Service.IsUnlocked;
        var right = await sut.Service.UnlockAsync("phrase-secrete");

        // Assert
        wrong.Should().BeFalse();
        lockedAfterWrong.Should().BeTrue();
        right.Should().BeTrue();
        sut.Service.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task UnlockAsync_is_false_when_no_key_is_stored()
    {
        // Arrange
        var sut = Create();

        // Act
        var unlocked = await sut.Service.UnlockAsync("phrase-secrete");

        // Assert
        unlocked.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteKeyAsync_removes_the_key_but_keeps_the_other_settings()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input());

        // Act
        await sut.Service.DeleteKeyAsync();

        // Assert
        (await sut.Service.HasKeyAsync()).Should().BeFalse();
        sut.Service.IsUnlocked.Should().BeFalse();
        (await sut.Service.GetAsync()).Model.Should().Be("mon-modele");
    }

    [Fact]
    public async Task TestAsync_uses_the_key_typed_in_the_form_without_saving_anything()
    {
        // Arrange
        var sut = Create();

        // Act
        var result = await sut.Service.TestAsync(Input(key: "cle-saisie"));

        // Assert
        result.IsSuccess.Should().BeTrue();
        sut.Handler.Keys.Should().Equal("Bearer cle-saisie");
        (await sut.Service.HasKeyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task TestAsync_uses_the_unlocked_key_when_the_field_is_empty()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input(key: "cle-en-memoire"));

        // Act
        var result = await sut.Service.TestAsync(Input(key: null, passphrase: null));

        // Assert
        result.IsSuccess.Should().BeTrue();
        sut.Handler.Keys.Should().Equal("Bearer cle-en-memoire");
    }

    [Fact]
    public async Task TestAsync_unlocks_the_stored_key_with_the_passphrase()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input(key: "cle-enregistree"));
        sut.Service.Lock();

        // Act
        var result = await sut.Service.TestAsync(Input(key: null, passphrase: "phrase-secrete"));

        // Assert
        result.IsSuccess.Should().BeTrue();
        sut.Handler.Keys.Should().Equal("Bearer cle-enregistree");
        sut.Service.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task TestAsync_reports_a_wrong_passphrase_without_calling_the_provider()
    {
        // Arrange
        var sut = Create();
        await sut.Service.SaveAsync(Input());
        sut.Service.Lock();

        // Act
        var result = await sut.Service.TestAsync(Input(key: null, passphrase: "mauvaise phrase"));

        // Assert
        result.Outcome.Should().Be(AiTestOutcome.WrongPassphrase);
        sut.Handler.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task TestAsync_reports_a_missing_key()
    {
        // Arrange
        var sut = Create();

        // Act
        var noKeyAnywhere = await sut.Service.TestAsync(Input(key: null, passphrase: null));
        await sut.Service.SaveAsync(Input());
        sut.Service.Lock();
        var lockedNoPassphrase = await sut.Service.TestAsync(Input(key: null, passphrase: null));

        // Assert
        noKeyAnywhere.Outcome.Should().Be(AiTestOutcome.NoKey);
        lockedNoPassphrase.Outcome.Should().Be(AiTestOutcome.NoKey);
        sut.Handler.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task TestAsync_passes_the_provider_failure_on()
    {
        // Arrange
        var sut = Create(HttpStatusCode.Unauthorized);

        // Act
        var result = await sut.Service.TestAsync(Input());

        // Assert
        result.Outcome.Should().Be(AiTestOutcome.KeyRejected);
    }

    [Fact]
    public async Task TestAsync_refuses_a_bad_endpoint_before_any_call()
    {
        // Arrange
        var sut = Create();

        // Act
        var result = await sut.Service.TestAsync(Input(endpoint: "http://exemple.org"));

        // Assert
        result.Outcome.Should().Be(AiTestOutcome.InvalidEndpoint);
        sut.Handler.Keys.Should().BeEmpty();
    }
}
