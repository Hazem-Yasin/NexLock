# NexLock — Security Model

## Threat Model

NexLock is a **self-protection and productivity tool** primarily designed to protect users from themselves (and casual bypass attempts by non-technical users). It is **not** designed to withstand a determined attacker with local administrator access and a debugger.

### In Scope

| Threat | Mitigation |
|---|---|
| User opens a blocked app | ETW + polling monitors terminate immediately |
| User edits hosts file manually | Hosts file HMAC integrity check; Service restores on mismatch |
| User changes DNS settings | WFP blocks DNS traffic to non-approved resolvers |
| User kills the UI process | Enforcement continues (Service process is independent) |
| User reads the database file | Database key derived from master password, never persisted |
| Brute-force master password | Argon2id (memory-hard), 10-attempt lockout, 15-min cooldown |
| Replay attack on IPC | Named pipe ACL + MessagePack typed protocol |
| Another user account on same machine | DPAPI key is per-user (CurrentUser scope) |

### Out of Scope

| Threat | Reason |
|---|---|
| Admin attacker with kernel debugger | Full system compromise — outside scope of any user-space tool |
| Windows Hypervisor/VM bypass | Out of scope |
| Hardware-level attack | Out of scope |
| Browser DoH (best-effort) | WFP blocks known DoH providers; novel providers may slip through |

---

## Password Security

### Algorithm: Argon2id

```
Parameters (as of M1):
  Memory cost:     65536 KB  (64 MB)
  Iterations:      4
  Parallelism:     2 threads
  Output length:   32 bytes
  Salt length:     32 bytes (cryptographically random)
```

These parameters are stored in `Argon2idPasswordHasher.cs` as named constants and should be reviewed annually. The OWASP minimum (2024) is `memory=19456, iterations=2, parallelism=1`. Our values are significantly stronger.

### Key Derivation Chain

```
master_password
      │
      └─ HKDF-SHA256(salt=DPAPI-protected per-install salt, info="NexLock.db-encryption.v1")
          └─ 32-byte AES-256 key for database
      │
      └─ HKDF-SHA256(salt=DPAPI-protected per-install salt, info="NexLock.config-signing.v1")
          └─ 32-byte HMAC-SHA256 key for config file signing
```

The derived key is **never written to disk**. It exists in memory only for the duration of the authenticated session. Clearing the key (locking the app) makes the database unreadable.

### DPAPI Usage

The per-installation salt (used as HKDF input) is protected by Windows DPAPI with `DataProtectionScope.CurrentUser`. This means:
- The salt is tied to the Windows user account's credentials
- Reinstalling Windows **without** migrating the user profile will make old encrypted data unreadable
- This is documented behaviour — users should export settings before major OS changes

---

## IPC Security

### Named Pipe ACL

```csharp
// Only current user and SYSTEM may connect
security.AddAccessRule(new PipeAccessRule(currentUser, PipeAccessRights.FullControl, Allow));
security.AddAccessRule(new PipeAccessRule(SYSTEM_SID, PipeAccessRights.FullControl, Allow));
```

This prevents any other process (including other user accounts) from injecting commands into the Service.

### Trust Model

The Service treats the UI as **untrusted**. All commands are validated before execution:
- Rule names are length-checked
- Process names are sanitized (lowercased, stripped)
- Database writes go through domain entity constructors (which enforce invariants)
- There is no "admin override" command that bypasses validation

---

## Database Security

- SQLite WAL mode prevents database corruption on unexpected shutdown
- All sensitive fields (password hash, salt) are stored as Base64 strings — never binary blobs that could be mishandled
- `BlockEvents` table is append-only (no UPDATE, no DELETE in repository — only INSERT + SELECT)
- Schema changes require EF Core migrations — no raw SQL schema mutations

---

## Configuration File Security

Config files are signed with HMAC-SHA256. If the HMAC fails:
- The Service logs a warning
- Falls back to last-known-good configuration
- Does **not** crash or stop enforcement

---

## Secrets That Must Never Appear in Logs

The following are treated as secrets and must never be logged at any level:
- Master password (plaintext or hash)
- Derived encryption keys
- DPAPI-protected blobs
- Database encryption key

The `ILogger` calls throughout the codebase are reviewed to ensure none of these appear.

---

## Dependency Security

NuGet packages are audited automatically (`NuGetAudit=true`, `NuGetAuditLevel=moderate`).

Known suppressions as of M2:
- `GHSA-2m69-gcr7-jv3q` — `SQLitePCLRaw.lib.e_sqlite3`: native library advisory with no patched version available in EF Core 10.0.9. Reviewed and accepted: requires local code execution to exploit, outside our threat model. Tracked for remediation.

---

## Future Security Work

- [ ] Windows Credential Manager for DPAPI salt storage (instead of registry)
- [ ] Code signing certificate (required for production)
- [ ] Service binary hash verification on startup
- [ ] Watchdog process to restart Service if killed
- [ ] Anti-tamper: detect and restore modified hosts file in real-time
- [ ] Consider Windows Defender Application Control (WDAC) policies for strongest app blocking
