# Implements.Configuration Setup Standard

Use this document when adding `Implements.Configuration` to a new C# project in this repository.

## 1. Add the project reference

For a project inside this repository, add:

```xml
<ProjectReference Include="$(MCoreRoot)Implements\implements-solution\Implements.Module.Configuration\Implements.Module.Configuration.csproj" />
```

The repository-wide `Directory.Build.props` defines `MCoreRoot` and the target framework.

The package project declares:

```text
PackageId: Murcex.Implements.Configuration
Version: 1.0.1
```

The repository does not document an external package feed. Prefer the project reference unless a package source and version have been explicitly provided.

## 2. Import the namespace

```csharp
using Implements.Configuration;
```

## 3. Deserialize a file

```csharp
using Implements.Configuration;

var lines = File.ReadAllLines("Config.ini").ToList();

using (var utility = new ConfigurationUtility())
{
    var config = utility.Deserialize(lines);

    if (config.TryGetValue("application", out var application) &&
        application.TryGetValue("name", out var name))
    {
        Console.WriteLine(name);
    }
}
```

## 4. Deserialize a string

```csharp
using (var utility = new ConfigurationUtility())
{
    var config = utility.Deserialize(
        """
        [application]
        name=example
        retention=30
        """);
}
```

## 5. Serialize a configuration dictionary

```csharp
using Implements.Configuration;

var config = new Dictionary<string, Dictionary<string, string>>
{
    ["application"] = new Dictionary<string, string>
    {
        ["name"] = "example",
        ["retention"] = "30"
    }
};

using (var utility = new ConfigurationUtility())
{
    var text = utility.Serialize(config);
    File.WriteAllText("Config.ini", text);
}
```

## 6. Supported document format

Use this format:

```ini
; comments begin with a semicolon
[application]
name=example
retention=30
storage="account;key"
```

Rules supported by the current implementation:

- Sections use `[section-name]`.
- Entries use `key=value`.
- Comments begin with `;`.
- Blank lines are ignored.
- Values containing `;` can be quoted.

Avoid duplicate keys and duplicate section names because the implementation stores both in dictionaries.

## 7. Validate required values in the consuming application

The library does not provide typed values or required-key validation. Validate and convert values in the consuming project:

```csharp
using Implements.Configuration;

using var utility = new ConfigurationUtility();
var config = utility.Deserialize(lines);

if (!config.TryGetValue("database", out var database))
{
    throw new InvalidOperationException("Missing [database] section.");
}

if (!database.TryGetValue("retention", out var rawRetention) ||
    !int.TryParse(rawRetention, out var retention))
{
    throw new InvalidOperationException(
        "Missing or invalid database.retention value.");
}
```

## 8. Choose the correct implementation

Use `ConfigurationUtility` when the consuming code expects:

```csharp
Dictionary<string, Dictionary<string, string>>
```

Do not substitute `Implements.Deserializer.Deserializer` without checking the caller. That older API reads a file and returns:

```csharp
Dictionary<string, List<KeyValuePair<string, string>>>
```

It also supports optional logging through `Implements.Log`.

## 9. Verification checklist

Before completing setup:

- The project reference resolves.
- The consuming project imports `Implements.Configuration`.
- A representative configuration file deserializes successfully.
- Required sections and keys are validated by the consumer.
- Values containing semicolons round-trip as expected.
- Duplicate keys and sections are not introduced.
- Serialization output is accepted by the next consumer.
- Existing Configurator, Crane, or PlyQor configuration behavior is preserved if the project participates in those systems.
