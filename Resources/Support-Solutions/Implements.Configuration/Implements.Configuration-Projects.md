# Implements.Configuration Project Inventory

## Solution

The solution file is:

```text
Implements/implements-solution/Implements.sln
```

It contains six projects.

## `Implements.Module.Configuration`

**Type:** Reusable library and package.

**Purpose:** Serializes and deserializes INI-like configuration documents.

**Important components:**

- `ConfigurationUtility` — public disposable facade.
- `Implements.Configuration.Internal.Deserializer` — line-based parser.
- `Implements.Configuration.Internal.Serializer` — nested-dictionary formatter.

**Dependencies:** No explicit package or project references. The repository-wide `Directory.Build.props` supplies the target framework.

**Package metadata:**

- Package ID: `Murcex.Implements.Configuration`
- Version: `1.0.1`

## `Implements.Application.Audit`

**Type:** Console audit application.

**Purpose:** Exercises the utility modules, including configuration parsing and serialization.

**Configuration evidence:**

- `Audits/ConfigurationAudit.cs` reads `MyConfigFileV2.ini`, deserializes it, prints the resulting sections and values, and serializes the dictionary again.
- `MyConfigFile.ini` and `MyConfigFileV2.ini` provide syntax examples.

**Dependencies:** References the Converter, Deserializer, Encryption, and Configuration modules.

## `Implements.Module.Converter`

**Type:** Reusable utility library.

**Purpose:** Provides conversion helpers in `Implements.Utility.Conversion`, including string-to-int, string-to-bool, and assembly-version lookup.

**Dependencies:** No explicit package references.

## `Implements.Module.Deserializer`

**Type:** Reusable utility library.

**Purpose:** Provides an older or separate file-oriented configuration deserializer in `Implements.Deserializer.Deserializer`.

**Important components:**

- Reads a file path, defaulting to `Config.ini`.
- Stores sections as lists of `KeyValuePair<string, string>`.
- Provides `GetCollection`, `GetTag`, `GetValue`, and `GetValues`.
- Can emit operation and validation messages through `Implements.Log.Log`.

This is distinct from `Implements.Configuration.ConfigurationUtility`, which returns nested dictionaries and is the API used by Configurator.

**Dependencies:** References `Implements.Module.Logger`.

## `Implements.Module.Encryption`

**Type:** Reusable utility library.

**Purpose:** Encrypts and decrypts lists of strings using AES.

**Important components:**

- `Encryption(string key, string iv)`.
- `Encrypt(List<string>)`.
- `Decrypt(List<string>)`.

The constructor requires a 16-character IV. Encryption derives a 256-bit key from the supplied key using SHA-256 and returns Base64 strings.

**Dependencies:** Uses framework cryptography APIs and has no explicit project references.

## `Implements.Module.Logger`

**Type:** Reusable utility library.

**Purpose:** Provides a static file/console logger used by the older file-oriented deserializer.

**Important components:**

- `Log.Initialize`.
- `Log.Info`.
- `Log.Error`.
- `Log.Status`.
- `Log.GenerateConfig`.
- `LogConfiguration`.

The default logger writes to the current directory and console, using comma-delimited timestamped lines.

**Dependencies:** No explicit package or project references.

## Relationship to other support solutions

`Implements.Module.Configuration` is a foundational utility rather than a standalone service. It is used by:

- `Configurator` to parse configuration retrieved from its service.
- `Crane` to parse local task and application configuration.
- `PlyQor` audit tooling to initialize the storage engine.

The broader `Implements` solution also contains adjacent utility modules, but those should not be assumed to be required when consuming `Implements.Configuration`.
