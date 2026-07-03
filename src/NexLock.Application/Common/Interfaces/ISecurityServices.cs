namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Abstraction for the password hashing service.
/// Domain and Application depend on this interface.
/// Infrastructure provides the Argon2id implementation.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>
    /// Generates a cryptographically random salt.
    /// </summary>
    string GenerateSalt();

    /// <summary>
    /// Hashes a password using Argon2id with the provided salt.
    /// Returns a Base64-encoded hash string.
    /// </summary>
    string Hash(string password, string salt);

    /// <summary>
    /// Verifies a password against a stored hash and salt.
    /// Uses constant-time comparison to prevent timing attacks.
    /// </summary>
    bool Verify(string password, string storedHash, string storedSalt);
}

/// <summary>
/// Abstraction for protecting and unprotecting small secrets using
/// the operating system's credential store (DPAPI on Windows).
/// </summary>
public interface ISecretProtector
{
    /// <summary>
    /// Encrypts plaintext bytes using DPAPI (current user scope).
    /// Returns a Base64-encoded ciphertext string.
    /// </summary>
    string Protect(byte[] plaintext);

    /// <summary>
    /// Decrypts a DPAPI-protected ciphertext.
    /// Returns null if decryption fails (wrong user, corrupted data).
    /// </summary>
    byte[]? Unprotect(string ciphertext);
}

/// <summary>
/// Abstraction for deriving sub-keys from the master password.
/// Used to derive the database encryption key and other per-purpose keys.
/// </summary>
public interface IKeyDerivationService
{
    /// <summary>
    /// Derives a cryptographic key from a master secret using HKDF.
    /// </summary>
    /// <param name="masterSecret">The master secret (e.g. master password bytes)</param>
    /// <param name="salt">The salt (e.g. stored per-purpose salt)</param>
    /// <param name="purpose">A label identifying the purpose (e.g. "db-encryption")</param>
    /// <param name="keyLengthBytes">Output key length in bytes (default: 32 for AES-256)</param>
    byte[] DeriveKey(byte[] masterSecret, byte[] salt, string purpose, int keyLengthBytes = 32);
}

/// <summary>
/// Abstraction for application-layer AES-256-GCM encryption.
/// Used for encrypting the database and sensitive config values.
/// </summary>
public interface IEncryptionService
{
    /// <summary>
    /// Encrypts plaintext using AES-256-GCM.
    /// Returns a Base64-encoded string: [12-byte nonce][ciphertext][16-byte tag]
    /// </summary>
    string Encrypt(byte[] plaintext, byte[] key);

    /// <summary>
    /// Decrypts an AES-256-GCM ciphertext.
    /// Returns null if decryption or authentication fails.
    /// </summary>
    byte[]? Decrypt(string ciphertext, byte[] key);
}
