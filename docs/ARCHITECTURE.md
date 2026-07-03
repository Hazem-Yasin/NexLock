# NexLock — Architecture Documentation

## Overview

NexLock is a Windows desktop security application built on Clean Architecture principles. Enforcement runs as a privileged Windows Service. The UI is a separate WPF process that communicates with the Service over a secured Named Pipe.

This separation is the foundational security decision: **closing the UI never stops enforcement**.

---

## Layered Architecture

```
┌──────────────────────────────────────────────────────────────────┐
│  NexLock.UI  (WPF, user-space, unprivileged)                     │
│  ┌──────────────────────────────────────────────────────────┐    │
│  │  ViewModels (MVVM)  →  IpcClient  →  Named Pipe          │    │
│  └──────────────────────────────────────────────────────────┘    │
└──────────────────────────────────────────────────────────────────┘
                              ↕ Named Pipe (ACL: current user only)
┌──────────────────────────────────────────────────────────────────┐
│  NexLock.Service  (Windows Service, LocalSystem, admin)          │
│  ┌──────────────────────────────────────────────────────────┐    │
│  │  IpcServer  →  BlockingService / AuthService             │    │
│  │  EnforcementWorker                                       │    │
│  │    ├── EtwProcessMonitor (primary, kernel-level)         │    │
│  │    ├── PollingProcessMonitor (fallback, 250ms)           │    │
│  │    ├── HostsFileManager (website blocking)               │    │
│  │    ├── DnsSinkhole (DNS-level blocking)                  │    │
│  │    └── WfpEngine (WFP network blocking)                  │    │
│  └──────────────────────────────────────────────────────────┘    │
└──────────────────────────────────────────────────────────────────┘
                              ↓ depends on
┌──────────────────────────────────────────────────────────────────┐
│  NexLock.Infrastructure                                           │
│  ┌───────────────┐  ┌─────────────────┐  ┌───────────────────┐  │
│  │  Persistence  │  │  Security       │  │  Windows APIs     │  │
│  │  (EF Core +   │  │  (Argon2id,     │  │  (P/Invoke,       │  │
│  │   SQLite)     │  │   AES-GCM,      │  │   ETW, WFP,       │  │
│  │               │  │   DPAPI, HKDF)  │  │   Hosts, DNS)     │  │
│  └───────────────┘  └─────────────────┘  └───────────────────┘  │
└──────────────────────────────────────────────────────────────────┘
                              ↓ depends on
┌──────────────────────────────────────────────────────────────────┐
│  NexLock.Application  (use cases, interfaces)                     │
└──────────────────────────────────────────────────────────────────┘
                              ↓ depends on
┌──────────────────────────────────────────────────────────────────┐
│  NexLock.Domain  (entities, value objects, repository interfaces) │
└──────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────┐
│  NexLock.Shared  (IPC contracts, constants — no dependencies)    │
└──────────────────────────────────────────────────────────────────┘
```

**Dependency rule**: arrows only point inward. Domain has zero external dependencies.

---

## Application Blocking Pipeline

```
Windows Process Creation
         │
         ├─ ETW (Microsoft-Windows-Kernel-Process provider)
         │   └─ Fires in microseconds — before process fully loads
         │   └─ BlockRuleCache.Evaluate(processName, exePath)
         │       ├─ Allow rule matched → let through
         │       └─ Block rule matched → ProcessTerminationService.Terminate(pid)
         │
         └─ PollingProcessMonitor (every 250ms, defense in depth)
             └─ Process.GetProcesses() → evaluate each against cache
```

**Safety guards:**
- `IsProcessCritical()` checked before every `TerminateProcess()` — prevents BSOD
- PIDs 0 and 4 (System processes) are always skipped
- BlockRuleCache is lock-free (volatile reference swap) — zero contention on read path

---

## Website Blocking Pipeline

```
Browser makes DNS query for blocked domain
         │
         ├─ DNS Sinkhole (local UDP/TCP resolver on 127.0.0.1:53)
         │   └─ Matches blocked domain → returns 0.0.0.0 (NXDOMAIN-style)
         │   └─ Forwards non-blocked queries to upstream (Cloudflare 1.1.1.1)
         │
         ├─ Hosts file (/etc/hosts equivalent: C:\Windows\System32\drivers\etc\hosts)
         │   └─ Blocked domains → 0.0.0.0 (fast OS-level resolution)
         │   └─ Atomic write with backup + HMAC integrity check
         │
         └─ WFP (Windows Filtering Platform) — network-level fallback
             └─ Blocks TCP/UDP connections to blocked IPs
             └─ Survives hosts file editing, DNS changes, DoH bypass attempts
```

**Layer rationale:**
- Hosts file: zero overhead, but bypassed by DoH (DNS-over-HTTPS)
- DNS sinkhole: catches DoH-aware browsers if configured to use system DNS
- WFP: last line of defense, operates below application layer, cannot be bypassed by user-space code

---

## Password Security

```
User enters master password
         │
         └─ Argon2id (64MB memory, 4 iterations, 2 threads)
             └─ Hash stored in DB (base64, 32 bytes output)
             └─ Salt stored separately (base64, 32 bytes, cryptographically random)
             └─ Constant-time comparison (CryptographicOperations.FixedTimeEquals)
         │
         └─ HKDF-SHA256 key derivation (purpose-bound)
             ├─ "db-encryption" → AES-256-GCM database key (never persisted)
             └─ "config-signing" → HMAC-SHA256 config signing key
         │
         └─ DPAPI (CurrentUser scope)
             └─ Protects the per-installation key derivation salt
             └─ Tied to Windows user account — cannot be decrypted by other users
```

**Lockout policy:** 10 failed attempts → 15-minute lockout. Resets on success.

---

## IPC Protocol

```
UI Process                              Service Process
─────────────────────────────────────────────────────────
NamedPipeClientStream                   NamedPipeServerStream
         │                                      │
         │  [4-byte length][MessagePack bytes]  │
         │ ─────────────────────────────────► │
         │                                      │ Deserialize IpcMessage
         │                                      │ Dispatch to handler
         │  [4-byte length][MessagePack bytes]  │
         │ ◄───────────────────────────────── │
Deserialize IpcResponse                         │
```

**Security:** Pipe ACL restricts connections to current user + SYSTEM only. Service treats UI as untrusted — all inputs validated before acting.

**Message types defined in `NexLock.Shared`** (no domain type dependencies, wire-safe).

---

## Database Schema

SQLite (WAL mode, foreign keys enforced).

| Table | Purpose |
|---|---|
| `MasterPasswords` | Single-row Argon2id hash + salt |
| `BlockRules` | App and website block/allow rules |
| `RuleCategories` | Built-in + custom categories (Social Media, Gaming, Adult…) |
| `Schedules` | Daily/weekly/specific-date/focus session schedules |
| `FocusSessions` | Active and historical focus session records |
| `BlockEvents` | Append-only audit log of every block action |

Database encryption key is derived from the master password via HKDF and never persisted. The database is unreadable without the password.

---

## Website Blocking — Technical Decisions

### Why not HTTPS inspection (MITM)?
HTTPS inspection requires installing a root CA certificate into the Windows trust store. This is invasive, creates a new attack surface (the CA private key), and breaks certificate transparency. **Not implemented by default.** May be added as an advanced opt-in feature in M8.

### Why WFP over a kernel minifilter driver?
A kernel minifilter driver (for TLS inspection) requires EV code signing and kernel driver signing, which costs ~$500/year minimum and takes weeks to provision. WFP (Windows Filtering Platform) runs in the kernel networking stack, is accessible from user-space via `fwpuclnt.dll`, and does not require driver signing. Effective enough for our use case.

### Why a local DNS sinkhole over just the hosts file?
The hosts file is bypassed by browsers using DNS-over-HTTPS (DoH). Chrome, Firefox, and Edge all support DoH and may use it by default. Our DNS sinkhole intercepts the system DNS port (53), but DoH goes over port 443 directly to DNS providers. The correct response is to block known DoH provider IPs via WFP (1.1.1.1, 8.8.8.8, 9.9.9.9 — for blocked domains only, pass-through for allowed) which is implemented in the WFP layer.

---

## Technology Choices

| Concern | Choice | Rationale |
|---|---|---|
| Language | C# / .NET 10 | Best Windows API access, mature ecosystem |
| UI | WPF + CommunityToolkit.Mvvm | Battle-tested, system tray, MVVM, no framework overhead |
| Database | SQLite + EF Core 10 | Zero install, embedded, ACID, WAL mode for concurrency |
| Password hashing | Argon2id | Memory-hard, OWASP recommended, side-channel resistant |
| Encryption | AES-256-GCM | NIST-approved, authenticated encryption, hardware-accelerated |
| Key derivation | HKDF-SHA256 | RFC 5869, purpose-bound keys, built into .NET BCL |
| Secret storage | Windows DPAPI | OS-level protection, no master key to manage |
| IPC | Named Pipes + MessagePack | Low latency, typed, versioned, ACL-securable |
| Process monitoring | ETW kernel provider | Kernel-level, microsecond latency, admin-only |
| Network blocking | WFP + Hosts file + DNS | Layered defense, no driver signing required |
| Testing | xUnit | De-facto .NET standard |
