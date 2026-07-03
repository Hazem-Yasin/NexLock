# NexLock

A professional Windows application for application and website blocking, scheduling, focus mode, and parental controls.

## Status

| Milestone | Status | Description |
|-----------|--------|-------------|
| M1 — Foundation | ✅ Complete | Security core, domain model, Windows Service, WPF shell |
| M2 — App Blocking | ✅ Complete | ETW monitor, polling fallback, lock screen, block rule CRUD |
| M3 — Web Blocking | 🔨 In Progress | Hosts file, DNS sinkhole, WFP, website rule engine |
| M4 — Scheduling | ⬜ Planned | Daily/weekly schedules, focus mode, work/study/sleep modes |
| M5 — Dashboard | ⬜ Planned | Statistics, logging, toast notifications |
| M6 — Hardening | ⬜ Planned | Anti-tamper, dark mode, import/export |
| M7 — Adult Content | ⬜ Planned | DNS filtering, SafeSearch, category database |
| M8 — Packaging | ⬜ Planned | MSIX installer, auto-update, code signing |

## Requirements

- Windows 10 22H2 or Windows 11
- .NET 10 Runtime
- Administrator privileges (required for ETW, WFP, hosts file management)

## Building

```bash
dotnet restore NexLock.slnx
dotnet build NexLock.slnx
dotnet test NexLock.slnx
```

## Running

Start the Service (requires admin):

```bash
dotnet run --project src/NexLock.Service
```

Start the UI:

```bash
dotnet run --project src/NexLock.UI
```

## Project Structure

```
src/
├── NexLock.Domain/          Pure domain: entities, value objects, repository interfaces
├── NexLock.Shared/          IPC contracts and constants shared between Service and UI
├── NexLock.Application/     Use cases, services, application-layer interfaces
├── NexLock.Infrastructure/  EF Core, security, Windows APIs, IPC implementation
├── NexLock.Service/         Windows Service host (background enforcement)
└── NexLock.UI/              WPF application (configuration and management UI)

tests/
├── NexLock.Domain.Tests/        Domain entity invariant tests
├── NexLock.Application.Tests/   Block engine, use case tests
└── NexLock.Infrastructure.Tests/ Crypto, DB, and integration tests
```

## Architecture

See [ARCHITECTURE.md](docs/ARCHITECTURE.md) for full technical documentation.

## Security

See [SECURITY.md](docs/SECURITY.md) for the threat model and security decisions.
