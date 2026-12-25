# KirokuG2 Architecture and Data Flow

## Scope

KirokuG2 is a custom C# logging and observability solution implemented as an Azure Functions pipeline. The solution records structured operation logs, stores them temporarily in PlyQor, normalizes them into SQL Server records, and exposes query and portal endpoints.

The primary solution file is:

```text
KirokuG2/kirokug2-solution/KirokuGen2.sln
```

The repository targets .NET 10 through `Directory.Build.props`.

## High-level architecture

```text
Consuming application
    |
    | KirokuG2.Module.Client
    | HTTP POST /api/Collector?token=...
    v
KirokuG2.Function.Service
    |
    | PlyQor document tagged "upload"
    v
KirokuG2.Function.Processor
    |
    | SQL stored procedures
    v
KirokuG2 SQL tables
    |
    +--> KirokuG2.Function.Service /api/Query
    |
    +--> KirokuG2.Function.Portal
```

## Client-side logging

The public client API is in `KirokuG2.Module.Client`:

- `KManager.Configure(bool upload = false)`
- `KManager.NewInstance(string function)`
- `KManager.Critical(string data)`
- `KManager.UploadLogs()`
- `IKLog.Trace`, `Info`, `Error`, `Metric`, `NewBlock`, and `Dispose`
- `IKBlock.Tag`, `Stop`, and `Dispose`

`KManager.Configure` reads:

- `WEBSITE_SITE_NAME` as the source identifier.
- `KIROKU_CFG` as a comma-separated collector URL and token.

Configuration sends an activation record. `NewInstance` creates a `KLog`, which immediately records an instance-start record. Disposing the `KLog` records the instance result and submits the collected log data to `KStorage`.

The example usage is in:

```text
KirokuG2/kirokug2-solution/KirokuG2.Function.Injektr/Program.cs
KirokuG2/kirokug2-solution/KirokuG2.Function.Injektr/Functions/AuditFunc.cs
```

With `upload: true`, completed logs are transmitted immediately. With `upload: false`, logs are retained in an in-memory cache and uploaded asynchronously after a ten-second delay.

`KManager.Critical` bypasses normal initialization and sends a critical record directly. This is intended for failures that occur before normal Kiroku setup.

## Record protocol

Each record is emitted as:

```text
<UTC ISO timestamp>,<type>,<data>
```

The observed record types are:

| Type | Meaning |
|---|---|
| `A` | Activation |
| `C` | Critical event |
| `I` | Instance start |
| `SI` | Instance stop |
| `B` | Block start |
| `SB` | Block stop |
| `E` | Error |
| `M` | Metric |
| `T` | Trace/info event |

The client uses `$` inside structured data. Metric data is encoded as:

```text
M,<metric-type>$<key>$<value>
```

`KLog` removes line breaks from data before appending it to the log buffer. Metric keys containing `$` are rejected.

## Collector and temporary storage

`KirokuG2.Function.Service` exposes:

- `Collector` — accepts a log request body and stores it in PlyQor with the `upload` tag.
- `Query` — retrieves a stored document by ID after validating a query token.

Collector configuration is loaded from the `[kiroku-service]` configuration section:

```ini
[kiroku-service]
database=""
storage_url=""
storage_container=""
storage_token=""
collector_tokens=""
query_tokens=""
```

The Collector validates the `token` query parameter against `collector_tokens`. It returns status-like string values such as `200`, `400`, and `404.3` in an `OkObjectResult`.

## Processor and SQL persistence

`KirokuG2.Function.Processor` runs the loader on a timer. Its startup sequence:

1. Loads `kiroku-processor` configuration through Configurator.
2. Creates a PlyQor-backed `LogProvider`.
3. Creates and initializes a SQL-backed `SQLProvider`.
4. Registers both providers with `KLoaderManager`.
5. Configures the Kiroku client with direct upload enabled.

`KLoaderManager.ProcessLogs` selects up to 500 documents tagged `upload`, supports single logs and `##multi-log-start` documents, parses the record protocol, and writes normalized records through stored procedures.

Successfully processed documents are retagged from `upload` to `archive`. Malformed single documents are written to the quarantine table and retagged `quarantine`.

The Processor writes to these tables:

- `tbl_KirokuG2_Activation`
- `tbl_KirokuG2_Critical`
- `tbl_KirokuG2_Instance`
- `tbl_KirokuG2_Block`
- `tbl_KirokuG2_Error`
- `tbl_KirokuG2_Metric`
- `tbl_KirokuG2_Quarantine`

The corresponding table and procedure scripts are under:

```text
KirokuG2/kirokug2-database/table
KirokuG2/kirokug2-database/proc
```

## Query and portal

`KirokuG2.Function.Portal` initializes `KirokuG2.Internal.Portal` and exposes a `Portal` HTTP function. The portal uses Vyudro page management and supports:

- Sign-in
- Login
- Querying by KLog ID
- Viewing a retrieved raw log

Portal query configuration is in the `[kquery]` section of the portal configuration:

```ini
[kquery]
kquery-url=<url>
kquery-token=<token>
```

Portal HTML templates are in:

```text
KirokuG2/kirokug2-solution/KirokuG2.Function.Portal/Resources/Templates
```

## Maintenance

`MaintenanceFunc` deletes records older than seven days from all seven Kiroku tables. The retention period is hardcoded in:

```text
KirokuG2/kirokug2-solution/KirokuG2.Function.Processor/Functions/MaintenanceFunc.cs
```
