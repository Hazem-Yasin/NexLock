using System.Security.Cryptography;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Security;

/// <summary>
/// AES-256-GCM encryption service for application-layer data encryption.
///
/// Wire format (Base64-encoded):
///   [12 bytes nonce][n bytes ciphertext][16 bytes authentication tag]
///
/// Security properties:
/// - AES-256: 256-bit key, NIST-approved symmetric cipher
/// - GCM (Galois/Counter Mode): authenticated encryption — ciphertext integrity is verified
/// - Unique nonce per encryption: prevents nonce reuse attacks
/// - Tag verification: decryption fails fast if data is tampered
///
/// IMPORTANT: Never reuse a (key, nonce) pair. We generate a fresh random nonce for every
/// encryption operation, which makes collisions astronomically unlikely for typical usage.
/// </summary>
public sealed class AesGcmEncryptionService : IEncryptionService
{
    private const int NonceSize = 12;   // 96 bits — recommended for AES-GCM
    private const int TagSize = 16;     // 128 bits — maximum authentication strength

    public string Encrypt(byte[] plaintext, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(key);

        if (key.Length != 32)
            throw new ArgumentException("AES-256 requires a 32-byte key.", nameof(key));

        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);

        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aesGcm = new AesGcm(key, TagSize);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag);

        // Pack: nonce || ciphertext || tag
        var result = new byte[NonceSize + ciphertext.Length + TagSize];
        nonce.CopyTo(result, 0);
        ciphertext.CopyTo(result, NonceSize);
        tag.CopyTo(result, NonceSize + ciphertext.Length);

        return Convert.ToBase64String(result);
    }

    public byte[]? Decrypt(string ciphertextBase64, byte[] key)
    {
        if (string.IsNullOrWhiteSpace(ciphertextBase64))
            return null;

        ArgumentNullException.ThrowIfNull(key);

        if (key.Length != 32)
            throw new ArgumentException("AES-256 requires a 32-byte key.", nameof(key));

        try
        {
            var buffer = Convert.FromBase64String(ciphertextBase64);

            if (buffer.Length < NonceSize + TagSize)
                return null;  // Too short to be valid

            var nonce = buffer[..NonceSize];
            var tag = buffer[^TagSize..];
            var ciphertext = buffer[NonceSize..^TagSize];

            var plaintext = new byte[ciphertext.Length];

            using var aesGcm = new AesGcm(key, TagSize);
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);

            return plaintext;
        }
        catch (CryptographicException)
        {
            // Authentication tag mismatch or decryption failure — data is tampered or key is wrong
            return null;
        }
    }
}
