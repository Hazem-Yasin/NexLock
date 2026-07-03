using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Security;

/// <summary>
/// Argon2id password hasher.
///
/// Parameters (tuned for security vs. usability on a typical desktop PC):
///   - Memory: 65536 KB (64 MB)     — resists GPU/ASIC attacks
///   - Iterations: 4               — time cost
///   - Parallelism: 2              — uses 2 threads; tunable to machine
///   - Hash length: 32 bytes       — 256-bit output
///
/// These parameters should be re-evaluated annually or when hardware improves.
/// The OWASP recommendation as of 2024: memory=19456, iterations=2, parallelism=1 (minimum).
/// We use higher values for stronger protection on desktop hardware.
///
/// Salt: 32 bytes (256 bits), cryptographically random.
/// </summary>
public sealed class Argon2idPasswordHasher : IPasswordHasher
{
    // Argon2id parameters — DO NOT reduce without careful review
    private const int MemorySize = 65536;   // 64 MB in KB
    private const int Iterations = 4;
    private const int DegreeOfParallelism = 2;
    private const int HashLength = 32;      // 256-bit output
    private const int SaltLength = 32;      // 256-bit salt

    public string GenerateSalt()
    {
        var salt = new byte[SaltLength];
        RandomNumberGenerator.Fill(salt);
        return Convert.ToBase64String(salt);
    }

    public string Hash(string password, string salt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentException.ThrowIfNullOrWhiteSpace(salt);

        var saltBytes = Convert.FromBase64String(salt);
        var passwordBytes = Encoding.UTF8.GetBytes(password);

        using var argon2 = new Argon2id(passwordBytes)
        {
            Salt = saltBytes,
            MemorySize = MemorySize,
            Iterations = Iterations,
            DegreeOfParallelism = DegreeOfParallelism
        };

        var hash = argon2.GetBytes(HashLength);

        // Zero out the password bytes from memory as soon as we're done
        CryptographicOperations.ZeroMemory(passwordBytes);

        return Convert.ToBase64String(hash);
    }

    public bool Verify(string password, string storedHash, string storedSalt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentException.ThrowIfNullOrWhiteSpace(storedHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(storedSalt);

        // Recompute the hash with the same salt
        var computedHash = Hash(password, storedSalt);

        // Convert both to bytes for constant-time comparison
        var computedBytes = Convert.FromBase64String(computedHash);
        var storedBytes = Convert.FromBase64String(storedHash);

        // CryptographicOperations.FixedTimeEquals prevents timing attacks
        return CryptographicOperations.FixedTimeEquals(computedBytes, storedBytes);
    }
}
