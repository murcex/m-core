# Vyudro Setup Standard

Use this document when adding Vyudro to a new Azure Function or ASP.NET application.

## 1. Add the client reference

For a project inside this repository:

```xml
<ProjectReference Include="$(MCoreRoot)Vyudro\vyudro-solution\Murcex.Vyudro.Module.Client\Murcex.Vyudro.Module.Client.csproj" />
```

The client project declares:

```text
PackageId: Murcex.Vyudro.Client
Version: 0.0.8
```

The client also references Kiroku, PlyQor, and Implements.DataTools.

## 2. Prepare the configuration

At minimum, provide:

```ini
[site]
pages=home

[page-manager]
type=function

[session-manager]
type=function

[home]
file=home.html
security=none
```

For local storage:

```ini
[page-manager]
type=local
directory=<page-root>

[session-manager]
type=local
directory=<session-root>
session-limit=15
manifest=manifest.txt
```

For PlyQor storage:

```ini
[page-manager]
type=plyqor
account=https://<plyqor>/api/Storage
page-container=<page-container>
page-token=<page-token>
session-container=<session-container>
session-token=<session-token>

[session-manager]
type=plyqor
account=https://<plyqor>/api/Storage
page-container=<page-container>
page-token=<page-token>
session-container=<session-container>
session-token=<session-token>
session-limit=15
manifest=manifest.txt
```

Do not commit real PlyQor tokens or access credentials.

## 3. Add page resources

Place templates where the selected adapter can load them:

```text
Resources\Templates\home.html
Resources\Templates\login.html
Resources\Images\...
```

Use replacement tokens in HTML:

```html
<h1>$$$site-title$$$</h1>
<div>$$$dynamic-content$$$</div>
```

Configure global or page-specific values for those tokens.

## 4. Initialize Vyudro

```csharp
using Murcex.Vyudro.Module.Client;

var manager = new VyudroManager();

manager.Initialize(
    config,
    pageData => new Dictionary<string, string>
    {
        ["$$$dynamic-content$$$"] = "Generated content"
    });
```

The callback may use `PageFuncData.Request`, `Elements`, `KLog`, and `Auxiliary`.

## 5. Expose the page endpoint

```csharp
[Function("Portal")]
public IActionResult Run(
    [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = null)]
    HttpRequest request)
{
    return manager.GeneratePage(request);
}
```

Request a page with:

```text
/api/Portal?page=home
```

For login:

```text
/api/Portal?page=login&access-user=<user>&access-token=<credential>
```

For token-protected pages:

```text
/api/Portal?page=dashboard&session-token=<session-token>
```

## 6. Configure authentication pages

Set a login page to:

```ini
security=login
```

Set a protected page to:

```ini
security=token
```

Set a logout page to:

```ini
security=logout
```

Set a public page to:

```ini
security=none
```

Login creates a GUID session token and makes it available to page functions as `Auxiliary["Token"]`. Logout invalidates the token in the configured session adapter.

## 7. Validate setup

Verify:

- The client reference resolves.
- Every configured page section exists and its template is available.
- The page list uses section names, not template filenames.
- Placeholder names match the configured or dynamic replacement keys.
- `WEBSITE_HOSTNAME` is rendered with the expected Development or production scheme.
- Public pages render without credentials.
- Invalid login credentials return the access error page.
- Login creates a usable session token.
- Token pages accept valid sessions and reject expired or revoked sessions.
- Logout revokes the session token.
- Missing pages and configured error pages render correctly.
- The selected storage adapter works after process restart when persistence is required.
