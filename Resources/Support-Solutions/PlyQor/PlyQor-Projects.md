# PlyQor Project Inventory

## Primary solution

```text
PlyQor/plyqor-solution/PlyQor.sln
```

### `PlyQor.Module.Client`

Reusable client library with package metadata:

- Package ID: `Murcex.PlyQor.Client`
- Version: `1.0.1`

`PlyClient` exposes the public CRUD and tag API. Internal component classes build operation-specific request dictionaries and use `Transmitter` for HTTP transport.

### `PlyQor.Internal.Engine`

Core server-side library. It contains:

- `PlyQorManager` — initialization, query dispatch, and retention.
- Validation services — request parsing, token checks, and operation checks.
- Query providers — operation-specific request handling.
- Storage providers — SQL stored procedure calls.
- `PlyQorTrace` — SQL-backed operation tracing.
- Request, result, status, and operation constants.

Dependencies include `Microsoft.Data.SqlClient` and `System.Security.Cryptography.Pkcs`.

### `PlyQor.Function.Injektr`

Timer-triggered audit Function. It loads a `worker` configuration section, creates a `PlyClient`, and exercises insert, select, update, and delete operations every five minutes.

### `PlyQor.Function.Storage`

HTTP storage Function. It reads the request body, passes the JSON to `PlyQorManager.Query`, and returns the serialized result.

It also contains the monthly `Retention` timer Function.

### `PlyQor.Application.Audit`

Console audit application. It loads a local `Config.ini` file and can run storage-provider, manager, and client test suites, including document-capacity tests.

## Database assets

```text
PlyQor/plyqor-database
```

Contains SQL tables, views, CRUD procedures, trace procedures, retention procedures, and database setup/security notes.

## Telluride solution

```text
PlyQor/plyqor-telluride/Murcex.PlyQor.sln
```

This is a separate portal and container-management surface.

### `Murcex.PlyQor.Function.Portal`

Azure Functions web portal serving HTML templates and portal operations.

### `Murcex.PlyQor.Internal.Portal`

Portal page and operation logic for login, container management, and query operations.

### `Murcex.PlyQor.Internal.Container`

Container lifecycle operations, token retrieval, retention policy access, and container upload/download.

### `Murcex.PlyQor.Internal.Retention`

Container retention management operations.

## Repository consumers

PlyQor is used by solution components including the audit Function and portal. Search repository-wide for:

```text
PlyClient
PlyQorManager
PlyQor.Module.Client
PlyQor.Function.Storage
```

When changing request or response keys, update both the client constants and engine constants together.
