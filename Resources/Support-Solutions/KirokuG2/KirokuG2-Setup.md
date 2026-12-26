# KirokuG2 KLog Setup Standard for New Solutions

## Purpose

Use this document when adding KirokuG2 logging to a new C# solution in this repository. The goal is for an AI coding agent to adopt the existing KLog pattern consistently rather than introducing a separate application logger for the same operational events.

This document covers the **KirokuG2 client and KLog usage pattern**. Collector, PlyQor, Processor, SQL, and portal deployment are outside this focused setup, but the configured Collector endpoint must be available for logs to be delivered successfully.

## 1. Inspect the new solution before editing

Identify:

- The executable or application entry point.
- Azure Function startup code, if applicable.
- HTTP request, timer, queue, worker, and scheduled-job boundaries.
- Existing logging abstractions and exception boundaries.
- Existing Kiroku references.
- The solution's configuration and secret-loading mechanism.

Before adding new Kiroku setup, search for:

```text
KManager.Configure
KManager.NewInstance
KManager.Critical
NewBlock
.Info(
.Trace(
.Error(
.Metric(
```

If Kiroku is already configured, preserve the existing global configuration and extend the established usage pattern instead of adding another configuration call.

## 2. Add the Kiroku client reference

When the new project is inside this repository, use the existing project reference pattern:

```xml
<ProjectReference Include="$(MCoreRoot)KirokuG2\kirokug2-solution\KirokuG2.Module.Client\KirokuG2.Module.Client.csproj" />
```

The repository-wide `Directory.Build.props` supplies the target framework and `MCoreRoot` value.

`KirokuG2.Module.Client.csproj` declares package metadata for `Murcex.KirokuG2`. The repository does not document an external package feed or release process, so do not invent a package version or feed. Prefer the project reference when working inside this repository unless an explicit package source and version have been provided.

Add the namespace where the API is used:

```csharp
using KirokuG2;
```

## 3. Provide required runtime configuration

The client reads configuration directly from environment variables:

```text
WEBSITE_SITE_NAME=<stable source/application identifier>
KIROKU_CFG=<collector-base-url>,<collector-token>
```

`WEBSITE_SITE_NAME` becomes the Kiroku source value. `KIROKU_CFG` is used to construct:

```text
<collector-base-url>/api/Collector?token=<collector-token>
```

Do not commit real tokens or connection values. Use the solution's existing secret and environment configuration mechanism.

The current client expects the `KIROKU_CFG` value to contain at least two comma-separated components. Invalid or missing values fail during configuration or first transmission.

## 4. Configure Kiroku once at startup

Call `KManager.Configure(...)` once during application startup, before any call to `KManager.NewInstance(...)`.

For a directly uploading application:

```csharp
using KirokuG2;

KManager.Configure(true);
```

For the delayed in-memory upload mode:

```csharp
KManager.Configure(false);
```

The existing examples use startup configuration in:

```text
KirokuG2/kirokug2-solution/KirokuG2.Function.Injektr/Program.cs
KirokuG2/kirokug2-solution/KirokuG2.Function.Processor/Program.cs
KirokuG2/kirokug2-solution/KirokuG2.Function.Portal/Program.cs
```

Use `true` when the application should submit completed logs immediately. Use `false` only when the application's lifecycle can safely accommodate the client's delayed in-memory upload behavior.

## 5. Create one KLog per operation boundary

Create a KLog at the boundary of each meaningful operation:

- Azure Function invocation.
- HTTP request handler.
- Timer or scheduled job.
- Queue or message handler.
- Long-running application operation.

Use a stable operation name. Do not use a random ID or an unstable display string.

```csharp
using KirokuG2;

public void Run()
{
    using (var klog = KManager.NewInstance("Orders-Process"))
    {
        try
        {
            klog.Info("Processing started");

            ProcessOrders(klog);
        }
        catch (Exception ex)
        {
            klog.Error(ex.ToString());
            throw;
        }
    }
}

private static void ProcessOrders(IKLog klog)
{
    klog.Trace("Loading orders");
}
```

Disposal is required. It writes the instance-stop record and submits the collected log data.

Do not create a new KLog for every helper method when those helpers are part of the same logical operation. Pass the existing `IKLog` into nested methods instead.

## 6. Use the KLog event methods consistently

| API | Use for |
|---|---|
| `Info(string)` | Normal operational milestones and useful state changes. |
| `Trace(string)` | Detailed diagnostic information. |
| `Error(string)` | An exception or failed sub-operation within the current operation. |
| `NewBlock(string)` | A meaningful nested operation whose duration should be measured. |
| `Metric(string, int/double/float)` | Numeric measurements associated with the operation. |
| `Critical(string)` | A failure before a normal KLog instance can be created. |

The current Processor stores metrics in `decimal(10,2)` and parses metric values as decimals. Prefer numeric metric overloads. Do not prescribe boolean or string metrics as a standard until their Processor behavior is clarified.

Use stable metric keys and document their unit where the name alone is not sufficient:

```csharp
klog.Metric("orders_processed", processedCount);
klog.Metric("duration_ms", elapsedMilliseconds);
```

## 7. Time nested work with blocks

Use a block around a meaningful step:

```csharp
using (var block = klog.NewBlock("DatabaseRead"))
{
    LoadData();
    klog.Trace($"Completed block {block.Tag}");
}
```

`KBlock` emits a start and stop record. Prefer one block per meaningful operation rather than wrapping every statement.

Always dispose the block, preferably with `using`. `Stop()` is available when an explicit early stop is required.

## 8. Handle startup failures with Critical

If configuration or startup fails before `KManager.NewInstance(...)` can be used, use:

```csharp
try
{
    KManager.Configure(true);
}
catch (Exception ex)
{
    KManager.Critical($"Kiroku setup failed: {ex}");
    throw;
}
```

Use `Critical` only for failures outside a normal KLog scope. Once a KLog exists, record operation failures with `Error`.

## 9. Azure Functions pattern

For an isolated Azure Function:

```csharp
using KirokuG2;
using Microsoft.Extensions.Hosting;

KManager.Configure(true);

new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .Build()
    .Run();
```

At the Function boundary:

```csharp
[Function("Orders-Process")]
public void Run(FunctionContext functionContext)
{
    using (var klog = KManager.NewInstance(
        functionContext.FunctionDefinition.Name))
    {
        try
        {
            klog.Info("Function started");
            ExecuteWork(klog);
        }
        catch (Exception ex)
        {
            klog.Error(ex.ToString());
            throw;
        }
    }
}
```

The repository examples are:

```text
KirokuG2/kirokug2-solution/KirokuG2.Function.Injektr
Sensor/sensor-solution/Sensor.Function.Scanner
PlyQor/plyqor-solution/PlyQor.Function.Injektr
```

## 10. Existing logging migration

When a new solution already has logging:

1. Keep framework logging when it is required for platform diagnostics.
2. Use KLog for operational events that must enter the Kiroku pipeline.
3. Do not mechanically replace every framework logger call.
4. Map request, job, and function boundaries to KLog instances.
5. Preserve exception propagation behavior unless the target code explicitly requires a change.
6. Add Kiroku context to nested service methods by passing `IKLog`.
7. Avoid logging the same exception repeatedly at unrelated layers.

The adoption goal is consistent Kiroku operational telemetry, not removal of all other logging providers.

## 11. Required verification

Before considering KLog setup complete, verify:

- The client project reference resolves.
- `KManager.Configure(...)` executes before any `NewInstance` call.
- `WEBSITE_SITE_NAME` is present in the target environment.
- `KIROKU_CFG` contains the expected Collector URL and token.
- Every created KLog is disposed.
- Startup failures use `Critical`.
- Operation failures use `Error`.
- Important nested work uses blocks.
- Metrics use numeric overloads and valid stable keys.
- The Collector endpoint receives the resulting request when integration infrastructure is available.
- The solution's focused tests cover the new logging boundaries.

## 12. Known client limitations

The setup agent must not conceal these current behaviors:

- `KManager` and its configuration are static and process-global.
- Delayed upload mode uses in-memory storage and a ten-second asynchronous delay.
- There is no implemented durable local fallback or retry policy in `Transmitter`.
- Transport failures are written to the console and return `false`.
- `KLog` removes line breaks from data.
- Metric keys containing `$` are rejected.
- The backend currently treats metric values as decimal values even though the client exposes boolean and string overloads.

If the new solution requires different durability, retry, metric, or hosting behavior, stop and document the required design decision rather than inventing a Kiroku API.
