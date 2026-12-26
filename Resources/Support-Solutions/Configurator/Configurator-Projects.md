# Configurator Project Inventory

The projects below are members of:

```text
Configurator/configurator-solution/Configurator.sln
```

## `Configurator.Module.Client`

**Type:** Reusable library and package.

**Package metadata:**

- Package ID: `Murcex.Configurator`
- Version: `1.0.2`
- Description: Azure Function Configuration Utility Client

**Purpose:** Retrieves and parses application configuration through Configurator.

**Important components:**

- `ConfiguratorManager` — public retrieval and mode-selection entry point.
- `Core.Configuration` — environment-variable names, modes, paths, URL format, and error constants.
- `Internal.Transmitter` — HTTP retrieval and Base64 response decoding.
- `Internal.StorageAccessor` — local Azure Function `Config.ini` cache.

**Dependencies:**

- `Implements.Module.Configuration`
- `System.Text.Json` version `10.0.14`

## `Configurator.Internal.Storage`

**Type:** Internal service library.

**Purpose:** Implements the server-side access-control and Blob Storage retrieval layer.

**Important components:**

- `CfgSvcManager` — initializes service storage access and authorizes configuration requests.
- `Core.Configuration` — initializes storage from embedded configuration.
- `Storage.Authentication` — maps document names to allowed tokens.
- `Storage.StorageClient` — reads documents from Azure Blob Storage.

**Dependencies:**

- `Azure.Storage.Blobs` version `12.30.1`
- `Implements.Module.Configuration`
- `KirokuG2.Module.Client`

## `Configurator.Function.Service`

**Type:** Azure Functions HTTP application.

**Purpose:** Exposes the `Configurator` HTTP endpoint.

**Startup flow:**

1. `ConfiguratorManager.Execute()` loads the service's embedded configuration.
2. `CfgSvcManager.Initialize(config)` initializes Blob Storage and access mappings.
3. `KManager.Configure(true)` enables Kiroku telemetry.

**Endpoint:**

```text
GET /api/Configurator?key=<key>&app=<application>
```

**Dependencies:**

- Azure Functions isolated worker.
- HTTP and ASP.NET Core worker extensions.
- `Configurator.Internal.Storage`.
- `Configurator.Module.Client`.
- `KirokuG2.Module.Client`.

## `Configurator.Function.Audit.Default`

**Type:** Azure Functions audit application.

**Purpose:** Verifies default client mode, including local `Config.ini` caching.

The startup code deletes the local cache before calling `ConfiguratorManager.Execute`, then reports whether the cache was recreated.

## `Configurator.Function.Audit.Memory`

**Type:** Azure Functions audit application.

**Purpose:** Verifies memory-only retrieval mode using `PYLON_CFG` with the `memoryonly` suffix.

It confirms that the expected configuration value is returned without testing persistent cache creation.

## `Configurator.Function.Audit.Embedded`

**Type:** Azure Functions audit application.

**Purpose:** Verifies embedded JSON configuration mode.

Its local settings provide an embedded JSON object through `PYLON_CFG`, and startup checks the returned `embedded` section.

## Related repository consumers

Configurator is consumed by multiple applications outside its solution:

- `KirokuG2.Function.Service`
- `KirokuG2.Function.Processor`
- `KirokuG2.Function.Portal`
- `PlyQor.Function.Injektr`
- `PlyQor.Function.Storage`
- `PlyQor.Application.Audit`
- `Sensor.Function.Scanner`
- `Murcex.Vyudro.Function.Audit`

These consumers generally call `ConfiguratorManager.Execute()` during startup and then read a named section from the returned nested dictionary.
