# 0108 — Name every project after the bounded context it belongs to

- **Status:** Accepted — amended by [0109](0109-keep-what-no-context-owns-in-projects-that-name-none.md): a layer of the Shared stack that belongs to no context names none and lives beside the kernel; and by [0110](0110-start-each-stack-from-a-host-that-assembles-its-modules.md): the host of a stack names no context and lives at the root of its stack
- **Date:** 2026-12-12

## Context

The solution is being reorganized into one module per bounded context. The Catalog is the first,
and a second one, Sessions, is planned. The folders had started to move — `src/DDD/Catalog/`,
`src/DDDWithCqrs/Catalog/`, `src/Shared/Catalog/`, `tests/Catalog/` — but most project names still
gave only a stack and a layer: `TrainingHub.DDD.Api`, `TrainingHub.DDDWithCqrs.Application`,
`TrainingHub.Shared.Api`, `TrainingHub.Api.TestKit`. Two shared projects already carried the
context (`TrainingHub.Shared.Catalog.Domain`, `TrainingHub.Shared.Catalog.Application`), so the
solution followed two conventions at once.

A folder cannot carry that information on its own. An assembly name has to be unique within a
solution, so a second context would need a second `TrainingHub.DDD.Api`, which cannot exist. A
namespace here is the project's name followed by its folders (`EveryNamespace_AgreesWithItsFolder`),
and the context folder sits *above* the project, so a type in the Catalog's layered host was
declared in `TrainingHub.DDD.Api.Controller`. Nothing in that name says which context it serves.

## Decision

**A project that belongs to a bounded context says which in its name:
`TrainingHub.<Stack>.<Context>.<Layer>`**, where the stack is `DDD`, `DDDWithCqrs` or `Shared`.
For the Catalog:

| Stack | Projects |
|---|---|
| `DDD` | `TrainingHub.DDD.Catalog.Api`, `.Application`, `.Domain`, `.Infrastructure` |
| `DDDWithCqrs` | `TrainingHub.DDDWithCqrs.Catalog.Api`, `.Application`, `.Domain`, `.Infrastructure` |
| `Shared` | `TrainingHub.Shared.Catalog.Api`, `.Application`, `.Domain`, `.Infrastructure` |

Sessions will take the same shape when it arrives: `TrainingHub.DDD.Sessions.Api` and the rest.

- **A project that belongs to a bounded context lives under src/<Stack>/<Context>/, or
  tests/<Context>/ for its suites**, in a folder carrying its own name. A suite names the project it
  tests followed by what kind of suite it is: `TrainingHub.Shared.Catalog.Domain.Tests`,
  `TrainingHub.DDD.Catalog.Api.IntegrationTests`, `TrainingHub.DDDWithCqrs.Catalog.Tests`. The kit
  both integration suites draw from is `TrainingHub.Shared.Catalog.Api.TestKit`, because it is
  written against the shared HTTP boundary.
- **The namespaces follow without being written anywhere.** The name is changed in the csproj file
  name, never through `RootNamespace` or `AssemblyName`, which
  `NoProject_OverridesItsRootNamespaceOrAssemblyName` still refuses. A namespace is the project's
  name plus its folders, so `Controller`, `Features.Trainings.Publish` and
  `Aggregates.TrainerAggregate` keep their place under the new root.
- **A project that belongs to no context keeps its name and stays outside the context folders**:
  the kernel `TrainingHub.Shared` (in `src/Shared/TrainingHub.Shared/`), `TrainingHub.Translations`,
  `TrainingHub.GeneratedClients`, the Blazor pair and their two suites, and
  `TrainingHub.Architecture.Tests`. Filing one of them under a context would be a false statement
  about it.
- **The identifiers inside the records were renamed too**, on the reasoning
  [ADR 0022](0022-name-the-repository-after-the-domain-it-serves.md) gave: a record that names a
  project which no longer exists can no longer be followed. The project names and paths changed,
  and nothing else did.

Two rules hold it, in `BoundedContextNamingRules`, and each can fail without the other:
`EveryProjectInABoundedContext_NamesItsContext` catches a project filed under a context folder
whose name does not say so. `EveryProjectOfAStack_LivesInTheContextItNames` catches a project
whose name gives a stack and a context while it sits somewhere else. Both mistakes happened while
this convention was being introduced: the BFF suite was filed under `tests/Catalog/`, and
`TrainingHub.Shared.Catalog.Infrastructure` was left at `src/TrainingHub.Shared.Infrastructure/`.

## Alternatives considered

**Set `AssemblyName` and `RootNamespace` and leave the files alone.** That is the smallest diff,
and it is the reason this repository refuses both properties: the csproj file name stops predicting
the assembly and the namespace, and every rule that reads one to find the other would need a second
source of truth. Rejected.

**Context first: `TrainingHub.Catalog.DDD.Api`.** That reads well as a list of modules. But it
breaks the order of the folders, `src/<Stack>/<Context>/`, and it breaks the stack prefix that the
layering rules and `ProjectFile.BelongsTo` select projects by. Stack first matches what is already
on disk and in the rules. Rejected.

**Context in the folder only.** This is where the reorganization had stopped. It cannot survive a
second context, because two assemblies cannot share a name. Rejected.

## Consequences

- **Every namespace is one segment longer**, and the test projects now sit inside the namespace of
  the project they test. `TrainingHub.Shared.Catalog.Domain.Tests` is nested in
  `TrainingHub.Shared.Catalog.Domain`, so the import of that parent namespace became redundant in
  the files that had one, and IDE0005 made it an error. Those imports were removed.
- **The published names moved with the projects**: the host images now run
  `TrainingHub.DDD.Catalog.Api.dll` and `TrainingHub.DDDWithCqrs.Catalog.Api.dll`, and the OpenAPI
  document the client is generated from is `TrainingHub.DDD.Catalog.Api.json`. The Dockerfiles,
  `docker-compose.yaml`, the workflows, `generator.nswag` and `scripts/generate-clients.sh` were
  updated in the same change. The HTTP surface did not change.
- **The rules that read paths were moved with the files.** The use-case counter in
  `DocumentationRules` reads one more folder level, and the Development configurations are found
  as `*.Api/appsettings.Development.json`. A rule anchored to a path that moved without it would
  have selected nothing. The selection guards reported it, which is what they exist to do.
- **Adding Sessions costs no rule change.** A folder `src/DDD/Sessions/` holding
  `TrainingHub.DDD.Sessions.Api` passes both rules, and a `TrainingHub.DDD.Api` placed there fails
  the first one.
