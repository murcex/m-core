# PlyQor Setup Standard

Use this document when adding PlyQor to a new C# application or Azure Function.

## 1. Add the client reference

For a project inside this repository:

```xml
<ProjectReference Include="$(MCoreRoot)PlyQor\plyqor-solution\PlyQor.Module.Client\PlyQor.Module.Client.csproj" />
```

The client project declares:

```text
PackageId: Murcex.PlyQor.Client
Version: 1.0.1
```

Prefer the repository project reference unless an approved package source and version are available.

## 2. Configure the storage endpoint

Use the Configurator `worker` section:

```ini
[worker]
url="https://<plyqor-instance>.azurewebsites.net/api/Storage"
container="<container-name>"
token="<container-token>"
```

Do not commit real tokens or SQL connection strings.

## 3. Create the client

```csharp
using PlyQor.Client;

var client = new PlyClient(
    workerConfig["url"],
    workerConfig["container"],
    workerConfig["token"]);
```

The constructor rejects empty URI, container, or token values.

## 4. Execute operations

```csharp
var inserted = client.Insert(
    "document-id",
    "document-value",
    new List<string> { "Example", "Active" });

var selected = client.Select("document-id");
var tags = client.SelectTags("document-id");
var updated = client.UpdateData("document-id", "new-value");
var deleted = client.Delete("document-id");
```

Check the response:

```csharp
if (!result.TryGetValue("Status", out var status) ||
    !string.Equals(status, "True", StringComparison.OrdinalIgnoreCase))
{
    result.TryGetValue("Trace", out var trace);
    result.TryGetValue("Code", out var code);
    throw new InvalidOperationException(
        $"PlyQor operation failed. Code={code}, Trace={trace}");
}
```

## 5. Configure the storage Function

The server project is:

```text
PlyQor/plyqor-solution/PlyQor.Function.Storage
```

Its Configurator document must contain:

```ini
[plyqor]
database="<sql-connection-string>"
trace_retention="-1"
```

The storage Function startup:

1. Calls `ConfiguratorManager.Execute()`.
2. Passes the result to `PlyQorManager.Initialize`.
3. Starts the isolated Azure Functions host.

The HTTP endpoint is:

```text
POST /api/Storage
```

The request body is a JSON object containing `Token`, `Container`, `Operation`, and operation-specific fields.

## 6. Prepare the database

Apply the SQL assets under:

```text
PlyQor/plyqor-database
```

At minimum, deploy the data, tag, and trace tables plus the CRUD and trace procedures. Apply the retention procedures when scheduled retention is enabled.

The initial `System` container must contain a `Containers` record. Each configured container should provide values equivalent to:

```json
{
  "Tokens": "[\"container-token\"]",
  "Retention": "-30"
}
```

The exact record format is determined by the deployed SQL data and the `System` container initialization process.

## 7. Enable retention if required

The storage Function contains a timer-triggered `Retention` Function scheduled for:

```text
0 0 1 * * *
```

This invokes `PlyQorManager.Retention()` to apply container data retention and trace retention.

## 8. Validate setup

Verify:

- The client reference resolves.
- The storage URL ends in `/api/Storage`.
- The container token is allowed by the `System` container configuration.
- The SQL tables and procedures are deployed.
- `PlyQorManager.Initialize` can load the `plyqor` section.
- A successful operation returns `Status=True` and `Code=OK`.
- Rejected tokens return a failure code and trace identifier.
- Insert, select, update, delete, and tag operations behave as expected.
- Trace rows are written for both successful and failed operations.
- Retention is tested separately before enabling the timer in production.
