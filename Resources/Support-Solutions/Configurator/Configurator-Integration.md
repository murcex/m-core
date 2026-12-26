# Configurator Integration Guidance

Use this document when assessing or changing a solution that already uses Configurator.

## Discover existing usage

Search the solution for:

```text
using Configurator;
ConfiguratorManager.Execute()
PYLON_CFG
WEBSITE_SITE_NAME
Config.ini
memoryonly
embedded
```

Inspect:

- The startup or Program file.
- The project reference to `Configurator.Module.Client`.
- The project's `WEBSITE_SITE_NAME`.
- The `PYLON_CFG` value and selected mode.
- The section name read from the returned dictionary.
- Whether the application expects a local cache.
- Whether Kiroku is configured before or after configuration retrieval.

## Standard consumer flow

A consumer normally loads configuration during startup:

```csharp
using Configurator;

var config = ConfiguratorManager.Execute();

if (!config.TryGetValue("my-application", out var applicationConfig))
{
    throw new InvalidOperationException(
        "Missing [my-application] configuration section.");
}
```

The Configurator client does not provide typed binding or required-key validation. Consumers must validate sections, keys, and value formats themselves.

## Configuration mode assessment

### Default mode

Use when the application should cache the retrieved configuration locally in an Azure Function environment.

Expected setting:

```text
PYLON_CFG=<url>,<key>
```

The first successful retrieval is written to the local Configurator cache path.

### Memory-only mode

Use when configuration must be retrieved at startup without writing a local cache.

Expected setting:

```text
PYLON_CFG=<url>,<key>,memoryonly
```

This is used by the repository's memory audit and many local/example settings.

### Embedded mode

Use when the configuration is supplied directly as JSON through an environment variable.

Example:

```text
PYLON_CFG={"embedded":{"SETTING":"VALUE"}}
```

The current implementation detects embedded mode by checking whether the raw value contains the text `embedded`, then deserializes the entire value as JSON.

## Server-side access model

When changing the Configurator service, preserve the relationship between:

```text
app query value -> <app>.ini blob name
key query value -> token allowed in access document
```

The service reads the `access` blob and expects each section to contain a comma-separated `tokens` value. It then checks the requested application and key before returning the application document.

The service's storage configuration is embedded in its own `PYLON_CFG` value:

```json
{
  "embedded": {
    "STORAGE_ACCOUNT": "<access_key>",
    "STORAGE_CONTAINER": "<container>"
  }
}
```

Do not expose storage credentials or access tokens in committed example files.

## Existing solution integration pattern

Repository consumers commonly use:

```csharp
var config = ConfiguratorManager.Execute();
var componentConfig = config["component-name"];
Configuration.Load(componentConfig);
```

Examples include:

- `KirokuG2.Function.Service` reading `kiroku-service`.
- `KirokuG2.Function.Processor` reading `kiroku-processor`.
- `KirokuG2.Function.Portal` passing the full configuration to Vyudro.
- `Sensor.Function.Scanner` passing the full configuration to `SensorManager`.

When changing a section name or key, search all repository consumers before editing the provider document.

## Safe change procedure

1. Identify every consumer application and its expected section.
2. Determine whether it uses default, memory-only, or embedded mode.
3. Confirm whether the application relies on a local cache.
4. Confirm the service access document contains the matching application and token.
5. Preserve the `<app>.ini` naming convention.
6. Validate returned sections and keys in the consumer.
7. Test both successful retrieval and missing/invalid configuration behavior.
8. Keep Kiroku startup handling separate from configuration retrieval unless the existing application deliberately couples them.

## Confirmed limitations and risks

- `PYLON_CFG` parsing is positional and comma-based.
- Embedded mode is selected by a substring check rather than strict mode parsing.
- Default cache paths are hardcoded for Azure Functions on Windows.
- Cache writes use append mode.
- The service uses anonymous Function authorization and application-level query-string tokens.
- Blob Storage access errors are broadly caught and returned as null.
- Missing or malformed access documents can fail during service initialization.
- The client uses synchronous waits around HTTP operations.
- The repository does not provide a typed configuration schema or a migration system.

Treat changes to these behaviors as compatibility-sensitive.
