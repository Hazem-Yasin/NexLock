using NexLock.Infrastructure.Security;
using Xunit;

namespace NexLock.Infrastructure.Tests;

public sealed class Argon2idPasswordHasherTests
{
    private readonly Argon2idPasswordHasher _hasher = new();

    [Fact]
    public void GenerateSalt_ReturnsDifferentSaltsEachTime()
    {
        var salt1 = _hasher.GenerateSalt();
        var salt2 = _hasher.GenerateSalt();

        Assert.NotEqual(salt1, salt2);
        // Salt should be valid Base64 of 32 bytes = 44 chars with padding
        var saltBytes = Convert.FromBase64String(salt1);
        Assert.Equal(32, saltBytes.Length);
    }

    [Fact]
    public void Hash_SamePasswordAndSalt_ProducesSameHash()
    {
        var salt = _hasher.GenerateSalt();
        var hash1 = _hasher.Hash("MyPassword1!", salt);
        var hash2 = _hasher.Hash("MyPassword1!", salt);

        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void Hash_DifferentSalts_ProduceDifferentHashes()
    {
        var salt1 = _hasher.GenerateSalt();
        var salt2 = _hasher.GenerateSalt();

        var hash1 = _hasher.Hash("MyPassword1!", salt1);
        var hash2 = _hasher.Hash("MyPassword1!", salt2);

        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void Verify_CorrectPassword_ReturnsTrue()
    {
        var salt = _hasher.GenerateSalt();
        var hash = _hasher.Hash("CorrectPassword123", salt);

        Assert.True(_hasher.Verify("CorrectPassword123", hash, salt));
    }

    [Fact]
    public void Verify_WrongPassword_ReturnsFalse()
    {
        var salt = _hasher.GenerateSalt();
        var hash = _hasher.Hash("CorrectPassword123", salt);

        Assert.False(_hasher.Verify("WrongPassword456", hash, salt));
    }

    [Fact]
    public void Verify_EmptyPassword_ThrowsArgumentException()
    {
        // Empty password is rejected at the hasher level — callers must validate input
        var salt = _hasher.GenerateSalt();
        var hash = _hasher.Hash("CorrectPassword123", salt);

        Assert.Throws<ArgumentException>(() => _hasher.Verify("", hash, salt));
    }
}

public sealed class AesGcmEncryptionServiceTests
{
    private readonly AesGcmEncryptionService _service = new();

    [Fact]
    public void Encrypt_ThenDecrypt_ReturnsSamePlaintext()
    {
        var key = GenerateKey();
        var plaintext = System.Text.Encoding.UTF8.GetBytes("Hello, NexLock!");

        var ciphertext = _service.Encrypt(plaintext, key);
        var decrypted = _service.Decrypt(ciphertext, key);

        Assert.NotNull(decrypted);
        Assert.Equal(plaintext, decrypted);
    }

    [Fact]
    public void Encrypt_SamePlaintext_ProducesDifferentCiphertexts()
    {
        // Nonce is random per encryption — same input should never produce same output
        var key = GenerateKey();
        var plaintext = System.Text.Encoding.UTF8.GetBytes("Same plaintext");

        var ct1 = _service.Encrypt(plaintext, key);
        var ct2 = _service.Encrypt(plaintext, key);

        Assert.NotEqual(ct1, ct2);
    }

    [Fact]
    public void Decrypt_WrongKey_ReturnsNull()
    {
        var key1 = GenerateKey();
        var key2 = GenerateKey();
        var plaintext = System.Text.Encoding.UTF8.GetBytes("Secret data");

        var ciphertext = _service.Encrypt(plaintext, key1);
        var result = _service.Decrypt(ciphertext, key2);

        Assert.Null(result);
    }

    [Fact]
    public void Decrypt_TamperedCiphertext_ReturnsNull()
    {
        var key = GenerateKey();
        var plaintext = System.Text.Encoding.UTF8.GetBytes("Secret data");
        var ciphertext = _service.Encrypt(plaintext, key);

        // Tamper with the ciphertext
        var bytes = Convert.FromBase64String(ciphertext);
        bytes[15] ^= 0xFF;  // Flip bits in the ciphertext body
        var tampered = Convert.ToBase64String(bytes);

        var result = _service.Decrypt(tampered, key);
        Assert.Null(result);
    }

    [Fact]
    public void Decrypt_NullCiphertext_ReturnsNull()
    {
        var key = GenerateKey();
        Assert.Null(_service.Decrypt(null!, key));
    }

    private static byte[] GenerateKey()
    {
        var key = new byte[32];
        System.Security.Cryptography.RandomNumberGenerator.Fill(key);
        return key;
    }
}

public sealed class HkdfKeyDerivationTests
{
    private readonly HkdfKeyDerivationService _service = new();

    [Fact]
    public void DeriveKey_SameMasterSecretAndPurpose_ProducesSameKey()
    {
        var secret = System.Text.Encoding.UTF8.GetBytes("master-password-bytes");
        var salt = System.Text.Encoding.UTF8.GetBytes("installation-specific-salt");

        var key1 = _service.DeriveKey(secret, salt, "db-encryption");
        var key2 = _service.DeriveKey(secret, salt, "db-encryption");

        Assert.Equal(key1, key2);
    }

    [Fact]
    public void DeriveKey_DifferentPurposes_ProduceDifferentKeys()
    {
        var secret = System.Text.Encoding.UTF8.GetBytes("master-password-bytes");
        var salt = System.Text.Encoding.UTF8.GetBytes("installation-specific-salt");

        var dbKey = _service.DeriveKey(secret, salt, "db-encryption");
        var configKey = _service.DeriveKey(secret, salt, "config-signing");

        Assert.NotEqual(dbKey, configKey);
    }

    [Fact]
    public void DeriveKey_DefaultLength_Returns32Bytes()
    {
        var secret = System.Text.Encoding.UTF8.GetBytes("secret");
        var salt = System.Text.Encoding.UTF8.GetBytes("salt");

        var key = _service.DeriveKey(secret, salt, "test");

        Assert.Equal(32, key.Length);
    }

    [Fact]
    public void DeriveKey_DifferentSecrets_ProduceDifferentKeys()
    {
        var salt = System.Text.Encoding.UTF8.GetBytes("same-salt");

        var key1 = _service.DeriveKey(System.Text.Encoding.UTF8.GetBytes("password1"), salt, "db");
        var key2 = _service.DeriveKey(System.Text.Encoding.UTF8.GetBytes("password2"), salt, "db");

        Assert.NotEqual(key1, key2);
    }
}
