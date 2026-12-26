# Implements.Configuration Integration Guidance

Use this document when assessing or changing an existing solution that uses `Implements.Configuration`.

## Identify the correct API

There are two configuration-related implementations in the repository:

1. `Implements.Configuration.ConfigurationUtility`
   - Returns `Dictionary<string, Dictionary<string, string>>`.
   - Used by Configurator, Crane, and PlyQor audit code.
2. `Implements.Deserializer.Deserializer`
   - Reads a file and returns sections as lists of key/value pairs.
   - Supports the older `Implements.Log` integration.

Do not replace one with the other without checking the consuming code's expected data shape.

## Discover existing usage

Search the target solution for:

```text
using Implements.Configuration;
ConfigurationUtility
Deserialize(
Serialize(
using Implements.Deserializer;
using Implements.Log;
```

Then inspect:

- Which project references the configuration module.
- Whether the caller reads a file, receives lines from a service, or receives a string.
- Which section names are expected.
- Whether callers assume values are present or nullable.
- Whether configuration is cached, reloaded, or transformed after parsing.
- Whether the older deserializer's logging behavior is required.

## Standard dictionary-based usage

For the current Configurator-style API:

```csharp
using Implements.Configuration;

var lines = File.ReadAllLines("Config.ini").ToList();

using (var utility = new ConfigurationUtility())
{
    var config = utility.Deserialize(lines);

    if (config.TryGetValue("application", out var application) &&
        application.TryGetValue("name", out var name))
    {
        // Use name
    }
}
```

For an in-memory document:

```csharp
using (var utility = new ConfigurationUtility())
{
    var config = utility.Deserialize(rawConfiguration);
}
```

To serialize:

```csharp
using (var utility = new ConfigurationUtility())
{
    var output = utility.Serialize(config);
}
```

## Configuration document rules

When changing an existing document or producer:

- Use section headers in square brackets.
- Use one key/value pair per line.
- Use `;` for comments.
- Avoid duplicate keys in a section.
- Avoid duplicate section names.
- Treat values containing `;` carefully because the serializer quotes them.
- Preserve section and key names expected by consumers.
- Do not assume the parser validates required keys or value types.

The parser does not provide a schema, typed conversion, required-key validation, or environment-variable expansion.

## Consumer responsibilities

The caller is responsible for:

- Locating or obtaining the document.
- Handling file or service access failures.
- Checking whether expected sections exist.
- Checking whether expected keys exist.
- Converting strings to application-specific types.
- Applying defaults where the application requires them.
- Protecting secrets and sensitive configuration values.

`ConfigurationUtility` only converts between text and nested dictionaries.

## Existing integration patterns

### Configurator

`ConfiguratorManager` obtains configuration through local storage, a Configurator service, memory-only mode, or embedded JSON. It converts returned lines with `ConfigurationUtility.Deserialize` before returning the nested dictionary to callers.

### Crane

`CraneFileManager` reads local `Config.ini` and task files, then deserializes them into nested dictionaries for task and application configuration.

### PlyQor audit

`PlyQor.Application.Audit` reads a local `Config.ini`, deserializes it, and passes the result into the PlyQor engine configuration.

## Safe change procedure

Before changing configuration parsing or serialization:

1. Identify all consumers of the affected section and keys.
2. Check whether duplicate keys or duplicate sections exist in real files.
3. Confirm whether the caller expects a dictionary or key/value lists.
4. Add or update focused examples before changing syntax.
5. Preserve existing section names and key names unless migration is intentional.
6. Verify both deserialization and serialization behavior.
7. Run the relevant audit, test, or consuming project.

## Confirmed limitations and risks

- The parser is permissive in some cases and does not validate a schema.
- Duplicate dictionary entries can throw.
- The serializer only adds quotes for values containing semicolons.
- Quote handling is simple and removes quote characters from parsed values.
- The parser's behavior for malformed lines should be treated as implementation-specific, not as a stable validation contract.
- `ConfigurationUtility` is disposable but currently does not release external resources.
- The older `Implements.Deserializer` has different output types and lifecycle behavior.

If a proposed change requires typed configuration, schema validation, source merging, interpolation, or robust escaping, treat that as a new capability requiring an explicit design decision.
