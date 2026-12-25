# Vyudro Project Inventory

The solution is:

```text
Vyudro/vyudro-solution/Murcex.Vyudro.sln
```

## `Murcex.Vyudro.Module.Client`

**Type:** Reusable library and package.

**Package metadata:**

- Package ID: `Murcex.Vyudro.Client`
- Version: `0.0.8`
- Description: Vyudro Web Client

**Responsibilities:**

- `VyudroManager` — initialization and page generation.
- `Initializer` — configuration assembly and page cache creation.
- `PageManager` — page-template storage selection.
- `SessionManager` — access-user validation and session-token lifecycle.
- `Page` — HTML template, security mode, state, and replacement behavior.
- `ResourceManager` — loads deployed resources and optionally converts images to Base64.
- Authentication, page retrieval, and error-page operations.
- Built-in and custom storage adapters.

**Dependencies:**

- `Murcex.Implements.DataTools`.
- `KirokuG2.Module.Client`.
- `PlyQor.Module.Client`.
- `Microsoft.AspNetCore.Mvc.Core`.

## `Murcex.Vyudro.Internal.Audit`

Internal audit composition layer. It initializes a `VyudroManager` with audit page functions and exposes it to the Function project.

## `Murcex.Vyudro.Function.Audit`

Azure Functions isolated-worker HTTP application. It loads configuration through Configurator, initializes the audit portal, configures Kiroku, and exposes:

```text
GET/POST /api/Portal?page=<page-name>
```

## `Murcex.Vyudro.Test.Client`

MSTest project covering:

- Public and token-free pages.
- Global, static, and dynamic replacements.
- Login, session-token, and logout flows.
- Missing pages and custom error pages.
- Custom storage adapters.

## `Mucex.Vyudro.Reference`

Reference project included in the repository solution. Its project file contains the reference package/project metadata but no implementation source files.

## Related resources

The audit Function contains:

- HTML templates under `Resources\Templates`.
- Images under `Resources\Images`.
- `dev-vyudro-portal-audit.ini` as a representative Vyudro configuration.

The test project contains local HTML pages and a session manifest for adapter tests.
