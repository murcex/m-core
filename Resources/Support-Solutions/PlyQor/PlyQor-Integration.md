# PlyQor Integration Guidance

Use this document when changing an existing PlyQor consumer or replacing direct storage calls with the PlyQor client.

## Assess existing usage

Search for:

```text
PlyClient
PlyQorManager.Initialize
PlyQorManager.Query
PlyQor.Function.Storage
client_url
client_container
client_token
```

Confirm:

- The storage Function URL.
- The container name.
- The token source and rotation process.
- The operations used by the application.
- The expected `Status`, `Code`, `Data`, and `Trace` response keys.
- Whether the application needs tag queries or retention.

## Standard client flow

```csharp
var client = new PlyClient(
    storageUrl,
    container,
    token);

var result = client.Insert(key, data, "Tag");
```

The client returns `Dictionary<string, string>` rather than typed result objects. Consumers should validate `Status` and `Code` before reading `Data`, and should retain `Trace` for diagnostics.

## Operation families

### Insert

- `Insert(key, data, tags)`
- `InsertTag(key, tag)`

### Select

- `Select(key)`
- `Select(key, count)` — key list by tag.
- `SelectCount(tag)`
- `SelectTags(key)`
- `SelectTags()` — all tags in a container.

### Update

- `Update(key, newKey)`
- `UpdateData(key, data)`
- `UpdateTag(key, oldTag, newTag)`
- `UpdateTag(oldTag, newTag)` — rename a tag value.

### Delete

- `Delete(key)`
- `DeleteTag(key, tag)`
- `DeleteTag(tag)`
- `DeleteTags(key)`

## Configuration integration

The repository's Azure Function consumers load PlyQor settings through Configurator:

```ini
[worker]
url="https://<plyqor-instance>.azurewebsites.net/api/Storage"
container="..."
token="..."
```

The storage service uses a `plyqor` section:

```ini
[plyqor]
database="sql_connection_string"
trace_retention="-1"
```

The `System` container must provide the `Containers` record used during engine initialization. Each container configuration needs the JSON-encoded `Tokens` list and, when retention is required, a `Retention` value.

## Response handling

Treat these values as part of the compatibility contract:

```text
Status=true, Code=OK
Status=false, Code=<error code>, Trace=<trace id>
400 — malformed request
401 — token blocked
```

Do not silently treat an empty result dictionary as success.

## Safe change procedure

1. Identify all callers of the affected client method or operation.
2. Preserve the request key and operation string exactly.
3. Confirm SQL procedure parameter and result changes with the database scripts.
4. Preserve token validation before query execution.
5. Preserve trace creation and the returned trace identifier.
6. Test both successful and rejected-token requests.
7. Test tag and key casing because the storage layer normalizes many values to uppercase.
8. Check retention behavior when changing container configuration.

## Confirmed limitations and risks

- The HTTP endpoint is anonymous and relies on body tokens for authorization.
- Tokens are transmitted in request JSON and should be treated as secrets.
- The client does not check HTTP status before deserializing the response.
- HTTP calls are synchronous inside the client.
- The custom certificate callback contains deployment-specific Azure certificate logic.
- Client and server return untyped dictionaries and string-encoded values.
- Trace logging catches and suppresses database logging failures.
- The code contains `=+` assignments in some multi-row update/insert paths; verify affected-row counts before relying on them.
- Retention configuration is initialized from the `System` container and is not a typed external schema.

Treat changes to these behaviors as compatibility-sensitive.
