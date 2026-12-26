# Orbital Logger Summary

## Location

The standalone logging solution is located at:

```text
Orbital\logging-solution\Orbital.Logging.sln
```

Projects:

```text
Orbital.Logging          // Class library
Orbital.Logging.Test     // MSTest project
```

Namespace:

```csharp
Murcex.Orbital.Logging
```

## Implemented API

The logger follows the KLog pattern without referencing the real Kiroku solution.

### Manager

- `KManager.Configure(LocalKLogOptions, source)`
- `KManager.NewInstance(function)`
- `KManager.Critical(data)`

### Log instance

`IKLog` / `KLog` provide:

- `Trace`
- `Info`
- `Error`
- Numeric, Boolean, and String `Metric` overloads
- `NewBlock`
- `Dispose`

### Blocks

`IKBlock` / `KBlock` provide:

- `Tag`
- `Stop`
- `Dispose`

## Local logging behavior

The log directory is explicitly configured through `LocalKLogOptions.DirectoryPath`.

Each completed log instance creates a local file named:

```text
<guid>-<timestamp>.txt
```

Records use a Kiroku-style format:

```text
<UTC timestamp>,<type>,<data>
```

Supported record types include:

- Instance start and stop.
- Trace and info events.
- Error events.
- Numeric, Boolean, and String metrics.
- Block start and stop.
- Critical events.

Additional behavior:

- Error records cause the instance-stop result to indicate failure.
- Newlines are removed from record data.
- Metric keys containing `$` are rejected.
- Block disposal is idempotent.
- Invalid configuration is rejected explicitly.
- There is no console fallback.

## Isolation

The logger is completely independent of the existing Kiroku implementation:

- No reference to `KirokuG2`.
- No Kiroku package or namespace dependency.
- No collector URL or token.
- No HTTP transmission.
- No scheduler integration yet.

## Validation

The MSTest suite currently passes:

```text
5 passed, 0 failed
```

Covered behavior includes:

- Local file creation and filename format.
- Instance lifecycle records.
- Block records and idempotent stopping.
- Metrics and validation.
- Error result handling.
- Critical records.
- Invalid configuration handling.

## Future work

- Decide how the logger will be configured by an application or Windows worker.
- Add an Orbital scheduler logging adapter.
- Create an Audit project for manually testing the scheduler.
- Decide whether a future local-capable Kiroku implementation should replace this API directly or use an adapter.
