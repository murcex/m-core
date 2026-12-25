# PlyQor Architecture

## Scope

PlyQor is a token-protected key/value and tag storage platform backed by SQL Server. It exposes a reusable client, an internal query/storage engine, Azure Functions endpoints, scheduled retention, and an audit application.

The primary solution is:

```text
PlyQor/plyqor-solution/PlyQor.sln
```

The repository also contains a separate portal/container solution under:

```text
PlyQor/plyqor-telluride/Murcex.PlyQor.sln
```

## Request flow

```text
PlyQor.Module.Client
    |
    | JSON POST: Token, Container, Operation, operation data
    v
PlyQor.Function.Storage
    |
    v
PlyQorManager.Query()
    |
    +--> parse and validate request
    +--> validate container token
    +--> validate operation
    +--> QueryProvider
             |
             v
       StorageProvider
             |
             v
       SQL stored procedures
             |
             v
       tbl_PlyQor_Data / tbl_PlyQor_Tag
```

Every query creates a `PlyQorTrace`. The trace records the container, operation, result code, status, and duration in `tbl_PlyQor_Trace`.

## Client API

`PlyClient` is constructed with:

```csharp
new PlyClient(uri, container, token)
```

It supports:

- Insert and update data values.
- Insert, select, update, and delete tags.
- Select a value by key.
- Select keys by tag and count.
- Select all tags for a key or container.
- Delete a key or all tags for a key.

Each client operation serializes a request dictionary, sends an HTTP `POST`, and deserializes a response dictionary.

## Request and response model

Request keys include:

```text
Token, Container, Operation, Key, Data, Tag, Tags, Aux
```

Response keys include:

```text
Status, Code, Data, Trace
```

Tags are serialized as a JSON array inside the `Tags` string value. Successful responses use `Status=true` and `Code=OK`. Failures include a status code and a trace identifier.

## Storage model

The database scripts define:

- `tbl_PlyQor_Data` — one data value per container and key.
- `tbl_PlyQor_Tag` — tag associations for container/key pairs.
- `tbl_PlyQor_Trace` — operation tracing and retention records.

The engine delegates CRUD operations to SQL stored procedures under:

```text
PlyQor/plyqor-database/proc
```

Container and key values are generally normalized to uppercase before storage operations.

## Initialization and container authorization

`PlyQorManager.Initialize` expects the `plyqor` configuration section. It loads the database connection and trace-retention setting, then reads the `System` container's `Containers` record.

That record supplies per-container:

- `Tokens` — JSON list of allowed tokens.
- `Retention` — retention period in days.

The resulting token map is used by request validation. The service rejects requests whose token is not allowed for the requested container.

## Retention

The scheduled `Retention` Function runs monthly and:

1. Applies each configured container's data-retention policy.
2. Applies the trace-retention policy to `tbl_PlyQor_Trace`.

Retention operations are implemented as SQL stored procedures and are traced like normal operations.

## Security and transport

The Storage Function uses anonymous Azure Function authorization. Authorization is therefore performed by PlyQor's request-body token and container validation rather than by the Functions authorization level.

The client uses HTTPS and a custom certificate callback that accepts normal valid certificates and Microsoft Azure Function wildcard certificates. Access tokens are sent in the JSON request body.
