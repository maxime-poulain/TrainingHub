# 0109 — Keep what no context owns in projects that name none

- **Status:** Accepted — amended by [0110](0110-start-each-stack-from-a-host-that-assembles-its-modules.md): the Catalog's registrations are made by its module, which a host of its own takes in; the integration suites now start that host; and by [0112](0112-keep-the-identifier-of-an-account-in-the-kernel.md): the identifier of an account is the kernel's; and by [0116](0116-ask-another-context-through-a-port-no-context-owns.md): what one context needs to know of another is asked through a port the context-free application layer declares
- **Date:** 2026-12-12
- **Amends:** [0108](0108-name-every-project-after-the-bounded-context-it-belongs-to.md)

## Context

ADR 0108 gave every project of a bounded context the name of its context, and said where a project
that belongs to none stays. It could not say where the *code* that belongs to none lives, because
that code had no project of its own. The transactional outbox, the interceptors, the mail relay,
the object store, the Identity store, the controller bases, the problem funnel and the probes were
all declared inside `TrainingHub.Shared.Catalog.Application`, `.Infrastructure` and `.Api` — three
projects named for the Catalog, holding the Catalog and everything else.

That cost nothing while the Catalog was alone. A second context, Scheduling, is planned, and the
first thing it needs is the outbox. To reach it, it would have had to reference the Catalog's
projects — and a project reference is not selective: `Training`, `Trainer` and `TrainingContext`
would have been reachable from every file of the new context, by a path the compiler approves. A
boundary the first reuse crosses is not a boundary.

Nothing in the project graph refused that edge either. `TheDomain_ReferencesTheKernelAndNothingElse`
names one project, and no rule said that one context may not reference another.

## Decision

**What no bounded context owns lives in three projects that name none —
`TrainingHub.Shared.Application`, `TrainingHub.Shared.Infrastructure` and `TrainingHub.Shared.Api`
— under `src/Shared/`, beside the kernel. The Catalog's three shared projects keep the Catalog.**

| Layer | What no context owns | What the Catalog keeps |
|---|---|---|
| Application | the integration facts with their registry and both ports, the account ports, the notification ports, the outbox's operator surface, the four consumers of the account's facts | the DTOs, the factories, the projections, the read and search ports, the domain event handlers, the sixteen consumers of its own facts |
| Infrastructure | the outbox, the interceptors, the mapping base and the paged-read extensions, the mail relay, the object store, the Identity store and its migrations | `TrainingContext` and its migrations, the unit of work, the repositories, the read adapters, the search index, the portrait store, the development dataset |
| Api | the controller bases for a trainer, an administrator and the account, the account's policies, the contracts for accounts, errors, pagination and the outbox, the problem funnel, the entity tags, the probes, Identity and JWT wiring, logging, telemetry, localization | `CatalogControllerBase`, the two policies that read its rows, its contracts and their mappings |

The line between the two columns is one the compiler draws: **a file belongs to a shared layer when
it compiles without a type of any context.**

- **A layer of the Shared stack that belongs to no bounded context is named
  `TrainingHub.Shared.<Layer>` and lives beside the kernel, under `src/Shared/`**, in a folder
  carrying its own name; its suite lives under `tests/` the same way. This amends ADR 0108, whose
  rule knew only how to place a project that names a context. `Application`, `Infrastructure` and
  `Api` are therefore layer names in that position, and none of them can ever name a context.
- **A project that names no bounded context references none.** The kernel and the three shared
  layers must be loadable by every context, so one reference from any of them back to a context
  would undo the split for all of them at once.
- **One bounded context never references another.** A project of a context references its own
  context, the shared layers and the kernel. It names a neighbor's aggregate by an identifier and
  hears of it through the published facts.
- **Four seams replace the places where shared code named the Catalog.** The outbox writes through
  a session handed to it by the context that hosts it (`AddOutbox<TContext>`), which is still the
  Catalog's, as ADR 0002 decided. The start-up migration step and the probes walk the contexts
  registered through `AddMigratedDbContext<TContext>` instead of naming two types. Registration is
  two calls on each side — `AddSharedInfrastructure` and `AddCatalogInfrastructure`,
  `AddApiAuthorization` and `AddCatalogAuthorization` — and both hosts make all of them. The
  OpenAPI document is registered once per API library, `AddCatalogOpenApi` and then
  `AddApiOpenApi`, because the framework's generator describes a contract from the XML
  documentation of the project that makes the call and of the projects under it. The shared
  library is registered last so it has the final word on what it declares itself: in the other
  order its contracts are described a second time from the outside, in another rendering.
- **Identity & Access moves with the shared layers.** It is bought, not modeled, and every context
  needs it to know who is calling. Making it a context with projects of its own is a separate
  decision, which this record does not take.
- **Nothing a client or a database can observe changes.** The same operations, the same document,
  the same tables, the same migrations.

**What stays in the shared layers although it speaks of the Catalog, written down so nobody takes
it for an oversight:**

- the thirteen facts the Catalog publishes — `IntegrationEvent` is a closed record (ADR 0102), so
  every fact lives in one assembly, and the facts are the published language every context reads;
- `ITrainerIdentityQuery`, asked by the shared token service and answered by the Catalog;
- `TrainerPolicy` and `VerifiedTrainerPolicy`, and `ICurrentUserService.TrainerId` in the kernel —
  today every account is a trainer (ADR 0040);
- six of the ten notices `INotificationComposer` composes.

## Consequences

- **Thirty-four projects**: twenty under `src/`, fourteen under `tests/`. Three suites arrive with
  the three layers, each named for the project it tests.
- **The architecture suite reads each shared layer as two assemblies.** A rule about a layer goes
  through both halves; a rule about one of them names it.
- **The outbox seam is provisional.** The Catalog's context still hosts the delivery table, so a
  second context cannot yet commit a fact in its own transaction. That belongs to the record that
  will give each context its own persistence.
- **The kernel is untouched.** The CQS contracts, `IUnitOfWork` and `ICurrentUserService` stay
  where ADR 0012 left them.
- **The shared test kit and the two integration suites stay under `tests/Catalog/`.** They test a
  host, and the hosts are still the Catalog's.

## Alternatives considered

**Let the second context reference the Catalog's projects, and forbid reaching its model by rule.**
The cheapest path, and the one the layout invited. Rejected: it asks a rule to police, file by
file, what a single project reference already allowed. The split makes the wrong edge
unwritable instead of discouraged.

**A word of their own for the shared layers — `TrainingHub.BuildingBlocks.*`.** It would have
passed ADR 0108's rules untouched. Rejected: the kernel is already `TrainingHub.Shared` and
belongs to no context, so a second word for the same statement would have been one too many.

**A context-shaped folder — `src/Shared/Platform/`.** It also passes the existing rules, and it
files under a context what belongs to none: the false statement ADR 0108 names.

**Give Identity & Access projects of its own now.** Consistent with the strategic design, which
calls it a genuine context. Deferred: registration, the token that carries a trainer's identifier
and the verified-address check all cross that line, and drawing it means deciding where a
contract between two contexts is declared. That decision deserves its own record.

## Verification

`EveryLayerNoContextOwns_LivesBesideTheKernel` holds the name and the place of the three layers
and their suites. `NoGenericSharedProject_ReferencesABoundedContext` and
`NoBoundedContext_ReferencesAnother` hold the two edges, read from the project files.
`EveryContext_IsRegisteredWhereTheMigrationStepCanSeeIt` holds the registry the start-up step and
the probes walk. Each was made to fail before it was trusted: the first by filing a shared layer
under `src/Shared/Catalog/`, the second by referencing the Catalog's domain from the shared
infrastructure, the third by referencing a project of another context from the Catalog's
application layer, the fourth by registering the Identity context with a bare `AddDbContext`.
`BothApiHosts_RegisterTheDocumentOncePerLibrary_TheSharedOneLast` holds the two registrations and
their order, and was made to fail by swapping them in one host.

The client generated from the layered host is byte-identical before and after, and neither
context has a migration pending.
