# Orbital Phase 4: Local Hub

Phase 4 adds `Orbital.Internal.Hub`, an in-process Hub implementation and client boundary. It does not install a service, expose HTTP, execute uploaded modules, or start scheduler work.

## Build and run

Build the existing solution:

```powershell
dotnet build .\Orbital\orbital-solution\Orbital.sln
```

Run the standalone service with a master root and test device:

```powershell
.\Orbital.Agent.exe --root C:\Orbital --device-id device-1
```

On the first run, the service initializes and exits. Run it again to start the Hub and Agent. The Hub portion of the master root contains:

```text
C:\Orbital\hub\
  upload\
  failed\
  log\
  inventory\
    content\
    snapshots\
    staging\
    current.txt
```

The Hub root is outside the application binary and is never used as the Phase 3 runtime `modules` or `tasks` directory. Initialization is repeatable and preserves existing data. Use `Ctrl+C` to stop `Orbital.Agent.exe`; the service performs ongoing Agent checks and scheduling.

## Package contract

Place complete ZIP files in `upload`. Use a temporary non-`.zip` name while copying, then rename to `.zip` after the copy finishes. ZIPs are processed in case-insensitive filename order; the ZIP filename has no semantic meaning.

Every ZIP has root `package.json`:

```json
{
  "module": "DummyModule",
  "app": {
    "version": "1.0.0",
    "executable": "DummyModule.exe"
  },
  "removeTasks": ["obsolete-task"]
}
```

An app package contains files below `app/`, including the executable, configuration, DLLs, and any other support files. `app.version` and `app.executable` are required when `app/` contains files. A tasks-only package omits `app` and contains one or more `tasks/*.ini` files. A removal-only package omits `app` and `tasks` and supplies nonempty `removeTasks`.

Module and task identifiers use 1-64 ASCII letters, digits, `.`, `_`, or `-`, beginning with a letter or digit. Identifiers are case-insensitive for collision checks. Task INI files use the existing scheduler shape:

```ini
[morning-task]
module=DummyModule
cycle=1m
```

Supported schedules are `1m`, `5m`, `10m`, `15m`, `30m`, `1h`, and daily UTC `HH:mm`. Tasks are associated with the package module. Upserts replace only the named task; omitted tasks remain. Removing an absent task is a logged no-op. A task cannot be both supplied and removed in one package.

Packages are staged and fully validated before publication. Absolute paths, traversal, duplicate or case-colliding ZIP paths, symbolic links, unsupported root paths, malformed metadata, missing executables, invalid tasks, unsafe identifiers, and extraction limits are rejected. Rejected ZIPs remain in `failed` with a unique ZIP copy and `.error.txt` file. Uploaded code is never executed.

## Version and publication behavior

The Hub uses a provisional manual-selection rule: a newly imported module version becomes selected for the configured device regardless of its version string. Version ordering is not implemented. A module/version pair is immutable:

- identical reimports are no-ops;
- different content under the same module/version is rejected;
- a new version replaces only the selected module record;
- existing tasks are preserved when a new app version is selected.

Content is stored once under `inventory/content/<sha256>`. Immutable manifest snapshots are stored under `inventory/snapshots/<master-hash>.json`; `inventory/current.txt` is replaced only after a complete snapshot is ready. The master hash is SHA-256 over compact JSON containing the device ID and sorted module/task/file records, excluding the hash itself. ZIP names, entry order, and upload time are not included.

The current hash check processes and awaits the selected upload pass before returning. An empty inbox returns the current hash, or `HasPublication=false` when no package has been published. Earlier snapshots and their referenced files remain available after later publications.

## Consumer boundary

`IOrbitalHubClient` exposes:

```text
CheckMasterHashAsync(deviceId)
GetManifest(deviceId, masterHash)
GetFile(deviceId, masterHash, fileId)
```

The service composes `LocalHub` behind `LocalHubClient`; a future HTTP client can replace that implementation without changing the consumer contract. Manifest and file retrieval are bound to the requested immutable snapshot. Unknown devices, hashes, and file IDs return explicit result statuses.

## Tests

Run the new Hub tests:

```powershell
dotnet test .\Orbital\orbital-solution\Orbital.Internal.Hub.Test\Orbital.Internal.Hub.Test.csproj
```

Run all Orbital and standalone logger tests:

```powershell
dotnet test .\Orbital\orbital-solution\Orbital.sln
dotnet test .\Orbital\logging-solution\Orbital.Logging.sln
```

The automated Hub tests cover combined, tasks-only, and removal packages; manifest and file retrieval; old snapshot retrieval; deterministic hashes; identical and conflicting reimports; unsafe ZIP quarantine; unknown devices; content deduplication; and local logging. The Audit command was exercised as a same-process hash-check host. No network, service installation, or uploaded executable execution is required or performed.

This prototype assumes one process and one non-overlapping caller. It does not implement scheduling, device registration, authorization, HTTP, module installation, garbage collection, signatures, version ordering, or multi-process coordination.
