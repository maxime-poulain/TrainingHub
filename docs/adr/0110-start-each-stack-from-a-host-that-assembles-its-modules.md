# 0110 — Start each stack from a host that assembles its modules

- **Status:** Accepted — amended by [0111](0111-let-each-layer-register-what-it-declares.md): the module's one call registers nothing of another layer and calls the registration of each
- **Date:** 2026-12-13
- **Amends:** [0108](0108-name-every-project-after-the-bounded-context-it-belongs-to.md), [0109](0109-keep-what-no-context-owns-in-projects-that-name-none.md)

## Context

Each stack had one process, and that process was the Catalog's API project:
`TrainingHub.DDD.Catalog.Api` and `TrainingHub.DDDWithCqrs.Catalog.Api` held the controllers and,
beside them, `Program.cs`, the settings, the launch profile and the image. The composition root of
a stack was filed inside one of its bounded contexts.

That cost nothing while the Catalog was alone. Scheduling now has its projects, and its API project
has nowhere to be served from. Two ways were open and both were wrong. A second process per stack
would mean four backend processes, two documents and two ports for one application. Serving
Scheduling from the Catalog's API project would mean a project of the Catalog referencing a project
of Scheduling, which is the edge ADR 0109 refuses: one bounded context never references another.

The layout also said something untrue. A project named for the Catalog configured CORS, Identity,
the JWT bearer, the probes and the migration step of the whole application.

## Decision

**Each stack is started by a host that assembles its bounded contexts and belongs to none of
them: `TrainingHub.DDD.Host` and `TrainingHub.DDDWithCqrs.Host`. The API project of a bounded
context becomes a class library the host takes in.**

- **The host of a stack is named `TrainingHub.<Stack>.Host` and lives at the root of its stack,
  under `src/<Stack>/`, beside the bounded contexts it assembles**, in a folder carrying its own
  name. No folder sits in between: `src/DDD/Host/` would read as a third bounded context, the false
  statement ADR 0109 refused for `src/Shared/Platform/`. This amends ADR 0108, whose rules knew a
  project of a stack only as a project of a context.
- **The host is the one executable of its stack: no other project of the stack declares the web
  SDK or holds a `Program.cs`.** It holds `Program.cs`, `appsettings.json`,
  `appsettings.Development.json`, the launch profile and the Dockerfile, all moved from the
  Catalog's API project with their history. The two API projects of the Catalog are now class
  libraries that ask for `Microsoft.AspNetCore.App` by name, as the API projects of Scheduling
  already did.
- **A host references the API library of each bounded context of its own stack, and nothing
  else.** The application and infrastructure layers, the shared layers and the kernel arrive
  through those references. A host never references a project of the other stack, so the two
  applications start independently.
- **The API library of a bounded context publishes one call, `Add<Context>Module`, and the host
  of its stack makes it.** `AddCatalogModule` registers what the Catalog is made of in that stack:
  the application services in the layered one, the dispatchers and the validators in the CQRS one,
  and in both the Catalog's persistence, its two policies, its rate-limiting window and the
  document of its contracts. `AddSchedulingModule` registers nothing yet; the seam exists so the
  host's composition does not change on the day Scheduling gets its model.
- **A host registers no service of its own: what a module is made of is registered by the
  module.** What stays in `Program.cs` is what the application is made of whatever its modules:
  the HTTP pipeline, logging, telemetry, localization, the probes, Identity and the JWT bearer, the
  account's policies, the shared infrastructure, and the start-up steps.
- **The controllers need no call.** The host's `AddControllers` discovers them in the libraries it
  references, and its `MapControllers` maps them. An explicit application part per module was
  considered and left out: the framework already adds one for each referenced library that uses
  MVC, and a second registration of the same assembly publishes every action twice.
- **The order of the calls is part of the decision.** The modules are taken in before
  `AddApiOpenApi` and before `AddSharedInfrastructure`, for the two reasons ADR 0109 gave: the
  shared library registers its document last, and the Catalog's persistence is registered first so
  the outbox's delivery worker stays ahead of the object storage bootstrapper.

**What stays in the host although it speaks of a module, written down so nobody takes it for an
oversight:**

- `AddMediator`, with the list of assemblies it scans. The mediator is written by a source
  generator that runs in the project calling it and reads that list from the literal text of the
  call. It cannot be handed over by a module.
- `EnsureDevelopmentCatalogAsync`, among the start-up steps. It runs after the migrations and
  after the administrator is seeded, and that order is the host's to state.

**What stays in the Catalog's API libraries although no context owns it:** the account's, the
administrator's and the outbox's controllers. Each exists once per stack, because a controller is
where an application style shows, and the Catalog's library is where both stacks already had them.
Giving them a library of their own is the decision ADR 0109 deferred with Identity & Access.

## Consequences

- **Forty-eight projects**: thirty-four under `src/`, fourteen under `tests/`.
- **The published names moved with the process.** The host images run `TrainingHub.DDD.Host.dll`
  and `TrainingHub.DDDWithCqrs.Host.dll`, and the OpenAPI document the client is generated from is
  `TrainingHub.DDD.Host.json`. The Dockerfiles, `docker-compose.yaml`, the workflows,
  `generator.nswag` and `scripts/generate-clients.sh` were updated in the same change. The
  `service.name` both hosts report to telemetry and the name on the health dashboard follow the
  assembly, so they changed too. The HTTP surface did not change.
- **The API libraries lost the web SDK's implicit imports.** Ten controllers gained
  `using Microsoft.AspNetCore.Http;`. Nothing else in them moved.
- **The rules that read a `Program.cs` by path were moved with the files**, and the one that reads
  the order of the two document registrations now reads the module as well as the host.
- **The two integration suites keep their names and stay under `tests/Catalog/`.** They test the
  Catalog's operations over HTTP, and they now start the host of their stack to do it.
- **A third bounded context costs one reference and one line per host**, and no rule change.

## Alternatives considered

**One process per bounded context and per stack.** Four backend processes today, six with the
next context. Rejected: the contexts are modules of one application, and nothing in the strategic
design asks for them to be deployed apart.

**Serve Scheduling from the Catalog's API project.** No new project. Rejected: it is the edge
ADR 0109 refuses, and it leaves the composition root inside a bounded context.

**A folder for the host: `src/DDD/Host/TrainingHub.DDD.Host/`.** Rejected for the reason given
above: a folder beside `Catalog` and `Scheduling` reads as a context.

**Let the host register everything and keep the API libraries to controllers.** The smallest
change. Rejected: the host would name the Catalog's application services, dispatchers and
persistence, and would have to be edited each time a module's internals moved.

**One host for both stacks.** Rejected: the two stacks are a comparison, and neither may lean on
the other. A process loading both would publish every operation twice.

## Verification

`EveryHostOfAStack_LivesAtTheRootOfItsStack` holds the name and the place of the two hosts.
`OnlyTheHostOfAStack_StartsAProcess` holds that no API library turns back into a process.
`EveryHost_ReferencesTheApiOfEachContextOfItsStack_AndNothingElse` holds the host's references in
both directions. `EveryModule_IsTakenInThroughItsOneCall` holds the two ends of the seam, and
`NoHost_RegistersAServiceItself` holds what the host leaves to the modules. Each was made to fail
before it was trusted: the first by filing a host under `src/DDD/Host/`, the second by giving an
API library the web SDK, the third by referencing the Catalog's infrastructure from a host, the
fourth by removing the call to `AddSchedulingModule` from a host, the fifth by registering an
application service in a `Program.cs`.

The client generated from the layered host is byte-identical before and after, both integration
suites pass against the new hosts, and each host starts on its own.
