# KirokuG2 Integration Guidance and Open Questions

This document records what an AI coding agent should inspect and apply when integrating KirokuG2 into another C# solution. It is based on the current source and examples, not on an assumed external API.

## Standard integration sequence

### 1. Inventory the target solution

Identify:

- Application and worker entry points.
- Azure Functions, ASP.NET, background jobs, and scheduled tasks.
- Existing logging abstractions and providers.
- Existing Kiroku references.
- Existing configuration and secret-loading mechanisms.
- Existing tests around error handling and telemetry.

Search for existing usage of:

```text
KManager.Configure
KManager.NewInstance
KManager.Critical
KManager.UploadLogs
NewBlock
.Info(
.Trace(
.Error(
.Metric(
```

### 2. Add the client dependency

The client project is `KirokuG2.Module.Client`, with package metadata declaring `Murcex.KirokuG2`. The repository itself consumes shared libraries through `ProjectReference`; the exact external package publication and versioning process is not documented in this repository and must be confirmed before using a package reference outside this repository.

### 3. Configure the runtime

The current client expects:

```text
WEBSITE_SITE_NAME=<source identifier>
KIROKU_CFG=<collector URL>,<collector token>
```

`KManager.Configure(...)` must run before `KManager.NewInstance(...)`.

The source identifier comes from `WEBSITE_SITE_NAME`, and the operation/function name is supplied to `NewInstance`.

### 4. Create one scoped log per meaningful operation

Use a `using` scope around each function invocation, request, scheduled job, or comparable operation:

```csharp
using (var klog = KManager.NewInstance("Stable-Operation-Name"))
{
    try
    {
        klog.Info("Operation started");

        using (var block = klog.NewBlock("Important-Step"))
        {
            // Work being timed
        }
    }
    catch (Exception ex)
    {
        klog.Error(ex.ToString());
    }
}
```

Disposal is significant: it records the instance result and submits the buffered log.

### 5. Use the event types consistently

- `Info` or `Trace` — diagnostic events that do not represent failure.
- `Error` — an exception or failed operation within an initialized Kiroku instance.
- `Critical` — startup/configuration failures before a normal instance can be created.
- `NewBlock` — a meaningful nested operation whose duration should be observed.
- `Metric` — supported numeric measurements or tags, subject to current Processor behavior.

Use stable operation and block names. The SQL schema limits source, function, IDs, block names, metric keys, and messages to fixed lengths.

### 6. Confirm the backend pipeline

An integration is incomplete unless the deployment includes the required backend path:

1. Collector Function.
2. PlyQor storage container and token.
3. Processor Function.
4. SQL tables and stored procedures.
5. SQL permissions for the insert procedures.
6. Query endpoint or portal if operators need retrieval.

The service and processor configuration examples are:

```text
KirokuG2/kirokug2-solution/KirokuG2.Function.Service/example.Config.ini
KirokuG2/kirokug2-solution/KirokuG2.Function.Processor/example.Config.ini
```

### 7. Test the integration

At minimum, test:

- Initialization with valid configuration.
- Initialization failure and `Critical`.
- A successful instance.
- An instance containing an error.
- A nested block.
- Numeric metrics.
- Upload and Processor ingestion.
- Malformed or quarantined documents.
- Application shutdown behavior when delayed upload is enabled.

## Where logging belongs

The repository's examples place Kiroku logging at application-operation boundaries:

- Azure Function entry points create the instance.
- Inner library methods receive and reuse the existing `IKLog` where appropriate.
- Exceptions are recorded at the boundary that has enough context to explain the failure.
- Blocks surround meaningful sub-operations such as retention work.

Avoid creating unrelated Kiroku instances for every helper method. Pass the existing `IKLog` into nested operations when the work is part of the same logical operation.

## Assessing existing Kiroku usage

For a solution that already uses Kiroku, an AI agent should produce an inventory containing:

| Check | Questions |
|---|---|
| Startup | Is `Configure` called exactly where the process starts? Is it called more than once? |
| Source | Is `WEBSITE_SITE_NAME` present and stable in each deployment? |
| Endpoint | Does `KIROKU_CFG` contain the expected collector URL and token? |
| Lifetime | Are `KLog` instances always disposed? |
| Boundaries | Does each Function/request/job have an appropriate instance? |
| Errors | Are setup failures handled with `Critical` and operation failures with `Error`? |
| Blocks | Are important nested operations timed? |
| Metrics | Are metric names stable and values compatible with the Processor? |
| Backend | Are uploaded records processed and archived? |
| Security | Are collector/query tokens protected and separated? |

## Confirmed limitations and open questions

### Metric type mismatch

The public client supports `int`, `double`, `float`, `bool`, and `string` metrics. The Processor parses metric values with `Decimal.TryParse`, and the SQL schema stores them as `decimal(10,2)`. The existing tests validate numeric metrics only. Boolean and string metric behavior therefore requires clarification or additional implementation before it should be prescribed as a supported integration pattern.

### Delayed upload durability

`Configure(false)` uses an in-memory cache and a delayed upload task. The source does not show durable local persistence or a shutdown flush guarantee. Applications that can terminate shortly after logging may lose pending records.

### Transport reliability

`Transmitter` catches transport failures and writes them to the console. Retry and durable fallback behavior are not implemented.

### Configuration outside Azure Functions

The client directly reads environment variables and constructs the Collector URL. The repository does not document a non-Azure hosting adapter or dependency-injection integration pattern.

### Database setup

Table and procedure scripts exist, but the database setup and security documents contain placeholders. Required database creation, migration order, read permissions, and operational deployment steps need confirmation.

### Retention

Processor maintenance deletes records older than seven days. The period is hardcoded rather than configuration-driven.

### HTTP and token security

Collector and Query Functions use anonymous Function authorization and validate query-string tokens in application code. The intended threat model, token rotation process, and production transport requirements need explicit documentation.

### Package distribution

The client declares package metadata, but this repository does not establish the published feed, release workflow, or version compatibility policy.

## Proposed reusable Markdown standard

Future integration documentation should use this outline:

1. Purpose and scope.
2. Target solution inventory.
3. Dependency and package setup.
4. Required environment variables and secrets.
5. Startup configuration.
6. Operation and request logging pattern.
7. Error and critical-event handling.
8. Block and metric conventions.
9. Collector, storage, Processor, and SQL prerequisites.
10. Query and portal options.
11. Existing-usage assessment checklist.
12. Tests and verification.
13. Failure modes and recovery.
14. Security and retention requirements.
15. Known limitations and unresolved questions.
