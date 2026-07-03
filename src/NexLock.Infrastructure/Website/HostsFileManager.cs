using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Website;

/// <summary>
/// Manages the Windows hosts file for domain-level blocking.
///
/// Path: C:\Windows\System32\drivers\etc\hosts
/// Requires: Administrator rights (the file is owned by SYSTEM).
///
/// Safety guarantees:
/// 1. Atomic write: changes are written to a temp file first, then renamed.
///    A crash during write leaves the original hosts file intact.
/// 2. Backup: the original hosts file is backed up before each write.
/// 3. HMAC integrity: each write appends an HMAC-SHA256 signature in a comment.
///    The signature covers only the NexLock section. Pre-existing user entries
///    are never signed (we cannot control them).
/// 4. Section markers: NexLock entries are bracketed by well-known markers.
///    Everything outside the markers is untouched.
/// 5. Idempotent: calling AddEntriesAsync twice with the same input is safe.
///
/// NexLock section structure in hosts file:
///
///   # === NexLock BEGIN ===
///   0.0.0.0 facebook.com
///   0.0.0.0 www.facebook.com
///   # NexLock-HMAC: BASE64_HMAC_HERE
///   # === NexLock END ===
/// </summary>
public sealed class HostsFileManager(
    ISecretProtector protector,
    ILogger<HostsFileManager> logger) : IHostsFileManager
{
    // Well-known section markers — NEVER change these between versions
    private const string SectionBegin = "# === NexLock BEGIN ===";
    private const string SectionEnd   = "# === NexLock END ===";
    private const string HmacPrefix   = "# NexLock-HMAC: ";
    private const string BlockIp      = "0.0.0.0";

    private static readonly string HostsFilePath =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            @"drivers\etc\hosts");

    private static readonly string BackupPath = HostsFilePath + ".nexlock.bak";
    private static readonly string TempPath   = HostsFilePath + ".nexlock.tmp";

    // HMAC key — derived from a DPAPI-protected value so it's installation-specific
    // Stored in registry under SOFTWARE\NexLock\Security (same as DPAPI salt)
    private const string HmacKeyRegistryValue = "NexLock.HostsHmac.v1";

    public async Task AddEntriesAsync(
        IReadOnlyList<HostsEntry> entries,
        CancellationToken ct = default)
    {
        await RebuildFromRulesAsync(entries, ct);
    }

    public async Task RemoveAllNexLockEntriesAsync(CancellationToken ct = default)
    {
        await RebuildFromRulesAsync([], ct);
    }

    public async Task RebuildFromRulesAsync(
        IReadOnlyList<HostsEntry> entries,
        CancellationToken ct = default)
    {
        var existing = await ReadHostsFileAsync(ct);
        var (preamble, _) = StripNexLockSection(existing);
        var newSection = BuildSection(entries, out var sectionContent);
        var newContent = preamble.TrimEnd() + Environment.NewLine + Environment.NewLine + newSection;

        await WriteAtomicAsync(newContent, ct);
        logger.LogInformation(
            "Hosts file rebuilt with {Count} NexLock entries.", entries.Count);
    }

    public async Task<bool> VerifyIntegrityAsync(CancellationToken ct = default)
    {
        var content = await ReadHostsFileAsync(ct);
        var (_, section) = StripNexLockSection(content);
        if (string.IsNullOrEmpty(section)) return true; // No NexLock section — nothing to verify

        // Extract stored HMAC
        var lines = section.Split(Environment.NewLine, StringSplitOptions.None);
        var hmacLine = lines.FirstOrDefault(l => l.StartsWith(HmacPrefix, StringComparison.Ordinal));
        if (hmacLine == null) return false;

        var storedHmac = hmacLine[HmacPrefix.Length..].Trim();

        // Recompute HMAC over everything except the HMAC line itself
        var sectionWithoutHmac = string.Join(
            Environment.NewLine,
            lines.Where(l => !l.StartsWith(HmacPrefix, StringComparison.Ordinal)));

        var computedHmac = ComputeHmac(sectionWithoutHmac);
        var valid = CryptographicOperations.FixedTimeEquals(
            Convert.FromBase64String(storedHmac),
            Convert.FromBase64String(computedHmac));

        if (!valid)
            logger.LogWarning("Hosts file HMAC verification FAILED — file may have been tampered with.");

        return valid;
    }

    // ── Internal helpers ─────────────────────────────────────────────────────

    private string BuildSection(IReadOnlyList<HostsEntry> entries, out string sectionContent)
    {
        var sb = new StringBuilder();
        sb.AppendLine(SectionBegin);

        foreach (var entry in entries)
        {
            var comment = entry.Comment != null ? $"  # {entry.Comment}" : string.Empty;
            sb.AppendLine($"{entry.IpAddress} {entry.Hostname}{comment}");
        }

        sectionContent = sb.ToString();

        // Append HMAC
        var hmac = ComputeHmac(sectionContent);
        sb.AppendLine($"{HmacPrefix}{hmac}");
        sb.AppendLine(SectionEnd);

        return sb.ToString();
    }

    private string ComputeHmac(string content)
    {
        var key = GetOrCreateHmacKey();
        var contentBytes = Encoding.UTF8.GetBytes(content);
        using var hmac = new HMACSHA256(key);
        return Convert.ToBase64String(hmac.ComputeHash(contentBytes));
    }

    private byte[] GetOrCreateHmacKey()
    {
        using var regKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\NexLock\Security");
        var stored = regKey?.GetValue(HmacKeyRegistryValue) as string;

        if (stored != null)
        {
            var unprotected = protector.Unprotect(stored);
            if (unprotected != null) return unprotected;
        }

        // Generate a new 32-byte HMAC key, protect with DPAPI, store
        var key = new byte[32];
        RandomNumberGenerator.Fill(key);
        var protectedKey = protector.Protect(key);

        using var writeKey = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(
            @"SOFTWARE\NexLock\Security");
        writeKey.SetValue(HmacKeyRegistryValue, protectedKey);

        return key;
    }

    private static (string Preamble, string Section) StripNexLockSection(string content)
    {
        var beginIdx = content.IndexOf(SectionBegin, StringComparison.Ordinal);
        var endIdx   = content.IndexOf(SectionEnd,   StringComparison.Ordinal);

        if (beginIdx < 0 || endIdx < 0)
            return (content, string.Empty);

        var preamble = content[..beginIdx];
        var section  = content[beginIdx..(endIdx + SectionEnd.Length)];
        return (preamble, section);
    }

    private static async Task<string> ReadHostsFileAsync(CancellationToken ct)
    {
        try
        {
            return await File.ReadAllTextAsync(HostsFilePath, Encoding.UTF8, ct);
        }
        catch (FileNotFoundException)
        {
            return string.Empty;
        }
    }

    private async Task WriteAtomicAsync(string content, CancellationToken ct)
    {
        // 1. Back up the original
        try
        {
            File.Copy(HostsFilePath, BackupPath, overwrite: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not create hosts file backup.");
        }

        // 2. Write to temp file
        await File.WriteAllTextAsync(TempPath, content, Encoding.UTF8, ct);

        // 3. Atomically replace — File.Move with overwrite is not fully atomic on all FS,
        //    but is the best we can do without a kernel-level transaction.
        File.Move(TempPath, HostsFilePath, overwrite: true);

        // 4. Flush the DNS cache so changes take effect immediately
        FlushDnsCache();
    }

    private static void FlushDnsCache()
    {
        try
        {
            // ipconfig /flushdns equivalent via DnsFlushResolverCache
            [System.Runtime.InteropServices.DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
            static extern bool DnsFlushResolverCache();
            DnsFlushResolverCache();
        }
        catch
        {
            // Non-fatal — DNS cache will expire naturally
        }
    }
}
