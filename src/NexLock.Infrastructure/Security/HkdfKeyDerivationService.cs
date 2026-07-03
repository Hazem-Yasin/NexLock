using System.Security.Cryptography;
using System.Text;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Security;

/// <summary>
/// HKDF-based key derivation service.
///
/// Uses HKDF (RFC 5869) with HMAC-SHA256.
/// Each derived key is purpose-bound, so a key derived for "db-encryption"
/// cannot be used as a "config-signing" key even with the same master secret.
///
/// Key derivation chain:
///   master password bytes  ──HKDF──► database encryption key
///                          ──HKDF──► config HMAC signing key
///                          ──HKDF──► (future: cloud sync key)
/// </summary>
public sealed class HkdfKeyDerivationService : IKeyDerivationService
{
    public byte[] DeriveKey(byte[] masterSecret, byte[] salt, string purpose, int keyLengthBytes = 32)
    {
        ArgumentNullException.ThrowIfNull(masterSecret);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        if (keyLengthBytes < 16 || keyLengthBytes > 64)
            throw new ArgumentOutOfRangeException(nameof(keyLengthBytes),
                "Key length must be between 16 and 64 bytes.");

        // The purpose label is used as HKDF "info" parameter — provides domain separation
        var info = Encoding.UTF8.GetBytes($"NexLock.{purpose}.v1");

        return HKDF.DeriveKey(
            hashAlgorithmName: HashAlgorithmName.SHA256,
            ikm: masterSecret,
            outputLength: keyLengthBytes,
            salt: salt,
            info: info);
    }
}
