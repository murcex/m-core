# Vyudro Integration Guidance

Use this document when changing an existing Vyudro site or adding a new page flow.

## Discover existing usage

Search for:

```text
VyudroManager
GeneratePage
PageFuncData
IStorageAdapter
page-manager
session-manager
error-pages
```

Inspect:

- The Configurator section passed to `VyudroManager.Initialize`.
- The configured page list and each page's `file`, `name`, and `security`.
- The selected page and session storage adapters.
- The dynamic page-function callback.
- Global and page-specific replacement tokens.
- Custom error-page mappings.
- Kiroku logger setup around page generation.

## Standard integration

```csharp
var manager = new VyudroManager();

manager.Initialize(
    configuration,
    dynamicPageFunction,
    optionalStorageAdapter);

var result = manager.GeneratePage(request, klog);
```

The Function endpoint should return the `ContentResult` produced by `GeneratePage`.

## Configuration shape

### Site

```ini
[site]
pages=home,login,dashboard
images=function
```

`pages` is a comma-separated list of configuration section names. `images=function` causes images from `Resources\Images` to be loaded as Base64 data URLs.

### Page manager

PlyQor:

```ini
[page-manager]
type=plyqor
account=https://<plyqor>/api/Storage
page-container=<container>
page-token=<token>
session-container=<container>
session-token=<token>
```

Local:

```ini
[page-manager]
type=local
directory=<template-directory>
```

Function:

```ini
[page-manager]
type=function
```

### Session manager

The session manager supports the same storage families. It also accepts:

```ini
[session-manager]
session-limit=15
manifest=manifest.txt
```

For `function` storage, entries other than `type` are interpreted as user-to-token mappings. For local and PlyQor storage, `manifest` is loaded through the adapter.

### Pages

```ini
[home]
name=home
file=home.html
security=none
elements=$$$global$$$,$$$dynamic$$$
```

Supported security values are `none`, `login`, `token`, and `logout`. Missing or invalid values default to `token`.

### Global elements

```ini
[elements]
$$$global$$$=replacement value
```

If a page has no `elements` list, all global elements are applied. Otherwise only the listed elements are applied.

### Error pages

```ini
[error-pages]
404=error-not-found
403=error-access
400=error-invalid-parameter
500=error-exception
```

## Dynamic page functions

The callback receives `PageFuncData`:

- `Request`.
- `Elements`.
- `KLog`.
- `Auxiliary`.

Return a dictionary mapping placeholder strings to generated values. The callback is attached to the first configured page during initialization, and the generated replacements are applied when that page is rendered.

## Storage adapter selection

Prefer `PlyQorAdapter` for shared/deployed pages and sessions, `LocalAdapter` for local development, `FunctionAdapter` for resources deployed with the Function, and a custom adapter when an application already has a storage abstraction.

`WebAdapter` is not a usable remote implementation; its page and token methods currently return not implemented responses.

## Safe change procedure

1. Identify all page names and their security modes.
2. Preserve placeholder names used by templates and dynamic callbacks.
3. Confirm page and session adapters provide every `IStorageAdapter` operation.
4. Test login, token access, logout, expiration, and invalid credentials.
5. Test missing pages and each configured custom error page.
6. Confirm `WEBSITE_HOSTNAME` and image behavior in Development versus production.
7. Preserve Kiroku tracking IDs and request-scoped logging.

## Confirmed limitations and risks

- Page contents are assembled through string replacement, not an HTML-aware templating engine.
- The dynamic callback is assigned to the first configured page rather than independently per page.
- `WebAdapter` is a stub and should not be selected for production remote storage.
- Session tokens are cached in process memory; a restart depends on storage-backed lookup.
- Access users and tokens are compared as exact strings.
- The Function audit endpoint uses anonymous Azure Function authorization; page security is handled by Vyudro.
- The default page security is token-protected when configuration is missing or invalid.
- Local and Function adapters have different persistence behavior.
