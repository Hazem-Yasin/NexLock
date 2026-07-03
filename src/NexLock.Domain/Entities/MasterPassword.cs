using NexLock.Domain.Common;
using NexLock.Domain.Exceptions;

namespace NexLock.Domain.Entities;

/// <summary>
/// Represents the single master account for the application.
///
/// Design decisions:
/// - Only ONE MasterPassword record ever exists.
/// - The hash is stored using Argon2id — computed in Infrastructure.
/// - Salt is stored separately to allow verification without re-deriving.
/// - RecoveryCodeHash allows optional password recovery (hashed, never plain).
/// - Failed attempt tracking enables rate limiting / lockout in Application layer.
/// </summary>
public sealed class MasterPassword : BaseEntity
{
    // The Argon2id hash of the master password (Base64-encoded, includes parameters)
    public string PasswordHash { get; private set; } = string.Empty;

    // Cryptographically random salt used for hashing (Base64-encoded, 32 bytes)
    public string Salt { get; private set; } = string.Empty;

    // Optional: hashed recovery code for account recovery
    public string? RecoveryCodeHash { get; private set; }

    // Track failed attempts for rate-limiting
    public int FailedAttemptCount { get; private set; }

    public DateTime? LastFailedAttemptAt { get; private set; }

    // Whether the account is locked due to too many failed attempts
    public bool IsLocked { get; private set; }

    public DateTime? LockedUntil { get; private set; }

    // Whether this password record has been initialised (first-run detection)
    public bool IsInitialised { get; private set; }

    // Private constructor enforces factory method usage
    private MasterPassword() { }

    /// <summary>
    /// Factory: creates a new MasterPassword record.
    /// Called by Infrastructure after computing the Argon2id hash.
    /// </summary>
    public static MasterPassword Create(string passwordHash, string salt)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new DomainException("Password hash cannot be empty.");
        if (string.IsNullOrWhiteSpace(salt))
            throw new DomainException("Salt cannot be empty.");

        return new MasterPassword
        {
            PasswordHash = passwordHash,
            Salt = salt,
            IsInitialised = true,
            FailedAttemptCount = 0,
            IsLocked = false
        };
    }

    /// <summary>
    /// Updates the password hash. Called when the user changes their password.
    /// Infrastructure computes the new hash before calling this.
    /// </summary>
    public void UpdateHash(string newPasswordHash, string newSalt)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
            throw new DomainException("Password hash cannot be empty.");
        if (string.IsNullOrWhiteSpace(newSalt))
            throw new DomainException("Salt cannot be empty.");

        PasswordHash = newPasswordHash;
        Salt = newSalt;
        // Reset lockout state on successful password change
        FailedAttemptCount = 0;
        IsLocked = false;
        LockedUntil = null;
        MarkUpdated();
    }

    /// <summary>
    /// Sets the optional recovery code hash.
    /// </summary>
    public void SetRecoveryCode(string recoveryCodeHash)
    {
        if (string.IsNullOrWhiteSpace(recoveryCodeHash))
            throw new DomainException("Recovery code hash cannot be empty.");
        RecoveryCodeHash = recoveryCodeHash;
        MarkUpdated();
    }

    public void ClearRecoveryCode()
    {
        RecoveryCodeHash = null;
        MarkUpdated();
    }

    /// <summary>
    /// Records a failed authentication attempt. Returns whether the account is now locked.
    /// Lock policy: 10 failures → locked for 15 minutes.
    /// </summary>
    public bool RecordFailedAttempt()
    {
        FailedAttemptCount++;
        LastFailedAttemptAt = DateTime.UtcNow;

        if (FailedAttemptCount >= 10)
        {
            IsLocked = true;
            LockedUntil = DateTime.UtcNow.AddMinutes(15);
        }

        MarkUpdated();
        return IsLocked;
    }

    /// <summary>
    /// Records a successful authentication and resets the failure counter.
    /// </summary>
    public void RecordSuccessfulAttempt()
    {
        FailedAttemptCount = 0;
        IsLocked = false;
        LockedUntil = null;
        MarkUpdated();
    }

    /// <summary>
    /// Checks if the lockout period has expired and unlocks if so.
    /// </summary>
    public void CheckAndUnlock()
    {
        if (IsLocked && LockedUntil.HasValue && DateTime.UtcNow >= LockedUntil.Value)
        {
            IsLocked = false;
            LockedUntil = null;
            FailedAttemptCount = 0;
            MarkUpdated();
        }
    }
}
