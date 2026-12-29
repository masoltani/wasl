namespace Wasl.Application;

/// <summary>Le chiffrement n'a pas pu se faire (par exemple WebCrypto indisponible hors connexion sécurisée).</summary>
public sealed class SecretCipherException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Chiffre un secret (la clé d'IA) avec une phrase secrète. Fourni par l'hôte : WebCrypto sur le web,
/// <c>SecureStorage</c> sur MAUI. Le résultat est un texte opaque que seul <see cref="DecryptAsync"/> sait relire.
/// </summary>
public interface ISecretCipher
{
    /// <exception cref="SecretCipherException">Chiffrement indisponible.</exception>
    Task<string> EncryptAsync(string passphrase, string plaintext, CancellationToken cancellationToken = default);

    /// <summary>Texte d'origine, ou null si la phrase secrète est mauvaise ou si le contenu est illisible.</summary>
    /// <exception cref="SecretCipherException">Chiffrement indisponible.</exception>
    Task<string?> DecryptAsync(string passphrase, string encrypted, CancellationToken cancellationToken = default);
}
