# Orbital Phase 2 Audit

## Purpose

Phase 2 added a locally runnable host around the existing scheduler and standalone local logger. Its current host is `Orbital.Agent.exe`; the original Audit-only command is retained here as historical Phase 2 context.

No real module processes, Windows service installation, network transmission, Kiroku dependency, or production task configuration is used.

## Solution and projects

The service project is part of:

```text
Orbital\orbital-solution\Orbital.sln
```

Projects:

```text
Orbital.Application.Service          // Orbital.Agent.exe host
Orbital.Application.Service.Test     // MSTest integration tests
```

The service project references the existing scheduler, standalone logger, and the repository's `Implements.Configuration` project through `ProjectReference`.

## Configuration

The current host derives its logging and storage paths from the master root:

```text
Orbital.Agent.exe --root C:\Orbital --device-id device-1
```

## Running the Audit

The current host is run from the published executable:

```powershell
.\Orbital.Agent.exe --root C:\Orbital --device-id device-1
```

On first run the root structure is initialized and the process exits; run it again to start scheduling. The service clock advances one scheduler minute per real second. Press `Ctrl+C` to stop cleanly.

The application creates three in-memory scheduled tasks:

- `quick-task` completes quickly.
- `slow-task` remains active long enough to demonstrate skipped overlap events.
- `failing-task` intentionally fails to demonstrate failure logging.

The scheduler still uses its normal due-time, fixed-rate, overlap, concurrency, and cancellation behavior. Only the injected Audit clock is accelerated for manual observation.

## Logging integration

`SchedulerKLogLogger` implements the scheduler's existing `ISchedulerLogger` abstraction.

Event mapping:

| Scheduler event | Local KLog behavior |
| --- | --- |
| Dispatch | Starts one KLog instance for the task and records the dispatch |
| Skipped overlap | Adds a trace record to the active task log |
| Completed | Records completion and disposes the task log |
| Failed | Records an error and disposes the task log with a failure result |
| Cancelled | Records cancellation as an error and disposes the task log with a failure result |

Each task has an independent active KLog instance. Concurrent task events cannot mix task information, and a task log is not disposed until its terminal event.

Every event is also written to the console. Console output is a second intentional output, not a fallback for failed local logging. Local write failures are reported as `[LOGGER FAILURE]` and rethrown.

## Validation

The Audit tests cover:

- Relative log-directory resolution.
- Missing and invalid configuration.
- Dispatch, overlap, completion, failure, and cancellation event mapping.
- Local file lifecycle and failure result records.
- Console output.
- Concurrent task separation.
- Local write failure reporting.

Run the Audit tests with:

```powershell
dotnet test .\Orbital\orbital-solution\Orbital.Application.Service.Test\Orbital.Application.Service.Test.csproj
```

Run all existing Orbital tests with:

```powershell
dotnet test .\Orbital\orbital-solution\Orbital.sln
dotnet test .\Orbital\logging-solution\Orbital.Logging.sln
```

## Out of scope

- Production task files or INI parsing beyond the small Audit setting.
- Real module discovery or execution.
- Dummy module executables.
- Windows service hosting or installation.
- Remote logging, HTTP transmission, collectors, or Kiroku integration.
- Persistent history, retries, distributed locking, or crash recovery.
