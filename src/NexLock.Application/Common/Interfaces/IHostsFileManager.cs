namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Abstracts reading and writing the system hosts file.
///
/// Design:
/// - Infrastructure implements this against C:\Windows\System32\drivers\etc\hosts
/// - Writes are atomic (write temp → verify → replace original)
/// - The file is signed with HMAC-SHA256 so tampering can be detected
/// - A backup is kept before each write
/// </summary>
public interface IHostsFileManager
{
    /// <summary>
    /// Adds a set of domain→IP mappings to the hosts file.
    /// Entries are grouped under a NexLock-managed section marker.
    /// Idempotent: calling twice with the same entries produces the same result.
    /// </summary>
    Task AddEntriesAsync(IReadOnlyList<HostsEntry> entries, CancellationToken ct = default);

    /// <summary>
    /// Removes all entries that were added by NexLock from the hosts file.
    /// Leaves any pre-existing user entries intact.
    /// </summary>
    Task RemoveAllNexLockEntriesAsync(CancellationToken ct = default);

    /// <summary>
    /// Verifies the HMAC signature of the hosts file.
    /// Returns false if the file has been tampered with since the last NexLock write.
    /// </summary>
    Task<bool> VerifyIntegrityAsync(CancellationToken ct = default);

    /// <summary>
    /// Rebuilds the NexLock section from the current active website rules.
    /// Called on service startup and after rule changes.
    /// </summary>
    Task RebuildFromRulesAsync(IReadOnlyList<HostsEntry> entries, CancellationToken ct = default);
}

/// <summary>
/// A single hosts file entry: IP → hostname mapping.
/// </summary>
public sealed record HostsEntry(
    string IpAddress,    // "0.0.0.0" or "127.0.0.1"
    string Hostname,     // "www.facebook.com"
    string? Comment = null);
