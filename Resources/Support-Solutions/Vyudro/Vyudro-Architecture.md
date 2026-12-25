# Vyudro Architecture

## Scope

Vyudro is a configurable HTML page-generation client for Azure Functions and other ASP.NET applications. It loads page metadata and HTML templates from a pluggable storage adapter, applies static and dynamic elements, and supports public, login, session-token, and logout page flows.

The solution is:

```text
Vyudro/vyudro-solution/Murcex.Vyudro.sln
```

## High-level flow

```text
Configurator
    |
    v
VyudroManager.Initialize()
    |
    +--> PageManager ----> page storage adapter
    +--> SessionManager -> session/access storage adapter
    +--> static elements and function-host metadata
    +--> configured error pages
    v
Page cache
    |
    v
VyudroManager.GeneratePage(HttpRequest)
    |
    +--> locate page by ?page=
    +--> select security mode
    +--> validate access/session token when required
    +--> apply dynamic and static replacements
    v
HTML ContentResult
```

## Initialization

`Initializer.Execute` consumes a nested configuration dictionary and creates:

- A `PageManager` for page templates.
- A `SessionManager` for access users and session tokens.
- Global static elements.
- The `WEBSITE_HOSTNAME` element, using `http://` in Development and `https://` otherwise.
- Optional embedded images as Base64 data URLs.
- Custom error-page mappings.
- A cache of configured pages.

The first configured page receives the supplied dynamic page function. Each configured page is loaded from its storage adapter and marked online.

## Page generation

`VyudroManager.GeneratePage`:

1. Creates a tracking identifier.
2. Reads the `page` query parameter.
3. Finds the page in the cache.
4. Routes by `PageSecurityType`.
5. Generates HTML by applying dynamic replacements and static elements.
6. Returns a `ContentResult` with `text/html` and status 200.

Supported page security modes:

```text
none, login, token, logout
```

Unrecognized or missing security values default to token-protected pages.

## Authentication and sessions

Login pages require:

```text
?access-user=<user>&access-token=<credential>
```

When access is valid, Vyudro creates a GUID session token and stores its expiration timestamp through the session adapter.

Token pages require:

```text
?session-token=<session-token>
```

Logout pages validate and delete the session token. Session tokens are cached in memory and can also be reloaded from the adapter when not present in the cache.

The default session lifetime is 15 minutes and can be configured with `session-limit`.

## Storage abstraction

`IStorageAdapter` supports:

- Loading page contents.
- Loading user access manifests.
- Inserting, reading, and deleting session tokens.

Built-in adapters:

- `PlyQorAdapter` — stores pages, manifests, and session tokens in PlyQor.
- `LocalAdapter` — reads files and session-token files from a local directory.
- `FunctionAdapter` — loads templates from deployed `Resources\Templates` and keeps sessions in memory.
- `WebAdapter` — placeholder; remote operations are not implemented.
- Custom adapter — supplied through `VyudroManager.Initialize`.

## Dynamic and static content

Static elements are configured globally and can be applied to all pages or only to named page elements. Dynamic elements are supplied by a callback:

```csharp
Func<PageFuncData, Dictionary<string, string>>
```

The callback receives the request, global elements, Kiroku logger, and auxiliary values such as tracking ID, page name, and session token.

## Error handling

Errors are selected by `ErrorType`:

- Not found / 404.
- Access / 403.
- Invalid parameter / 400.
- Exception / 500.

Custom error page names can be configured in the `error-pages` section. When no custom page is available, Vyudro generates a default error page.

## Observability

Vyudro accepts an optional `IKLog` for page-generation and authentication traces. The Azure Function audit application creates a scoped Kiroku logger for each request.
