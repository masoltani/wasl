using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Saisie du formulaire de configuration de l'IA. Les champs de clé et de phrase secrète vides valent « inchangé ».</summary>
public sealed record AiConfigInput(
    string? PresetId,
    AiProtocol Protocol,
    string? Endpoint,
    string? Model,
    bool ReadsImages,
    bool ReadsPdf,
    bool StructuredOutput,
    string? ApiKey,
    string? Passphrase);

public enum AiConfigError
{
    EndpointInvalid,
    ModelMissing,

    /// <summary>Une clé est saisie sans phrase secrète d'au moins <see cref="AiConfigService.MinPassphraseLength"/> caractères.</summary>
    PassphraseTooShort,
}

public sealed record AiConfigSaveResult(IReadOnlyList<AiConfigError> Errors)
{
    public bool Saved => Errors.Count == 0;
}

/// <summary>
/// Réglages de l'IA et clé d'API (US-011). La clé est chiffrée avec une phrase secrète avant d'être écrite, et déchiffrée
/// seulement à la demande ; une fois déchiffrée (ou saisie), elle reste en mémoire jusqu'au rechargement de l'application.
/// Elle n'est jamais écrite ailleurs ni envoyée à un autre service que le fournisseur choisi.
/// </summary>
public sealed class AiConfigService(
    IRepository<AppSettings> settings,
    ISecretCipher cipher,
    AiConnectionTester tester)
{
    public const int MinPassphraseLength = 8;

    private string? _sessionKey;

    /// <summary>La clé est disponible en mémoire pour cette session.</summary>
    public bool IsUnlocked => _sessionKey is not null;

    /// <summary>La clé en clair si elle est déverrouillée, sinon null. Réservé aux appels au fournisseur choisi : ne jamais l'afficher, l'écrire ni l'envoyer ailleurs.</summary>
    public string? GetUnlockedKey() => _sessionKey;

    /// <summary>Copie des réglages actuels (jamais la clé en clair).</summary>
    public async Task<AiSettings> GetAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Ai.Copy();

    public async Task<bool> HasKeyAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Ai.EncryptedKey is not null;

    public async Task<AiConfigSaveResult> SaveAsync(AiConfigInput input, CancellationToken cancellationToken = default)
    {
        var errors = new List<AiConfigError>();
        if (!AiEndpoint.IsAcceptable(input.Endpoint))
        {
            errors.Add(AiConfigError.EndpointInvalid);
        }

        if (string.IsNullOrWhiteSpace(input.Model))
        {
            errors.Add(AiConfigError.ModelMissing);
        }

        var newKey = string.IsNullOrWhiteSpace(input.ApiKey) ? null : input.ApiKey.Trim();
        if (newKey is not null && (input.Passphrase is null || input.Passphrase.Length < MinPassphraseLength))
        {
            errors.Add(AiConfigError.PassphraseTooShort);
        }

        if (errors.Count > 0)
        {
            return new AiConfigSaveResult(errors);
        }

        var encrypted = newKey is null ? null : await cipher.EncryptAsync(input.Passphrase!, newKey, cancellationToken);

        var current = await LoadAsync(cancellationToken);
        current.Ai = new AiSettings
        {
            PresetId = input.PresetId,
            Protocol = input.Protocol,
            Endpoint = input.Endpoint!.Trim(),
            Model = input.Model!.Trim(),
            ReadsImages = input.ReadsImages,
            ReadsPdf = input.ReadsPdf,
            StructuredOutput = input.StructuredOutput,
            EncryptedKey = encrypted ?? current.Ai.EncryptedKey,
        };
        await settings.UpdateAsync(current, cancellationToken);

        if (newKey is not null)
        {
            _sessionKey = newKey;
        }

        return new AiConfigSaveResult([]);
    }

    /// <summary>Déchiffre la clé enregistrée. Faux si la phrase secrète est mauvaise ou s'il n'y a pas de clé.</summary>
    public async Task<bool> UnlockAsync(string? passphrase, CancellationToken cancellationToken = default)
    {
        var encrypted = (await LoadAsync(cancellationToken)).Ai.EncryptedKey;
        if (encrypted is null || string.IsNullOrEmpty(passphrase))
        {
            return false;
        }

        var key = await cipher.DecryptAsync(passphrase, encrypted, cancellationToken);
        if (key is null)
        {
            return false;
        }

        _sessionKey = key;
        return true;
    }

    /// <summary>Oublie la clé en mémoire ; la version chiffrée reste enregistrée.</summary>
    public void Lock() => _sessionKey = null;

    /// <summary>Supprime la clé enregistrée et celle de la mémoire. Les autres réglages restent.</summary>
    public async Task DeleteKeyAsync(CancellationToken cancellationToken = default)
    {
        var current = await LoadAsync(cancellationToken);
        current.Ai.EncryptedKey = null;
        await settings.UpdateAsync(current, cancellationToken);
        _sessionKey = null;
    }

    /// <summary>
    /// Teste les réglages saisis (même non enregistrés). La clé vient, dans l'ordre : du champ saisi, de la mémoire,
    /// puis de la clé enregistrée si la phrase secrète est saisie.
    /// </summary>
    public async Task<AiTestResult> TestAsync(AiConfigInput input, CancellationToken cancellationToken = default)
    {
        if (!AiEndpoint.IsAcceptable(input.Endpoint))
        {
            return new AiTestResult(AiTestOutcome.InvalidEndpoint);
        }

        if (string.IsNullOrWhiteSpace(input.Model))
        {
            return new AiTestResult(AiTestOutcome.ModelMissing);
        }

        var key = string.IsNullOrWhiteSpace(input.ApiKey) ? _sessionKey : input.ApiKey.Trim();
        if (key is null)
        {
            var encrypted = (await LoadAsync(cancellationToken)).Ai.EncryptedKey;
            if (encrypted is null || string.IsNullOrEmpty(input.Passphrase))
            {
                return new AiTestResult(AiTestOutcome.NoKey);
            }

            key = await cipher.DecryptAsync(input.Passphrase, encrypted, cancellationToken);
            if (key is null)
            {
                return new AiTestResult(AiTestOutcome.WrongPassphrase);
            }

            _sessionKey = key;
        }

        var tested = new AiSettings
        {
            Protocol = input.Protocol,
            Endpoint = input.Endpoint!.Trim(),
            Model = input.Model!.Trim(),
        };
        return await tester.TestAsync(tested, key, cancellationToken);
    }

    private async Task<AppSettings> LoadAsync(CancellationToken cancellationToken)
    {
        var existing = await settings.GetAsync(AppSettings.SingletonId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        try
        {
            var created = new AppSettings();
            await settings.AddAsync(created, cancellationToken);
            return created;
        }
        catch (InvalidOperationException)
        {
            return await settings.GetAsync(AppSettings.SingletonId, cancellationToken)
                ?? throw new InvalidOperationException("Réglages locaux illisibles.");
        }
    }
}
