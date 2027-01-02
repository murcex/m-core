# Orbital Phase 5: Local Agent

Phase 5 adds `Orbital.Internal.Agent`, hosted by the standalone `Orbital.Agent.exe` application. The Agent consumes the Phase 4 local Hub contract and runs the Hub, Agent manager, scheduler, and module executor in one process. It does not add HTTP, remote configuration, a Windows service, signatures, device registration, or remote telemetry.

## Build and run

```powershell
dotnet build .\Orbital\orbital-solution\Orbital.sln
dotnet test .\Orbital\orbital-solution\Orbital.sln
dotnet test .\Orbital\logging-solution\Orbital.Logging.sln
```

Publish the Windows single-file executable:

```powershell
dotnet publish .\Orbital\orbital-solution\Orbital.Application.Service\Orbital.Application.Service.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None
```

Run it with one master root and a device ID:

```powershell
.\Orbital.Agent.exe --root C:\Orbital --device-id device-1
```

The service derives separate owned roots:

```text
C:\Orbital\
  agent\
    managed\modules\<module>\<version-hash>\
    managed\tasks\
    storage\<module>\
    logs\
    state\
      desired.json
      applied.json
      applied.hash
      pending.hash
    staging\
  hub\
    upload\
    failed\
    log\
    inventory\
      content\
      snapshots\
      staging\
      current.txt
```

On the first run, the executable creates the complete structure, initializes the local Hub and Agent directories, logs initialization, and exits without starting scheduled work. Run the executable a second time to perform the startup Hub check and launch normal operation. If the structure is incomplete, missing directories are created and the process exits again.

The Hub root is used only through `IOrbitalHubClient`. The Agent owns its `agent` subtree:

Installed module-version directories and task INI files are Hub-managed. Module versions must not write into their installed directory. On activation, the Agent creates `agent\storage\<module-id>` if needed and exposes that path as `ORBITAL_MODULE_STORAGE`; it is shared by versions and tasks of the same module and starts empty for a new module. When a module is removed, cleanup deletes its Agent-owned storage only after no desired or retained versions, active runs, pending updates, or staged work reference it. Logs, state, and unrelated paths are never removed by this policy. Phase 3 files are not adopted; use a separate Agent home for managed content.

## Module tasks, arguments, and configuration

Multiple task IDs may reference the same module and executable. Task-specific values belong in the task definition rather than the module-wide `Config.ini`. The planned execution shape is:

```ini
[temperature-reading]
module=DummyModule
cycle=1m
argument.sensor_id=outside-01
argument.unit=celsius
argument.duration_seconds=8
argument.storage_action=append
```

Orbital expands only documented, reserved tokens when constructing the process argument list:

```text
${ORBITAL_TASK_ID}        -> temperature-reading
${ORBITAL_MODULE_ID}      -> DummyModule
${ORBITAL_MODULE_ROOT}    -> C:\Orbital\agent\managed\modules\DummyModule\<version-hash>
${ORBITAL_MODULE_STORAGE} -> C:\Orbital\agent\storage\DummyModule
```

`ORBITAL_MODULE_ROOT` is the immutable installed module-version directory and may contain author-supplied read-only files such as `task-cfg`. `ORBITAL_MODULE_STORAGE` is the module-specific writable runtime directory. `ORBITAL_TASK_STORAGE` and `ORBITAL_TASK_CONFIG` are intentionally not part of this contract; required configuration is deployed with the module or supplied as task arguments. Unknown tokens are rejected; path-policy enforcement for arbitrary task arguments remains future hardening.

The prototype process runner now passes each `argument.<name>=<value>` entry as
`--<name> <value>`, using the process API's argument list so values are not
manually shell-quoted. It also sets `ORBITAL_TASK_ID`, `ORBITAL_MODULE_ID`,
`ORBITAL_MODULE_ROOT`, and `ORBITAL_MODULE_STORAGE` in the child environment.
Unknown `${...}` tokens are rejected. The dummy module accepts
`--sensor-id`, `--unit`, `--duration-seconds`, and `--storage-action` (`append`
or `write`). When module storage is available, it writes per-task run state
under `storage\tasks\<task-id>`.

For the accelerated local demonstration, use two five-minute tasks:

```ini
[fast-sensor]
module=DummyModule
cycle=5m
argument.sensor_id=outside-01
argument.unit=celsius
argument.duration_seconds=1
argument.storage_action=append

[slow-sensor]
module=DummyModule
cycle=5m
argument.sensor_id=outside-02
argument.unit=celsius
argument.duration_seconds=8
argument.storage_action=append
```

The service clock advances one scheduler minute per real second, so the
five-minute boundary occurs every five real seconds in the demonstration.
The slow task remains active across the next boundary and its due occurrence
is skipped; the fast task completes before that boundary. For a real-time
demonstration, set `duration_seconds` to a value between 360 and 540 instead.

## Startup, updates, and offline operation

Startup performs the Hub hash check before enabling module dispatch. A changed or unavailable local manifest is retrieved through the Hub client, persisted as desired state, and then its individual files are fetched and SHA-256 verified. Even an unchanged hash inventories every manifest-managed file. Valid files are not downloaded again; missing or changed files are repaired when the Hub is available.

`pending.hash` is written before preparation and is removed only after activation and `applied.json`/`applied.hash` persistence. A failed download, validation, or activation blocks new module dispatches while existing runs finish. A restart with a pending update remains blocked until the desired state is successfully prepared and activated. Internal Hub checks remain available for recovery.

If the Hub has no publication or is unavailable, the Agent distinguishes that condition in its log and uses only a locally persisted, verified applied manifest. If no applied state exists, module dispatch remains blocked. An unavailable Hub is not interpreted as a deletion request.

## Scheduling and live versions

The Agent registers hidden internal tasks in the same scheduler:

| Task | Schedule |
| --- | --- |
| `__orbital_system_hub_check` | every 15 minutes |
| `__orbital_system_cleanup` | daily at 03:00 UTC |

Interval schedules use fixed UTC boundaries and support `1m`, `5m`, `10m`, `15m`, `30m`, and `1h`. A due check dispatches at most one overdue occurrence and advances to a future boundary. Existing runs retain their version. A task ID has one active-run marker across definition changes, removal, reintroduction, and module-version activation; a due occurrence while active is skipped.

For debugging, every scheduler cycle emits a summary to the console and local logs. A cycle with no due work reports `zero jobs to run`; a cycle that dispatches work reports the number started and each task ID. The Audit clock advances one scheduler minute per second, so these summaries make each accelerated cycle visible without waiting for a real minute.

New module versions are installed side by side and selected for new dispatches only after complete activation. Cleanup skips versions referenced by active runs or pending state and removes retired versions only in later passes when no references remain.

## Hub package demonstration

Create a Phase 4 package ZIP and copy it into `<root>\hub\upload` using a temporary non-`.zip` filename, then rename it to `.zip`. The Agent process performs its startup Hub pass and applies the resulting manifest. Use `Ctrl+C` to stop `Orbital.Agent.exe`.

For a controlled demonstration, publish an initial package, then a tasks-only package, then a new module version while a task is held running. Publish an invalid package or make a file unavailable to observe dispatch blocking, then restore the package and allow the next Hub check to recover. Trigger cleanup while the old version is still referenced; it must log a skip, and a later pass may remove it after the run completes.

Managed module processes are supervised with a Windows Job Object configured to terminate descendants when the Agent process exits. Normal task cancellation also terminates the process tree. Job association is established immediately after process creation; failure kills the child and fails the task rather than leaving an unsupervised process. Crash verification requires running `Orbital.Agent.exe` and a real managed child on Windows; the automated cross-platform test suite does not claim to verify an actual Agent crash.

## Tests and prototype limits

The focused Agent tests cover desired/applied persistence, unchanged-hash startup auditing and repair, and failed-update dispatch blocking. Service-host tests cover the retained Phase 2/3 host components; Scheduler, Hub, Service, and logger tests remain in their existing projects. This is a single-process prototype: it does not implement HTTP retries, remote configuration, authorization, rollout, version policies, multi-device coordination, Windows service installation, signatures, or process reconnection after a crash.
