# Configurator Architecture

## Scope

Configurator is an Azure Functions-based configuration distribution system with a reusable client library. It retrieves an application-specific configuration document from a Configurator service, optionally caches it locally, and converts it into the nested dictionary format used by consuming applications.

The main solution is:

```text
Configurator/configurator-solution/Configurator.sln
```

## High-level architecture

```text
Consuming Azure Function
    |
    | Configurator.Module.Client
    | WEBSITE_SITE_NAME + PYLON_CFG
    v
ConfiguratorManager.Execute()
    |
    +--> Embedded JSON configuration
    |
    +--> Memory-only HTTP request
    |
    +--> Local Config.ini cache
             |
             +--> Configurator HTTP service when cache is absent
                              |
                              v
                      Azure Blob Storage
                      access + <app>.ini
```

The consuming client returns:

```csharp
Dictionary<string, Dictionary<string, string>>
```

Configuration parsing is provided by `Implements.Configuration.ConfigurationUtility`.

## Client flow

`ConfiguratorManager.Execute()`:

1. Reads `WEBSITE_SITE_NAME` as the application identifier.
2. Reads `PYLON_CFG`.
3. Uses embedded mode when `PYLON_CFG` contains `embedded`.
4. Otherwise parses `PYLON_CFG` as:

   ```text
   <configurator-base-url>,<configurator-key>[,memoryonly]
   ```

5. Builds the service URL:

   ```text
   <base-url>/api/Configurator?key=<configurator-key>&app=<WEBSITE_SITE_NAME>
   ```

6. Uses memory-only mode when the optional third value is `memoryonly`.
7. Otherwise attempts to read the local Azure Function `Config.ini` cache.
8. If the cache is unavailable, calls the service, writes the response to the cache, and reads it back.
9. Deserializes the configuration lines using `ConfigurationUtility`.

## Operating modes

### Default mode

Default mode first checks:

```text
D:\home\data\app\cfg\Config.ini
```

If the file exists, it is used without making a service request. If it does not exist, the client calls the Configurator service and writes the returned lines to the cache.

### Memory-only mode

When `PYLON_CFG` ends with `memoryonly`, the client calls the Configurator service and returns the parsed configuration without writing a local cache.

### Embedded mode

When `PYLON_CFG` contains `embedded`, the value is treated as JSON representing the nested configuration dictionary. No Configurator service request is made.

Example:

```json
{
  "embedded": {
    "TestKey": "TestValue"
  }
}
```

## Configurator service flow

`Configurator.Function.Service` initializes by:

1. Calling `ConfiguratorManager.Execute()`.
2. Passing the result to `CfgSvcManager.Initialize`.
3. Calling `KManager.Configure(true)` for service telemetry.

The `Configurator` HTTP Function accepts `key` and `app` query parameters.

`CfgSvcManager`:

1. Loads storage settings from the embedded configuration.
2. Reads an `access` document from Azure Blob Storage.
3. Parses the access document into application-to-token mappings.
4. Checks whether the supplied key is allowed for the requested application.
5. Reads `<app>.ini` from Blob Storage.
6. Returns the document bytes when authorization succeeds.

The endpoint uses anonymous Azure Function authorization and performs application-level key validation.

## Storage layout inferred from code

The service expects an Azure Blob container containing:

```text
access
<application-name>.ini
```

The `access` document is expected to contain sections with a `tokens` value. The exact deployment fixture is not present in the repository, but the code expects a structure equivalent to:

```ini
[application-name]
tokens=token-one,token-two
```

The application document is named from the `app` query parameter:

```text
<app>.ini
```

## Observability

The Configurator service uses Kiroku logging:

- `Configurator-Storage` is the service operation name.
- Missing keys and application names are recorded as info events.
- Authorization and storage failures are recorded as error events.
- Failures outside the normal KLog scope use `KManager.Critical`.

## External dependencies

- Azure Functions isolated worker.
- Azure Blob Storage through `Azure.Storage.Blobs`.
- `Implements.Configuration`.
- `KirokuG2.Module.Client`.
- `System.Text.Json` for embedded mode.
