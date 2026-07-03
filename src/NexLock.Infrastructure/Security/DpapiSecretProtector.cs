using System.Security.Cryptography;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Security;

/// <summary>
/// DPAPI-based secret protector for Windows.
///
/// Uses <see cref="ProtectedData"/> with <see cref="DataProtectionScope.CurrentUser"/>.
///
/// Security properties:
/// - Data is encrypted by the Windows kernel using the current user's credentials.
/// - Only the same Windows user account can decrypt the data.
/// - If the user's Windows password is reset by an admin (not changed by the user),
///   DPAPI-protected data may become unrecoverable.
///
/// Scope decision:
///   CurrentUser: Encrypted per-user. If the app is used by multiple Windows accounts,
///   each account has a separate DPAPI keystore. This is correct for NexLock.
///   LocalMachine: Encrypted for the whole machine — less secure, any local user can decrypt.
///
/// We do NOT use LocalMachine scope.
/// </summary>
public sealed class DpapiSecretProtector : ISecretProtector
{
    // Optional entropy adds extra protection: even if someone obtains the DPAPI-protected
    // blob, they also need this entropy value. We tie it to our application name.
    private static readonly byte[] Entropy =
        System.Text.Encoding.UTF8.GetBytes("NexLock.DPAPI.v1");

    public string Protect(byte[] plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (plaintext.Length == 0)
            throw new ArgumentException("Plaintext cannot be empty.", nameof(plaintext));

        var ciphertext = ProtectedData.Protect(
            userData: plaintext,
            optionalEntropy: Entropy,
            scope: DataProtectionScope.CurrentUser);

        return Convert.ToBase64String(ciphertext);
    }

    public byte[]? Unprotect(string ciphertext)
    {
        if (string.IsNullOrWhiteSpace(ciphertext))
            return null;

        try
        {
            var ciphertextBytes = Convert.FromBase64String(ciphertext);
            return ProtectedData.Unprotect(
                encryptedData: ciphertextBytes,
                optionalEntropy: Entropy,
                scope: DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            // Wrong user, corrupted data, or wrong entropy — return null (caller handles)
            return null;
        }
    }
}
