# Orbital Phase 3: Tasks and Modules

Phase 3 extends the Phase 2 Audit application with a local home directory, task INI loading, module discovery, and real process execution. Scheduler and logger core behavior remain unchanged. The process executor is still behind `IScheduledTaskExecutor`.

## Home layout

Run Phase 3 with an explicit home directory:

```powershell
dotnet run --project .\Orbital\orbital-solution\Orbital.Application.Audit\Orbital.Application.Audit.csproj -- --home C:\OrbitalAudit
```

Startup creates these directories if they are missing and never replaces existing files:

```text
C:\OrbitalAudit\
  system\
  modules\
  tasks\
  logs\
```

`system` is reserved for future configuration and manifests. Phase 3 always uses `<home>\logs`; the Phase 2 application `Config.ini` and its `log_directory` setting are used only by the existing Phase 2 mode. This keeps the two modes explicit rather than silently changing Phase 2 configuration precedence.

## Install the dummy module

Publish the dummy module as a Windows self-contained single-file executable:

```powershell
dotnet publish .\Orbital\orbital-solution\Orbital.Application.DummyModule\Orbital.Application.DummyModule.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -o C:\OrbitalDummyPublish
```

The project targets .NET 10 and requires a .NET 10 SDK. Copy the published `DummyModule.exe` into:

```text
C:\OrbitalAudit\modules\DummyModule\DummyModule.exe
```

Copy `Config.example.ini` from the dummy module project to `Config.ini` beside the executable. Set `application.output_directory` to a separate directory outside the home directory, for example:

```ini
[application]
output_directory=C:\OrbitalDummyOutput
```

The module creates the configured output directory when needed and writes uniquely named UTC-stamped text files. It never overwrites an existing output file.

## Define a task

Create one INI file per task under `<home>\tasks`, for example `dummy-task.ini`:

```ini
[dummy-task]
module=DummyModule
cycle=1m
```

Supported schedules are `1m`, `10m`, `15m`, `30m`, and `1h`, or a daily UTC time such as `01:00`:

```ini
[daily-dummy]
module=DummyModule
at_utc=01:00
```

Task IDs must be unique case-insensitively. Each file must have one section and exactly one of `cycle` or `at_utc`. The referenced module must resolve to `modules\<module>\<module>.exe`. Invalid task files or missing executables fail startup with the file and task where available. An empty tasks directory is valid.

## Observe and stop the Audit

Start the Audit command above. The accelerated Audit clock advances one scheduler minute per second, so a `1m` task runs shortly after startup. Scheduler events and module stdout/stderr are printed to the console. Completed scheduler log instances are written under `<home>\logs`; dummy output files appear under the configured external output directory.

Press `Ctrl+C` to stop. Cancellation terminates the child process tree and waits for active runs to finish before the Audit process exits. This is a provisional Phase 3 Audit policy, not a final production shutdown policy.

## Tests

The solution tests cover home initialization, task loading, module validation, adapter behavior, executor result mapping, and dummy-module output behavior:

```powershell
dotnet test .\Orbital\orbital-solution\Orbital.sln
dotnet test .\Orbital\logging-solution\Orbital.Logging.sln
```

The process runner uses redirected stdout/stderr concurrently with an output cap, sets the module directory as the working directory, treats nonzero exit codes as failures, and uses Windows process-tree termination during cancellation. Production retries, live reload, service installation, module installation, and persistent history remain out of scope.
