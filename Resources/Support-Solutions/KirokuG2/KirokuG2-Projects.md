# KirokuG2 Project Inventory

The projects below are members of `KirokuG2/kirokug2-solution/KirokuGen2.sln`.

## `KirokuG2.Module.Client`

**Type:** Library and package.

**Purpose:** Consumer-facing Kiroku logging client.

**Important components:**

- `KManager` — global configuration, instance creation, critical logging, and upload control.
- `IKLog` and `KLog` — instance logging API and implementation.
- `IKBlock` and `KBlock` — scoped block timing.
- `KStorage` — immediate or delayed upload behavior.
- `DataProvider` — environment-variable configuration and Collector URL construction.
- `Transmitter` — HTTP POST transport.

**Dependencies:** No explicit package references. It references the repository-wide .NET 10 target.

The project declares package metadata including package ID `Murcex.KirokuG2`.

## `KirokuG2.Internal.Loader`

**Type:** Library.

**Purpose:** Processes uploaded Kiroku documents and persists normalized records.

**Important components:**

- `KLoaderManager` — parsing and persistence orchestration.
- `KLogSeralializer` — single-log and multi-log deserialization.
- `LogProvider` — PlyQor access.
- `SQLProvider` — stored-procedure access.
- `LogInstance`, `LogBlock`, `LogError`, and `LogMetric` — normalized domain models.
- `Insert*Operation` classes — SQL stored-procedure calls.
- `ILogProvider`, `ISQLProvider`, and `IKLogSeralializer` — abstraction points.

**Dependencies:**

- `Microsoft.Data.SqlClient`
- `System.Security.Cryptography.Pkcs` as declared in the project file
- `PlyQor.Module.Client`
- `KirokuG2.Module.Client`

## `KirokuG2.Function.Injektr`

**Type:** Azure Functions timer-triggered sample/audit application.

**Purpose:** Demonstrates client configuration and normal logging usage.

**Example behavior:**

- Configures Kiroku without immediate upload.
- Creates an instance using the Function runtime name.
- Records info and error events.
- Records a double metric.
- Creates and disposes a block.
- Uses `KManager.Critical` if setup fails.

**Dependencies:**

- Azure Functions isolated worker
- Azure Functions timer extension
- `KirokuG2.Module.Client`

## `KirokuG2.Function.Service`

**Type:** Azure Functions HTTP application.

**Purpose:** Provides the Collector and Query HTTP endpoints.

**Important components:**

- `CollectorFunc` — validates collector tokens and stores raw documents in PlyQor.
- `QueryFunc` — validates query tokens and retrieves raw documents.
- `Core.Configuration` — loads storage settings and token lists.

**Dependencies:**

- Azure Functions isolated worker
- HTTP and ASP.NET Core worker extensions
- `Configurator.Module.Client`
- `PlyQor.Module.Client`

## `KirokuG2.Function.Processor`

**Type:** Azure Functions timer-triggered processing application.

**Purpose:** Converts uploaded raw logs into SQL Server records and performs retention maintenance.

**Important components:**

- `ProcessorFunc` — periodically invokes `KLoaderManager.ProcessLogs`.
- `MaintenanceFunc` — deletes records older than seven days.
- `Core.Configuration` — loads database and PlyQor settings.
- Startup wiring in `Program.cs` — creates and registers providers.

**Dependencies:**

- Azure Functions isolated worker
- Azure Functions timer extension
- `Microsoft.Data.SqlClient`
- `System.Security.Cryptography.Pkcs` as declared
- `Configurator.Module.Client`
- `PlyQor.Module.Client`
- `KirokuG2.Internal.Loader`
- `KirokuG2.Module.Client`

## `KirokuG2.Internal.Loader.Test`

**Type:** MSTest test project.

**Purpose:** Tests loader parsing and persistence decisions without live external services.

**Important components:**

- `ExampleKLogs` — valid, multi-instance, metric, and malformed protocol examples.
- `MockLogProvider` — in-memory uploaded-log source.
- `MockSQLProvider` — tracks normalized persistence calls.
- `MockKLog` — captures loader diagnostics and metrics.
- `Index` and `EdgeCases` — behavioral tests.

**Dependencies:**

- `KirokuG2.Internal.Loader`
- MSTest
- Microsoft.NET.Test.Sdk
- coverlet collector

The focused test project currently passes nine tests.

## `KirokuG2.Internal.Portal`

**Type:** Library.

**Purpose:** Implements the portal's page selection, configuration, and log-viewing behavior.

**Important components:**

- `PortalManager` — public initialization and page generation entry points.
- `Initializer` and `Configuration` — Vyudro and Kiroku Query setup.
- `PageFuncSelector` — routes page names.
- `LoginPage`, `QueryLogPage`, and `ViewLogPage` — page behavior.

**Dependencies:**

- `Murcex.Implements.DataTools`
- `Murcex.Vyudro.Module.Client`

## `KirokuG2.Function.Portal`

**Type:** Azure Functions HTTP application.

**Purpose:** Hosts the Kiroku portal endpoint and its HTML resources.

**Important components:**

- `PortalFunc` — creates a Kiroku log instance around each portal request.
- `Program.cs` — loads Configurator settings, initializes the portal, and enables Kiroku upload.
- `Resources/Templates` — sign-in, login, query, and log-view pages.

**Dependencies:**

- Azure Functions isolated worker
- HTTP and ASP.NET Core worker extensions
- `Configurator.Module.Client`
- `KirokuG2.Module.Client`
- `KirokuG2.Internal.Portal`
- `Murcex.Implements.DataTools`
- `Murcex.Vyudro.Module.Client`

## Related database assets

The database scripts are not projects in the Visual Studio solution. They define the Kiroku tables, insert procedures, and partial security setup under:

```text
KirokuG2/kirokug2-database
```
