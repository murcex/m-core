# Reusable Support-Solution Documentation Prompt

Copy and adapt the prompt below when documenting another reusable package, module, service, or support solution in this repository.

Replace:

- `<SOLUTION_NAME>` with the solution or platform name.
- `<SOLUTION_ROOT>` with its repository path.
- `<PURPOSE>` with a short description of what it provides.

---

## Prompt

Review the `<SOLUTION_NAME>` solution under `<SOLUTION_ROOT>`.

`<SOLUTION_NAME>` is expected to provide `<PURPOSE>`. Investigate the actual source code, project files, configuration, dependencies, tests, examples, database/scripts, and existing documentation. Do not infer APIs, configuration keys, deployment requirements, or behavior that is not supported by repository evidence.

The goal is to create accurate documentation that an AI coding agent can use when:

1. Understanding an existing solution that already uses `<SOLUTION_NAME>`.
2. Adding `<SOLUTION_NAME>` to a new C# solution.
3. Safely changing existing usage without breaking established behavior.

Do not modify source code, project files, configuration, tests, or deployment assets. Create or update only Markdown files in the repository-root `Resources` folder.

Create these files:

```text
Resources/<SOLUTION_NAME>-Architecture.md
Resources/<SOLUTION_NAME>-Projects.md
Resources/<SOLUTION_NAME>-Integration.md
Resources/<SOLUTION_NAME>-Setup.md
```

Use the following scope for each document.

### 1. `<SOLUTION_NAME>-Architecture.md`

Document the solution’s architecture and runtime behavior:

- Concise overview and purpose.
- Major components and how they communicate.
- Application, library, service, storage, database, portal, worker, and tooling roles.
- Main data, request, configuration, and failure flows.
- Public entry points and APIs.
- Authentication, authorization, tokens, and secrets where confirmed.
- External systems and infrastructure dependencies.
- Configuration sources and lifecycle.
- Operational jobs such as retention, cleanup, processing, or synchronization.
- Confirmed behavior versus inference or uncertainty.

Use diagrams or flow tables when they improve clarity.

### 2. `<SOLUTION_NAME>-Projects.md`

List every project in the relevant solution file and classify each as:

- Application.
- Library or package.
- Internal implementation.
- Function or service.
- Test.
- Sample or audit.
- Tooling.
- Database or deployment support.

For each project, document:

- Purpose.
- Main responsibilities.
- Important public and internal components.
- Project references.
- External package references and versions.
- Configuration or runtime assets.
- Tests or examples associated with it.

Also document related projects outside the main solution when they are required to understand or consume the platform.

### 3. `<SOLUTION_NAME>-Integration.md`

Document how an AI coding agent should assess and change an existing solution that uses `<SOLUTION_NAME>`:

- How to discover current usage.
- Startup and initialization patterns.
- Configuration and secret-loading patterns.
- Existing public APIs and supported usage patterns.
- Recommended application boundaries.
- Error handling and failure behavior.
- Data flow and persistence expectations.
- Compatibility constraints and version assumptions.
- Tests that demonstrate correct usage.
- Migration or refactoring considerations.
- Security, retention, durability, and operational concerns.
- Known limitations, inconsistencies, and unresolved questions.

Explicitly instruct the agent to preserve existing behavior unless a requested change requires otherwise. Require the agent to inspect current usage before changing initialization, configuration, lifecycle, or data flow.

### 4. `<SOLUTION_NAME>-Setup.md`

Create a focused, actionable standard for adding `<SOLUTION_NAME>` to a net-new C# solution:

- Required project or package references.
- Exact repository project-reference paths when applicable.
- Required namespaces.
- Required target framework or shared build settings.
- Required environment variables and configuration keys.
- Startup initialization.
- Minimal working example.
- Standard usage pattern.
- Dependency injection or static setup requirements.
- How to pass context through nested operations.
- Error and startup-failure handling.
- Testing and verification steps.
- What not to invent when package feeds, versions, deployment, or APIs are undocumented.

Keep this document focused on normal consumer setup. Refer to the architecture and integration documents instead of duplicating the full platform implementation.

## Investigation requirements

Before writing the documents:

1. Locate all relevant solution files.
2. Inventory all projects and project references.
3. Read every relevant project file.
4. Identify public APIs and configuration entry points.
5. Trace the main runtime and data flows end to end.
6. Inspect tests and audit/sample projects as usage evidence.
7. Inspect related database, deployment, and infrastructure assets.
8. Search the full repository for consuming applications and existing usage.
9. Identify dependencies on other support solutions.
10. Check the working tree before and after the documentation change.

Use repository paths in the documents. Distinguish confirmed behavior from inference with explicit wording such as:

- **Confirmed:** directly demonstrated by source, configuration, project metadata, or tests.
- **Inference:** a reasonable interpretation that should be verified.
- **Unknown:** not established by the repository.

## Documentation quality requirements

- Do not invent APIs, package names, versions, configuration keys, URLs, deployment steps, or security guarantees.
- Prefer exact code and configuration examples taken from the repository.
- Preserve existing terminology and naming, including unusual names where they are part of the actual API.
- Record important limitations and mismatches instead of hiding them.
- Avoid documenting unrelated domain applications as platform capabilities.
- Keep the four documents complementary and avoid unnecessary duplication.
- Do not change non-Markdown files.

At the end, report:

- The Markdown files created or updated.
- The main source paths used as evidence.
- Any tests or non-mutating validation performed.
- Important unanswered questions that require owner confirmation.
