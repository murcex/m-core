# New Solution Setup Template

Use this template when creating a new C# solution in `m-core`. It describes
the repository's observed conventions for reusable modules, Azure Functions,
internal libraries, applications, audit projects, and tests.

This is a repository-specific template, not a generic .NET architecture.
Choose only the project types the new service actually needs.

## 1. Define the service identity

Replace these placeholders before creating projects:

```text
<Service>        PascalCase service/product name
<service>        lowercase path and configuration name where appropriate
<NamespaceRoot>  confirmed C# namespace root
<Purpose>        short project purpose
<Mode>           optional variant, such as Default, Memory, or Embedded
```

Examples from the repository:

```text
Configurator.Function.Audit.Default
KirokuG2.Function.Processor
PlyQor.Internal.Engine
Murcex.Vyudro.Module.Client
```

## 2. Select the solution shape

Start with the smallest shape that supports the service:

```text
<service>/
└── <service>-solution/
    ├── <Service>.sln
    ├── <Service>.Module.Client/       optional reusable module
    ├── <Service>.Internal.Engine/     optional core library
    ├── <Service>.Function.Service/    optional deployed HTTP/function service
    ├── <Service>.Function.<Purpose>/  optional deployed Function
    ├── <Service>.Application.<Purpose>/ optional executable
    ├── <Service>.Internal.<Purpose>/  optional supporting library
    └── <Service>.<TestTarget>.Test/   optional tests
```

Do not create every project type by default. A small reusable library may need
only a `Module.Client` project. A deployed service commonly needs a Function
project and an internal library. An executable utility may need an
`Application.Utility` project plus an internal engine and tests.

### Evidence for the project families

| Project family | Repository examples | Typical role |
| --- | --- | --- |
| `Module` | `Configurator.Module.Client`, `PlyQor.Module.Client`, `KirokuG2.Module.Client` | Reusable public API consumed by other projects |
| `Internal` | `PlyQor.Internal.Engine`, `Configurator.Internal.Storage`, `KirokuG2.Internal.Loader` | Core implementation behind an external project |
| `Function` | `KirokuG2.Function.Service`, `PlyQor.Function.Storage` | Azure Functions deployment boundary |
| `Application` | `Crane.Application.Utility`, `PlyQor.Application.Audit` | Executable or manual audit application |
| `Test` | `KirokuG2.Internal.Loader.Test`, `Murcex.Vyudro.Test.Client` | Automated or integration-oriented tests |
| `Audit` | `Configurator.Function.Audit.Default`, `Murcex.Vyudro.Function.Audit` | Manual/local functional verification |

The distinction is architectural rather than absolute. For example,
`Configurator.Function.Audit.Default` is a Function project used for audit,
while `PlyQor.Application.Audit` is a console executable.

## 3. Name projects consistently

The recurring project pattern is:

```text
<service>.<project-type>.<purpose>[.<mode>]
```

Use:

```text
<Service>.Module.Client
<Service>.Internal.Engine
<Service>.Function.Service
<Service>.Function.Audit.<Mode>
<Service>.Application.Utility
<Service>.Internal.Engine.Test
```

Use a mode suffix only when variants are real alternatives. Configurator's
three audit projects demonstrate this:

```text
Configurator.Function.Audit.Default
Configurator.Function.Audit.Memory
Configurator.Function.Audit.Embedded
```

### Test naming exception

The intended form is to keep the tested project identity visible:

```text
<Service>.Internal.Loader.Test
```

This is used by `KirokuG2.Internal.Loader.Test`. `Crane.Internal.Test` is a
known legacy exception; a new Crane test would more clearly be named
`Crane.Internal.Engine.Test`.

`Murcex.Vyudro.Test.Client` is another established form. It may later be
renamed to `Murcex.Vyudro.Module.Client.Test`, but that is not currently an
active repository rule.

## 4. Choose the namespace root deliberately

Namespaces generally follow the project identity and its folders:

```text
<NamespaceRoot>.<ProjectType>.<Purpose>.<Folder>
```

Observed examples:

```text
Murcex.Vyudro.Module.Client.Managers
KirokuG2.Internal.Loader.Components
KirokuG2.Service.Functions
Crane.Internal.Engine.Interface
Configurator.Storage.Internal
```

The repository does not consistently enforce one namespace root:

- Vyudro uses `Murcex.Vyudro...`.
- KirokuG2 uses `KirokuG2...`.
- Crane uses `Crane...`.
- Configurator uses several roots, including `Configurator...` and
  `ConfiguratorApp.Functions`.

The walkthrough references an intended `MR6` family prefix, but no `MR6`
occurrence was found in the C# source inspected for this template. Do not
invent an MR6 spelling or casing. Confirm the namespace root with the service
owner before creating the project, then use it consistently in every project.

Also verify the product spelling before creating files. The repository contains
both `Murcex` and a legacy `Mucex` spelling in Vyudro paths, including
`Mucex.Vyudro.Reference`; the reference project is not a convention to copy.

## 5. Create the project files

`Directory.Build.props` applies repository-wide defaults:

```text
TargetFramework: net10.0
MCoreRoot: repository root
PackageOutputPath: artifacts\packages
```

Do not duplicate these settings in every new project unless the project has a
confirmed exception.

### Reusable module

Use a class library and local project references:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <Version>0.1.0</Version>
    <PackageId>Murcex.Service.Purpose</PackageId>
    <Description>Service reusable Purpose module</Description>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="$(MCoreRoot)Dependency\dependency-solution\Dependency.Module.Client\Dependency.Module.Client.csproj" />
  </ItemGroup>
</Project>
```

Packaging metadata exists in projects such as
`Configurator.Module.Client\Configurator.Module.Client.csproj` and
`Murcex.Vyudro.Module.Client\Murcex.Vyudro.Module.Client.csproj`, but the
current repository direction is to consume shared code through
`ProjectReference`. Do not make NuGet restore the default integration path.

### Internal library

Use a class library. Keep public orchestration at the project boundary and
place implementation behind folders such as:

```text
Core\
Components\
Components\Internal\
Interface\
Models\
Managers\
Operations\
Resources\
```

Representative evidence:

- `Crane.Internal.Engine` separates `Components`, `Interface`, `Model`, and
  `Task`.
- `KirokuG2.Internal.Loader` separates `Components`, `Interface`, `Models`,
  and `Components\Internal`.
- `Murcex.Vyudro.Module.Client` separates `Core`, `Enum`, `Interface`,
  `Managers`, `Models`, `Operations`, and `StorageAdapters`.

### Azure Function

Use the isolated worker pattern already used by the repository:

```xml
<PropertyGroup>
  <AzureFunctionsVersion>v4</AzureFunctionsVersion>
  <OutputType>Exe</OutputType>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
</PropertyGroup>
```

Add only the worker extensions required by the trigger. HTTP Functions
commonly reference:

```xml
<PackageReference Include="Microsoft.Azure.Functions.Worker" Version="2.52.0" />
<PackageReference Include="Microsoft.Azure.Functions.Worker.Sdk" Version="2.1.0"
                  OutputItemType="Analyzer" PrivateAssets="all" />
<PackageReference Include="Microsoft.Azure.Functions.Worker.Extensions.Http" Version="3.3.0" />
<PackageReference Include="Microsoft.Azure.Functions.Worker.Extensions.Http.AspNetCore" Version="2.1.1" />
```

Add `Timer` only for timer-triggered Functions, as in
`PlyQor.Function.Storage\PlyQor.Function.Storage.csproj`.

Copy runtime files explicitly:

```xml
<None Update="host.json" CopyToOutputDirectory="PreserveNewest" />
<None Update="local.settings.json">
  <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  <CopyToPublishDirectory>Never</CopyToPublishDirectory>
</None>
```

Use `example.local.settings.json` where a safe local configuration example is
needed. Never commit real credentials.

### Executable application

Use `OutputType=Exe` and put the entry point in a small `Entry.cs` or
`Program.cs`. Construct collaborators explicitly when the application does not
use a framework container:

```csharp
ICraneLogger logger = new CraneLogger();
ICraneConsole console = new CraneConsole(new CraneRedactor());
ICraneFileManager fileManager = new CraneFileManager();
ICraneTaskManager taskManager = new CraneTaskManager();

var app = new CraneApplication(logger, console, fileManager, taskManager);
app.Execute(args);
```

This pattern is used by
`Crane\crane-solution\Crane.Application.Utility\Entry.cs`.

### Test project

Create a non-packable test project:

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
  <IsTestProject>true</IsTestProject>
  <ImplicitUsings>enable</ImplicitUsings>
  <Nullable>enable</Nullable>
</PropertyGroup>

<ItemGroup>
  <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.11.0" />
  <PackageReference Include="MSTest.TestAdapter" Version="4.5.2" />
  <PackageReference Include="MSTest.TestFramework" Version="4.5.2" />
  <ProjectReference Include="..\..\path\to\tested-project.csproj" />
</ItemGroup>
```

`Crane.Internal.Test` and `KirokuG2.Internal.Loader.Test` demonstrate this
shape. `Murcex.Vyudro.Test.Client` uses the `MSTest` meta-package and adds a
`Using` item for the test namespace; either pattern is established, but keep
one style within the new solution.

## 6. Organize source files

Use folders that describe responsibility rather than deployment:

```text
<Project>/
├── Core/             configuration and initialization
├── Components/       externally useful implementation components
├── Components/Internal/
├── Interface/        interfaces and abstractions
├── Models/           request, result, and domain models
├── Managers/         orchestration/state managers
├── Operations/       operation-specific workflows
├── StorageAdapters/  pluggable persistence implementations
├── Functions/        Azure Function entry points
├── Resources/        constants, templates, static files
└── Program.cs        or Entry.cs
```

These folders are optional. Use only those required by the project.

Configuration and initialization are commonly explicit:

```csharp
var config = ConfiguratorManager.Execute();
var serviceConfig = config["<service-section>"];
Configuration.Load(serviceConfig);
```

This pattern appears in
`KirokuG2.Function.Service\Program.cs`,
`PlyQor.Function.Storage\Program.cs`, and
`Sensor.Function.Scanner\Program.cs`.

The newer Vyudro composition path uses a manager and initializer:

```csharp
var manager = new VyudroManager();
manager.Initialize(config, dynamicPageFunction, storageAdapter);
```

Evidence: `Vyudro\vyudro-solution\Murcex.Vyudro.Module.Client\VyudroManager.cs`
and `Murcex.Vyudro.Internal.Audit\Core\Initializer.cs`.

## 7. Wire project references

Prefer a direct project reference to shared repository code:

```xml
<ProjectReference Include="$(MCoreRoot)Service\solution\Project\Project.csproj" />
```

Use a relative sibling reference when the dependency is in the same solution:

```xml
<ProjectReference Include="..\Dependency.Project\Dependency.Project.csproj" />
```

Remove the space in the illustrative path above; the repository's actual form
is, for example:

```xml
<ProjectReference Include="..\PlyQor.Internal.Engine\PlyQor.Internal.Engine.csproj" />
```

Observed dependency patterns:

- `Configurator.Function.Service` references
  `Configurator.Internal.Storage`, `Configurator.Module.Client`, and
  `KirokuG2.Module.Client`.
- `KirokuG2.Function.Processor` references Configurator, Kiroku loader
  components, and its own processor code.
- `PlyQor.Function.Storage` references Configurator and
  `PlyQor.Internal.Engine`.
- `Murcex.Vyudro.Function.Audit` references Configurator and
  `Murcex.Vyudro.Internal.Audit`.
- `Murcex.Vyudro.Module.Client` references shared Implements, Kiroku, and
  PlyQor modules.

Keep dependency direction outward:

```text
Function/Application -> Internal/Module -> lower-level shared modules
```

Avoid making an internal library depend on its external Function project.

## 8. Build the entry point and execution path

### Modern isolated Function style

Newer projects use `FunctionsApplication.CreateBuilder`:

```csharp
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var config = ConfiguratorManager.Execute();
serviceManager.Initialize(config);

builder.Build().Run();
```

Evidence: `Vyudro\vyudro-solution\Murcex.Vyudro.Function.Audit\Program.cs`
and `KirokuG2\kirokug2-solution\KirokuG2.Function.Service\Program.cs`.

### Existing worker-host style

Older or other repository projects use:

```csharp
new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .Build()
    .Run();
```

Evidence: `KirokuG2.Function.Processor\Program.cs`,
`PlyQor.Function.Storage\Program.cs`, and
`Sensor.Function.Scanner\Program.cs`.

Prefer the newer builder for a new Function unless the solution's existing
projects require the older host pattern. Do not mix styles within one
solution without a reason.

### Function entry points

Keep trigger methods thin. They should read the trigger input, call a manager
or engine, and return the result:

```csharp
[Function("<Service>-<Purpose>")]
public async Task<IActionResult> Run(
    [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = null)]
    HttpRequest request)
{
    var input = await new StreamReader(request.Body).ReadToEndAsync();
    var result = serviceManager.Execute(input);
    return new OkObjectResult(result);
}
```

Evidence: `PlyQor.Function.Storage\Functions\StorageFunc.cs` and
`Configurator.Function.Service\Functions\ConfiguratorFunc.cs`.

Use the actual authorization level, trigger type, and response contract
required by the service. Many repository Functions use anonymous triggers and
perform application-level validation, but that is not automatically suitable
for a new service.

## 9. Add audit and functional verification

Use an audit project when the solution needs a deployed/local smoke test,
manual exercise, or recurring functional check. Audit is not a synonym for a
unit-test project.

Examples:

- `Configurator.Function.Audit.Default`,
  `Configurator.Function.Audit.Memory`, and
  `Configurator.Function.Audit.Embedded` validate distinct configuration modes.
- `PlyQor.Function.Injektr` runs a timer-driven CRUD exercise.
- `Murcex.Vyudro.Function.Audit` exposes a test portal.
- `PlyQor.Application.Audit` runs console test suites.

Keep audit setup separate from production startup where possible. Use safe
example settings and generated/test data. Do not embed production credentials
in audit files.

## 10. Add automated tests

Place tests near the project they verify and name the test project after the
tested component:

```text
<Service>.Internal.<Component>.Test
```

Typical internal test structure:

```text
<Service>.Internal.<Component>.Test/
├── Core/
├── Mock/
├── Models/
├── Tests/
│   ├── <Component>/
│   └── <Integration>/
└── Config.ini or test resources
```

Evidence: `Crane\crane-solution\Crane.Internal.Test` and
`KirokuG2\kirokug2-solution\KirokuG2.Internal.Loader.Test`.

Use mocks or test adapters at boundaries. Vyudro's
`Murcex.Vyudro.Test.Client\Components\TestStorageAdapter.cs` demonstrates
testing a reusable client with an in-memory `IStorageAdapter`.

## 11. Add configuration and resources

Use the repository's configuration parser when the new service consumes the
INI-like nested dictionary format:

```csharp
using Implements.Configuration;

using var utility = new ConfigurationUtility();
var config = utility.Deserialize(File.ReadAllLines("Config.ini").ToList());
```

Evidence: `Implements\implements-solution\Implements.Module.Configuration\
ConfigurationUtility.cs` and
`PlyQor\plyqor-solution\PlyQor.Application.Audit\Core\Initializer.cs`.

Copy required runtime resources explicitly in the project file. Existing
examples include:

- `Config.ini` and `host.json` in KirokuG2, PlyQor, and Sensor Functions.
- `Resources\**\*.*` in `Murcex.Vyudro.Function.Audit`.
- Test pages and manifests in `Murcex.Vyudro.Test.Client`.

Keep secrets in environment variables or deployment configuration. Example
settings must use placeholders.

## 12. New solution checklist

### Naming

- [ ] The service name and casing are confirmed.
- [ ] The project follows
      `<service>.<project-type>.<purpose>[.<mode>]`.
- [ ] Test naming uses the tested project identity.
- [ ] Any legacy exception is documented rather than copied.
- [ ] The namespace root is confirmed; use `Murcex` when that is the
    service or product family prefix.

### Project selection

- [ ] Only required project types were created.
- [ ] A reusable public API is in a `Module` project when one is needed.
- [ ] Core implementation is in an `Internal` project when one is needed.
- [ ] Deployment boundaries are in `Function` projects.
- [ ] Executables are in `Application` projects.
- [ ] Audit and automated tests have distinct purposes.

### Project files

- [ ] The solution is added to the intended repository solution structure.
- [ ] `Directory.Build.props` supplies the target framework and root path.
- [ ] Shared code uses `ProjectReference` by default.
- [ ] Package references are limited to external/runtime dependencies.
- [ ] Azure Functions projects copy the required host/settings/resources.
- [ ] Test projects are non-packable and reference the tested project.

### Code organization

- [ ] Entry points are thin and delegate to managers/engines.
- [ ] Interfaces are introduced at external boundaries that need substitution.
- [ ] Configuration and initialization are explicit and testable.
- [ ] Core logic is not embedded in Function trigger methods.
- [ ] Namespaces match the confirmed project and folder structure.

### Validation

- [ ] The solution builds with the repository target framework.
- [ ] Unit tests pass.
- [ ] Audit/manual verification covers the main execution path.
- [ ] Runtime resources are present in build output.
- [ ] Configuration examples contain no real secrets.
- [ ] Project references form the intended dependency direction.
- [ ] Any uncertainty or departure from repository conventions is documented.

## Exceptions, assumptions, and open questions

- **MR6/Murcex wording:** The earlier `MR6` reference appears to have been a
  dictation misunderstanding of `Murcex`. Current code commonly uses `Murcex`
  as the product-family prefix, including the Vyudro projects. Confirm the
  service owner's intended prefix when starting a new solution.
- **Product prefix spelling:** Most current code uses `Murcex`, while legacy
  paths include `Mucex`. Use the spelling established by the service owner and
  do not copy `Mucex.Vyudro.Reference`.
- **Function hosting style:** Both `FunctionsApplication.CreateBuilder` and
  `HostBuilder.ConfigureFunctionsWorkerDefaults` are present. Prefer the
  modern builder for new work, but confirm compatibility with the target
  solution.
- **Dependency injection:** The repository often constructs managers and
  providers explicitly rather than registering them in a standard DI container.
  Use explicit composition unless the new service has a clear DI requirement.
- **Package metadata:** Several modules retain NuGet metadata, but repository
  consumers use local project references. Confirm whether packaging is needed
  before adding package publishing behavior.
- **Audit naming:** `audit` identifies verification tooling and deployment
  examples, not necessarily production code. Confirm whether an audit project
  should be a Function or console application.
- **Reference projects:** `Mucex.Vyudro.Reference` exists in the solution but
  is not treated as a recommended project type.
