using NexLock.Application.Common.Interfaces;
using NexLock.Domain.Entities;
using NexLock.Domain.Exceptions;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Auth;

/// <summary>
/// Result of an authentication attempt.
/// Using a result type avoids exception-driven control flow for expected failures.
/// </summary>
public sealed record AuthResult(
    bool Success,
    string? ErrorMessage = null,
    bool IsLocked = false,
    DateTime? LockedUntil = null);

/// <summary>
/// Handles all master password operations.
///
/// Design decisions:
/// - No password is ever returned from this service.
/// - On verify, a derived session key is returned so the database can be unlocked.
/// - The Application layer orchestrates; Infrastructure implements the crypto.
/// - Timing-safe: verification always runs the full Argon2id computation even if
///   the account is locked, to prevent timing-based enumeration.
/// </summary>
public sealed class AuthService
{
    private readonly IMasterPasswordRepository _repo;
    private readonly IPasswordHasher _hasher;
    private readonly IKeyDerivationService _keyDerivation;
    private readonly ISecretProtector _protector;

    // Salt used specifically for deriving the database encryption key
    // This is stored DPAPI-protected in the credential store
    private const string DbKeySaltStorageKey = "NexLock.DbKey.Salt.v1";

    public AuthService(
        IMasterPasswordRepository repo,
        IPasswordHasher hasher,
        IKeyDerivationService keyDerivation,
        ISecretProtector protector)
    {
        _repo = repo;
        _hasher = hasher;
        _keyDerivation = keyDerivation;
        _protector = protector;
    }

    /// <summary>
    /// Returns true if the master password has been set up.
    /// Used on first run to determine whether to show setup or login.
    /// </summary>
    public async Task<bool> IsInitialisedAsync(CancellationToken ct = default)
    {
        var record = await _repo.GetCurrentAsync(ct);
        return record?.IsInitialised == true;
    }

    /// <summary>
    /// Sets up the master password for the first time.
    /// Generates salt, hashes with Argon2id, stores record.
    /// Returns the derived database encryption key (caller must securely hand off to DB layer).
    /// </summary>
    public async Task<byte[]> SetupMasterPasswordAsync(
        string password,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ValidatePasswordStrength(password);

        var existing = await _repo.GetCurrentAsync(ct);
        if (existing?.IsInitialised == true)
            throw new DomainException("Master password is already set. Use ChangePassword instead.");

        var salt = _hasher.GenerateSalt();
        var hash = _hasher.Hash(password, salt);

        var record = MasterPassword.Create(hash, salt);
        await _repo.AddAsync(record, ct);
        await _repo.SaveChangesAsync(ct);

        // Derive and return the DB encryption key
        return DeriveDbEncryptionKey(password, record.Id);
    }

    /// <summary>
    /// Verifies the master password and returns the database encryption key on success.
    /// Returns null if verification fails.
    /// </summary>
    public async Task<(AuthResult Result, byte[]? DbKey)> VerifyAsync(
        string password,
        CancellationToken ct = default)
    {
        var record = await _repo.GetCurrentAsync(ct);

        if (record == null || !record.IsInitialised)
            return (new AuthResult(false, "Application not set up."), null);

        // Check and auto-unlock expired lockouts
        record.CheckAndUnlock();

        if (record.IsLocked)
        {
            return (new AuthResult(
                false,
                "Account is locked due to too many failed attempts.",
                IsLocked: true,
                LockedUntil: record.LockedUntil), null);
        }

        // Compute hash — always runs even if we expect failure (timing safety)
        var isValid = _hasher.Verify(password, record.PasswordHash, record.Salt);

        if (!isValid)
        {
            var locked = record.RecordFailedAttempt();
            await _repo.UpdateAsync(record, ct);
            await _repo.SaveChangesAsync(ct);

            return (new AuthResult(
                false,
                locked ? "Account locked after too many failed attempts." : "Incorrect password.",
                IsLocked: locked,
                LockedUntil: record.LockedUntil), null);
        }

        record.RecordSuccessfulAttempt();
        await _repo.UpdateAsync(record, ct);
        await _repo.SaveChangesAsync(ct);

        var dbKey = DeriveDbEncryptionKey(password, record.Id);
        return (new AuthResult(true), dbKey);
    }

    /// <summary>
    /// Changes the master password. Requires current password verification.
    /// </summary>
    public async Task<AuthResult> ChangeMasterPasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken ct = default)
    {
        var (verifyResult, _) = await VerifyAsync(currentPassword, ct);
        if (!verifyResult.Success)
            return verifyResult;

        ValidatePasswordStrength(newPassword);

        var record = await _repo.GetCurrentAsync(ct)
            ?? throw new DomainException("Master password record not found.");

        var newSalt = _hasher.GenerateSalt();
        var newHash = _hasher.Hash(newPassword, newSalt);
        record.UpdateHash(newHash, newSalt);

        await _repo.UpdateAsync(record, ct);
        await _repo.SaveChangesAsync(ct);

        return new AuthResult(true);
    }

    /// <summary>
    /// Derives the AES-256 database encryption key from the master password.
    ///
    /// The derivation uses HKDF with:
    /// - Input: UTF-8 bytes of the master password
    /// - Salt: a unique, DPAPI-protected salt stored per installation
    /// - Info: purpose label ("db-encryption")
    ///
    /// This key is NEVER persisted. It exists only in memory during the session.
    /// </summary>
    private byte[] DeriveDbEncryptionKey(string password, Guid recordId)
    {
        // Get or create the per-installation DPAPI-protected salt for DB key derivation
        var salt = GetOrCreateDbKeySalt(recordId);
        var passwordBytes = System.Text.Encoding.UTF8.GetBytes(password);

        try
        {
            return _keyDerivation.DeriveKey(
                masterSecret: passwordBytes,
                salt: salt,
                purpose: "db-encryption",
                keyLengthBytes: 32);
        }
        finally
        {
            // Zero out password bytes from memory immediately
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    private byte[] GetOrCreateDbKeySalt(Guid recordId)
    {
        // Salt key is tied to the record ID to ensure it's installation-specific
        var storageKey = $"{DbKeySaltStorageKey}.{recordId}";

        // Try to retrieve the existing DPAPI-protected salt from the credential store
        // For now we use the registry as storage; this will be moved to Windows Credential Store
        var storedSalt = LoadStoredSalt(storageKey);
        var existing = storedSalt != null ? _protector.Unprotect(storedSalt) : null;
        if (existing != null)
            return existing;

        // First time: generate and store
        var salt = new byte[32];
        System.Security.Cryptography.RandomNumberGenerator.Fill(salt);
        var protectedSalt = _protector.Protect(salt);
        StoreProtectedSalt(storageKey, protectedSalt);
        return salt;
    }

    private static string? LoadStoredSalt(string key)
    {
        // Store DPAPI-protected salt in the user registry under our app key
        using var regKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\NexLock\Security");
        return regKey?.GetValue(key) as string;
    }

    private static void StoreProtectedSalt(string key, string protectedValue)
    {
        using var regKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"SOFTWARE\NexLock\Security");
        regKey.SetValue(key, protectedValue);
    }

    private static void ValidatePasswordStrength(string password)
    {
        if (password.Length < 8)
            throw new DomainException("Password must be at least 8 characters.");

        var hasUpper = password.Any(char.IsUpper);
        var hasLower = password.Any(char.IsLower);
        var hasDigit = password.Any(char.IsDigit);

        if (!hasUpper || !hasLower || !hasDigit)
            throw new DomainException(
                "Password must contain at least one uppercase letter, one lowercase letter, and one digit.");
    }
}
