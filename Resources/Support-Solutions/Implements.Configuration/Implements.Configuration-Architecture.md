# Implements.Configuration Architecture

## Scope

`Implements.Configuration` is a small reusable .NET library for converting an INI-like configuration document into a nested dictionary and serializing that dictionary back to text.

The package project is:

```text
Implements/implements-solution/Implements.Module.Configuration
```

Its package metadata declares:

```text
PackageId: Murcex.Implements.Configuration
Description: Configuration Serialize and Deserialize Utility
Version: 1.0.1
```

It is a local parsing utility, not a configuration service, secret store, or environment-variable provider.

## Runtime model

The public entry point is `Implements.Configuration.ConfigurationUtility`.

```text
Text or lines
    |
    v
ConfigurationUtility.Deserialize
    |
    v
Dictionary<string, Dictionary<string, string>>
    |
    v
ConfigurationUtility.Serialize
    |
    v
INI-like text
```

The returned structure is:

```csharp
Dictionary<string, Dictionary<string, string>>
```

The outer dictionary represents section names. Each inner dictionary represents key/value pairs within a section.

## Supported document shape

The parser recognizes:

- Section headers such as `[database]`.
- Key/value lines such as `server=localhost`.
- Semicolon comments such as `; comment`.
- Quoted values, with quotes removed during parsing.
- Blank lines, which are ignored.

Example:

```ini
; application settings
[application]
name=example
retention=30
storage="account;key"
```

The parser splits a key/value line at the first `=` encountered. The value parser removes quote characters from the value. The serializer adds quotes when a value contains `;`.

## Public API

`ConfigurationUtility` exposes:

```csharp
Dictionary<string, Dictionary<string, string>> Deserialize(string input)
Dictionary<string, Dictionary<string, string>> Deserialize(List<string> input)
string Serialize(Dictionary<string, Dictionary<string, string>> input)
void Dispose()
```

The implementation creates an internal `Deserializer` and `Serializer` for each utility instance.

## Confirmed behavior

- `Deserialize(string)` rejects null, empty, or whitespace-only input.
- `Deserialize(List<string>)` passes the supplied lines to the parser.
- `Serialize` rejects an empty outer dictionary.
- Duplicate keys in the same section are added to a `Dictionary` and therefore can throw.
- Duplicate section names are also added to a `Dictionary` and can throw.
- Parsing errors are wrapped as `Deserializer Exception [Deserializer].[Execute()]: Rule Engine Error: ...`.
- Serialization emits section headers, key/value lines, and blank lines between sections.
- The utility implements `IDisposable`, although its internal objects do not currently hold unmanaged resources.

## Related repository usage

The library is consumed by:

- `Configurator.Module.Client`
- `Configurator.Internal.Storage`
- `PlyQor.Application.Audit`
- `Crane.Internal.Engine`
- `Crane.Internal.Test`
- `Implements.Application.Audit`

It is also part of the shared `Implements` solution and is a dependency for several higher-level support systems.
