# Configurator Setup Standard

Use this document when adding Configurator to a new C# Azure Function application in this repository.

## 1. Add the client reference

For a project inside this repository:

```xml
<ProjectReference Include="$(MCoreRoot)Configurator\configurator-solution\Configurator.Module.Client\Configurator.Module.Client.csproj" />
```

The client project declares:

```text
PackageId: Murcex.Configurator
Version: 1.0.2
```

The repository does not document an external package feed. Prefer the project reference unless a package source and version have been explicitly provided.

The client also references:

```xml
<ProjectReference Include="$(MCoreRoot)Implements\implements-solution\Implements.Module.Configuration\Implements.Module.Configuration.csproj" />
```

## 2. Configure the application identity

Set:

```text
WEBSITE_SITE_NAME=<application-name>
```

This value is sent as the `app` query parameter and determines which configuration document the service returns:

```text
<application-name>.ini
```

Use a stable application identifier that matches the service's Blob Storage document and access configuration.

## 3. Choose a client mode

### Default cached mode

```text
PYLON_CFG=<configurator-base-url>,<access-key>
```

The client checks the local cache first and retrieves the configuration from the service only when the cache is unavailable.

### Memory-only mode

```text
PYLON_CFG=<configurator-base-url>,<access-key>,memoryonly
```

The client retrieves the configuration without writing the local cache.

### Embedded mode

```text
PYLON_CFG={"embedded":{"SETTING":"VALUE"}}
```

The client reads the configuration directly from the environment variable and does not call the Configurator service.

## 4. Load configuration during startup

```csharp
using Configurator;

var config = ConfiguratorManager.Execute();
```

Then validate and pass the appropriate section to the application component:

```csharp
if (!config.TryGetValue("my-application", out var applicationConfig))
{
    throw new InvalidOperationException(
        "Missing my-application configuration section.");
}

var endpoint = applicationConfig["endpoint"];
```

Do not assume sections or keys exist. The client returns nested string dictionaries and does not perform typed binding.

## 5. Azure Functions startup example

```csharp
using Configurator;
using Microsoft.Extensions.Hosting;

var config = ConfiguratorManager.Execute();

var host = new HostBuilder()
    .ConfigureFunctionsWebApplication()
    .Build();

host.Run();
```

If the application uses Kiroku, preserve the established startup order and error handling for both systems. The repository commonly loads Configurator first and then initializes the application-specific component and Kiroku.

## 6. Configure the Configurator service

The service project is:

```text
Configurator/configurator-solution/Configurator.Function.Service
```

Its service-side `PYLON_CFG` uses embedded storage configuration:

```json
{
  "embedded": {
    "STORAGE_ACCOUNT": "<storage-account-or-connection-value>",
    "STORAGE_CONTAINER": "<container-name>"
  }
}
```

The Blob Storage container must contain:

```text
access
<application-name>.ini
```

The `access` document must contain an application section with comma-separated tokens:

```ini
[my-application]
tokens=<access-key>
```

The application document contains the configuration consumed by the client:

```ini
[my-application]
endpoint=https://example
timeout=30
```

The service endpoint is:

```text
GET /api/Configurator?key=<access-key>&app=<application-name>
```

## 7. Validate setup

Verify:

- The client project reference resolves.
- `WEBSITE_SITE_NAME` matches the intended application document.
- `PYLON_CFG` uses the intended mode.
- The access key is allowed for the application.
- The expected `<application-name>.ini` document exists.
- The configuration parses into the expected section and keys.
- Default mode creates or reads the expected local cache.
- Memory-only mode does not require local cache persistence.
- Embedded mode works without a service request.
- Consumer code validates required values and converts types explicitly.

## 8. Do not invent unsupported behavior

The current implementation does not establish:

- A typed configuration-binding API.
- A package feed or external package installation command.
- A cross-platform cache path.
- Configuration versioning or migrations.
- Automatic secret rotation.
- Strict schema validation.

If the new application requires any of these, document the design decision separately rather than assuming Configurator provides it.
