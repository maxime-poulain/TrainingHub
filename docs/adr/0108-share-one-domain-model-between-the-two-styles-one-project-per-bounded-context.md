# 0108 — Share one domain model between the two styles, one project per bounded context

- **Status:** Accepted
- **Date:** 2026-12-10
- **Amends:** [0012](0012-finish-the-one-error-shape-and-name-its-members-apart.md), [0015](0015-let-each-aggregate-own-the-errors-it-raises.md), [0016](0016-let-a-rejected-command-fail-like-every-other-command.md), [0021](0021-store-a-photo-beside-the-row-that-names-it.md)

**What this changes in the records it amends.** 0012 kept the CQS contracts in the kernel and
recorded that eight kernel types inherit a Mediator interface; the contracts now live in the shared
application layer, and one of the eight is left in the domain. 0015 and 0016 placed the four
general error codes in the kernel; they are the application layer's. 0021 placed `IObjectStore` in
the kernel; it is an application port. Where an earlier record says *the kernel* or
`TrainingHub.Shared`, the base classes it meant are `TrainingHub.Shared.Domain` from here on.

## Context

This repository shows one business domain under two application styles: application services in
`src/DDD`, commands and queries in `src/DDDWithCqrs`. The premise is the first half of that
sentence. Every aggregate exists once, in one assembly, and both stacks reach it through the same
references — which is what makes the two hosts comparable at all. Written twice, the model would
drift, and the repository would compare two domains instead of two ways of driving one.

That premise was held by the layout rather than stated by it, and a second bounded context puts it
at risk. Scheduling and enrollment have been listed under *Not decided* in the strategic design
since it was written; the day they arrive as code, three things about the current layout stop
being true.

**`Shared` means two things.** `TrainingHub.Shared.*` was named for what it is shared *between* —
the two styles — and under that reading the name is exact. A second context reads it as *shared by
every context*, and for more than half of what those projects hold that is false: some 220 of
their 410 source files are the Training Catalog and nothing else — its aggregates, its use-case
contracts, its repositories and migrations, its search index, its published contracts and
policies. The rest is reusable by anybody: the outbox, the interceptors, the email and object-storage adapters, the
problem funnel, the probes, the Identity store. A second context set down beside that would
reference the catalog's internals through a project called *Shared*, and nothing would look wrong.

**One domain assembly cannot hold two contexts.** `Training.TransferTo` is `internal` so that only
`TrainingTransferDomainService` can call it (ADR 0036). With a second context's aggregates in the
same assembly, `internal` would mean *inside the solution's domain*, and a scheduling type could
move a training. A boundary between two contexts drawn by a folder is a boundary nothing enforces.

**The kernel carries one style's vocabulary.** `TrainingHub.Shared` holds the base classes a domain
model is built on — `Entity`, `AggregateRoot`, `ValueObject`, `Result` — and, beside them, the
`ICommand` and `IQuery` contracts, the unit of work, the current-user port, the general error codes
and the object store. The domain references that project, so the domain can name a command.
ADR 0012 recorded the coupling and declined to move the contracts, for a benefit it placed on the
day the messaging library is replaced. The benefit is nearer than that: a domain that is the common
ground of two styles should not be able to see the vocabulary of one of them.

So the catalog has to leave the shared projects, the kernel has to be divided, and the domain has
to be given a place that says what it is. The move is large — some fifteen hundred `using`
directives name one of these projects — and size is not what makes it dangerous. Seven places make
a purely mechanical move unsafe, and every one of them fails without a red build:

1. **The model finds its mappings by scanning its assembly** — the outbox's two tables included.
   Move the context and leave the outbox behind, and the model silently loses two tables.
2. **The outbox and three probes inject the concrete context.** The publisher, the operator's
   port, the processor, the poison probe, the pending-migrations probe, the database probe and the
   start-up migration step all named `TrainingContext`, a type that belongs to the catalog.
3. **One method composed everything.** `AddInfrastructure` registered the catalog's repositories
   and the shared adapters together, and `AddApiAuthorization` did the same for the policies.
4. **Two classes mixed both kinds of code**: the mappings from application DTOs to published
   contracts, and the ordering extensions over a query.
5. **The OpenAPI document reads its descriptions from where it is registered.** The framework's
   generator takes XML documentation from the project that calls `AddOpenApi` and from the
   projects that one references. A contract declared anywhere else is still published, from its
   type, without a single description — and the generated client changes with it.
6. **The architecture suite named one assembly per layer**, each through a type that was about to
   move. A marker that moves takes its rules with it: the rules about the domain would have
   followed the catalog out and stopped reading the base classes, passing all the while.
7. **The rules that read files or namespaces selected by a literal** — a folder, a host's entry
   point, a namespace prefix, the suffix `.Domain`. A literal that matches nothing selects nothing,
   and an empty selection satisfies any rule placed after it.

That is the shape of the risk. A move of this size does not break the build; it quietly stops
things from being checked, registered or described.

## Decision

**The domain model is written once, in one project per bounded context, and both styles reference
the same assembly. Nothing generic names a context. What a context owns beyond its model sits in a
module of three layers, written once as well. Each style keeps what makes it a style.**

```
src/
├── TrainingHub.Shared.Domain/                   the base classes of a model, and no business
├── TrainingHub.Shared.Domain.TrainingCatalog/   the catalog's model: Trainers/, Trainings/
├── TrainingHub.Shared.Application/              the CQS contracts, the facts, the ports
├── TrainingHub.Shared.Infrastructure/           the outbox, the interceptors, email, storage, Identity
├── TrainingHub.Shared.Api/                      problem details, health, authentication, logging
├── Modules/
│   └── TrainingCatalog/                         what the catalog owns beyond its model
│       ├── TrainingCatalog.Application/         DTOs, ports, factories, reactions, consumers
│       ├── TrainingCatalog.Infrastructure/      the context, repositories, migrations, search
│       └── TrainingCatalog.Api/                 published contracts, policies
├── DDD/                                         application services, and their host
├── DDDWithCqrs/                                 commands, queries, handlers, and their host
└── Web/
```

- **One domain project per bounded context, shared by both styles.**
  `TrainingHub.Shared.Domain.TrainingCatalog` holds the two aggregates with their value objects,
  events, specifications, ports and the one domain service; the next context arrives as
  `TrainingHub.Shared.Domain.TrainingScheduling`. In these names *Shared* means exactly one thing:
  shared by the two styles. The project carries the context's full name rather than `Catalog`,
  because *catalog* already names the public face of this one — `CatalogController`,
  `ICatalogDetailQuery`.
- **A context's domain references the base classes and nothing else.** That one edge is the
  boundary: a context cannot reference another, so it names a neighbor's aggregate by an
  identifier of its own, the way the catalog already names an account by `UserId`, and hears of
  it through published facts.
- **`TrainingHub.Shared.Domain` holds the base classes and no business**: `Entity`,
  `AggregateRoot`, `ValueObject`, `EntityId`, `IDomainEvent`, `Result`, `Error` and `ErrorCode`,
  `Specification`, `PageRequest` and `PagedResult`, `StoredObject`, `UserId`. It is the kernel
  from here on, and it references no project.
- **The application half of the old kernel joins `TrainingHub.Shared.Application`**: the CQS
  contracts, `IDomainEventHandler` and `IDomainEventDispatcher`, `IUnitOfWork` with the two
  exceptions a save translates into, `ICurrentUserService`, the four general `ErrorCodes`,
  `IObjectStore` and its `ObjectKey`. `OpenApiDocumentGeneration` joins the infrastructure.
  `TrainingHub.Shared` is gone.
- **The Mediator trade narrows to one type in the domain.** `IDomainEvent` still inherits
  `INotification`, so the base classes keep the abstractions package; the seven other recorded
  types — the handler contract and the six CQS contracts — are the application layer's. Removing
  the last one takes an adapter around every event and its handlers, and is not done here.
- **The general error codes are out of the domain's reach.** `ErrorCodes` sits above the domain, so
  *no domain type raises a kernel code* (ADR 0044) is now a reference the domain does not have.
- **The domain is independent of every framework, and the rule is the list of what is admitted.**
  A domain project references the kernel — the kernel itself, no project — and the packages
  recorded for it: `Mediator.Abstractions` under the kernel, for `IDomainEvent`, and
  `EmailValidation` under the catalog, for the `Email` value object. No ORM, no web framework, no
  message bus, no data-access library, no application contract. A list of refusals would have to
  be told about every library that will ever exist; a list of permissions needs telling about
  nothing, and a third entry is a decision.
- **`Shared.Application`, `Shared.Infrastructure` and `Shared.Api` reference no bounded context**
  — neither a context's domain nor a module. The seventeen integration facts stay in
  `Shared.Application`: they are the published language, what one context is allowed to know of
  another, and `IntegrationEvent` is a closed record whose cases share its assembly (ADR 0102).
  Identity stays shared with the ports the application asks it through, and so does
  `INotificationComposer`. A port generic code asks stays generic even when its answer comes from
  a context: `ITrainerIdentityQuery` is asked by the token service and answered by the catalog.
- **A module holds what a context owns beyond its model, once for both styles.**
  `TrainingHub.TrainingCatalog.Application` holds the DTOs and requests, the read ports, the
  factories, the reactions to domain events and the sixteen consumers of the catalog's facts;
  `.Infrastructure` holds `TrainingContext`, the unit of work, the repositories, the migrations and
  the search index; `.Api` holds the published contracts, their mappings and the policies that
  read the catalog's data. The four consumers that answer an account's own facts stay shared.
- **Each style keeps what makes it a style, in the folder it always had.** `src/DDD` holds the
  application services and their host; `src/DDDWithCqrs` holds the commands, the queries, their
  handlers, the mediator's plumbing and its host. Each stack still has four projects; each
  references the layer below it in its own stack and the same layer of the module, and its domain
  project references the context's shared model. **Neither stack declares a domain model.**
- **The controllers stay in the hosts.** They are where a style shows — a controller injects a
  service or a dispatcher — and a controller moved into a library the document can read would
  publish twenty-eight summaries the document never carried.

**The seams are what let the shared code stop naming the catalog:**

- **The outbox works through `OutboxSession`**, a handle over whichever context hosts its tables.
  The module that owns that context calls `AddOutbox<TContext>()` when it composes itself and
  `ApplyOutbox()` when it builds its model. The two outbox mappings are static, in the form the
  Identity mappings already use, so no assembly scan can find them: the explicit call is the only
  path, and a model that forgets it differs from its migrations.
- **A context joins a registry when it is registered.** `AddMigratedDbContext<TContext>()` records
  a `MigratedContext`; the start-up step and the two probes walk the registry instead of naming
  two types. Same messages, same order.
- **Each owner composes itself, and both hosts call every one**: `AddTrainingCatalogInfrastructure`
  then `AddSharedInfrastructure`, `AddApiAuthorization` and `AddTrainingCatalogAuthorization`. The
  catalog is composed first, because it hosts the outbox and hosted services start in the order
  they were registered: the delivery worker stays ahead of the object-storage bootstrapper.
- **The two mixed classes are split, and the catalog's half follows the catalog**:
  `TrainingCatalogToHttpMappings` out of `ApplicationToHttpMappings`,
  `SearchIndexOrderingExtensions` out of `QueryableOrderingExtensions`.

**Each library that declares published contracts registers the document from its own assembly.**
`AddApiOpenApi` stays in `Shared.Api` with the five transformers; the module adds
`AddTrainingCatalogOpenApi`, a second registration of the same document whose whole purpose is
where it is compiled. The generator adds, at each call, the comments visible from that call, so
every contract is described by the project that declares it, and a second module will describe its
own the same way.

**A remark the document publishes is written as plain paragraphs.** Three actions of
`AuthControllerBase` carried a `remarks` of loose text followed by `para` elements. The generator
renders that shape with the comment's own indentation — four spaces when the comment is compiled
where the document is registered, twelve when it arrives from a referenced project, where it also
runs two paragraphs together. Four leading spaces are a code block in Markdown, so the three
descriptions were wrong before this record and would have changed shape with it. Written as
paragraphs separated by a blank comment line, both paths render them alike. This is the one
intended change to the document, and to the generated client's comments.

**The architecture suite reads a layer as a set of assemblies.** `Solution` names the base classes,
then `Domains`, `Applications`, `Infrastructures` and `ApiLibraries`, each a set that a new context
grows without a rule being edited. `Layout` derives a layer's folders and the hosts' entry points
from those assemblies, in place of literal prefixes, and the rules that refuse a dependency by
namespace take the names from the same sets.

**The structure is held by the project graph and by what a type is:**

| Rule | What it refuses |
|---|---|
| `NeitherStack_DeclaresADomainModel` | an aggregate, an entity, a value object, a typed identifier, a domain event, a specification or a domain service declared under `src/DDD` or `src/DDDWithCqrs` |
| `EveryContextsDomain_ReferencesTheKernelAndNothingElse` | a context's domain referencing another context, or anything above it |
| `NoGenericSharedProject_ReferencesABoundedContext` | `Shared.Application`, `.Infrastructure` or `.Api` referencing a context's domain or a module |
| `TheDomain_KnowsNeitherPersistenceNorHttp` | a type of the kernel or of a context's domain depending on EF Core, ASP.NET Core or the container |
| `TheDomain_ReferencesNoPackageButTheRecordedOnes` | a package in a domain project that no record admits |
| `OnlyTheEightRecordedContracts_InheritTheMessagingLibrary` | a second Mediator type in the domain, or a ninth anywhere |
| `EveryGeneralCode_BelongsToNobody` | a general error code declared anywhere but the application layer's `ErrorCodes` |

**Every list written by hand is closed against what the code declares:**

| Rule | What it refuses |
|---|---|
| `EveryProject_IsUnderInspection` | a project of the product in no set of `Solution` and not declared read another way, and a source file in one of the three routing projects |
| `EveryIntegrationEventConsumer_IsRegistered` | a consumer no registration method names, or one named twice |
| `EveryAssemblyHoldingAHandler_IsGivenToTheMediator` | a handler a host can reach and its mediator never registered |
| `EveryContext_IsRegisteredWhereTheMigrationStepCanSeeIt` | a bare `AddDbContext` outside the registry |
| `BothApiHosts_ComposeTheSameModules` | a registration method one host calls and the other does not, or one nothing calls |

## Consequences

- **Nothing a client or a database can observe changes**, apart from the three descriptions above.
  The routes, the SQL schema and every schema of the document are what they were. No migration is
  generated: table names are explicit, fact names are registered and consumer names are constants,
  so nothing persistent was ever derived from a namespace.
- **The migrations follow the context**, and only their `namespace` and `using` lines change. The
  model snapshot keeps the CLR names it was generated with; EF Core compares tables and columns,
  and `TheModel_IsTheOneItsMigrationsDescribe` holds before and after.
- **Namespaces say where a type lives.** `…Shared.Domain.Aggregates.TrainerAggregate` becomes
  `…Shared.Domain.TrainingCatalog.Trainers`, `…Shared.Common.Results` becomes
  `…Shared.Domain.Results`, `…Shared.CQS` becomes `…Shared.Application.CQS`, and the catalog's
  application, infrastructure and API code answers to `TrainingHub.TrainingCatalog.*`.
- **A host composes itself in two calls per layer where it made one**, and in a stated order.
- **The test projects are split the way the code is.** Each suite tests the project it is named
  for, and three are new: the catalog's model, its adapters and its side of the boundary. The
  kernel's suite reaches no catalog type, so it builds its own doubles — an identifier, an
  aggregate, two sample codes — where it used to borrow a trainer. Three tests of generic code
  that exercise it through the catalog's real types follow the catalog.
- **Earlier records keep the paths they were written with**, since a merged record is never
  rewritten. They are read through this table:

  | An earlier record says | Read |
  |---|---|
  | *the kernel*, `TrainingHub.Shared` — the base classes, `Result`, the page vocabulary | `TrainingHub.Shared.Domain` |
  | `TrainingHub.Shared` — the CQS contracts, `IUnitOfWork`, `ICurrentUserService`, `ErrorCodes`, `IObjectStore` | `TrainingHub.Shared.Application` |
  | `TrainingHub.Shared.Domain`, `Aggregates/TrainerAggregate`, `Aggregates/TrainingAggregate` | `TrainingHub.Shared.Domain.TrainingCatalog`, `Trainers/`, `Trainings/` |
  | `Shared.Application/` — `Catalog`, `Dtos`, `EventHandlers`, `Factories`, `Photos`, `Projections`, `Search`, the catalog's read ports and consumers | `TrainingCatalog.Application/`, same folders |
  | `Shared.Infrastructure/` — `TrainingContext` and its migrations, `Repositories`, `Search`, `Photos`, `Development` | `TrainingCatalog.Infrastructure/`, same folders |
  | `Shared.Api/` — the `Trainers`, `Trainings`, `Catalog` and `Administration` contracts, the `TrainingOwner` and `ActiveTrainer` policies | `TrainingCatalog.Api/`, same folders |
- **The probes speak of whatever is registered.** The pending-migrations probe reads every
  registered context, and the database probe asks the first one whether it can connect. Both
  contexts share one database today, so each answer is the one it always gave.
- **Adding a context has a checklist the build runs**: a domain project referencing the base
  classes alone, a module joining the sets in `Solution`, its consumers registered, its assemblies
  given to each host's mediator, its context registered through the registry, its contracts
  described by its own registration of the document.

### Not decided here

- **The unit of work and the outbox are singular.** `IUnitOfWork` is implemented once, over the
  catalog's context, and the outbox is staged in that same session. A second context with a
  database of its own could not publish a fact atomically through this seam. The shared Identity
  services that announce a fact already commit through the catalog's unit of work for that reason.
- **How two contexts' use cases share one style's application project.** `DDD.Application` and
  `DDDWithCqrs.Application` hold one context's use cases today. With two, either folders and a
  rule keep them apart, or each style gets a project per module.
- **The last Mediator type in the domain**, as said above.
- **`ICurrentUserService` still answers a trainer's identifier.** It is a `Guid`, so no reference
  crosses a boundary, but the word is the catalog's.

## Alternatives considered

**A domain per module, per style.** Each stack would own a copy of the catalog's aggregates. Every
business rule would be written and tested twice, the copies would drift, and the two hosts would
stop being two readings of the same model — which is the one thing this repository exists to show.

**One domain assembly, a folder per context.** The model stays single, and the boundary between
contexts becomes a namespace. C# has no access level for a namespace: `internal` would cross it,
and keeping two contexts apart would take rules to do what one project reference does by itself.

**A domain project inside each module**, as `Modules/TrainingCatalog/TrainingCatalog.Domain`. It
enforces the same boundary, and it files the model among the things *a module owns*, beside its
persistence. The model is the one part of a context both styles are defined by sharing; a project
named `Shared.Domain.*`, set apart from both stacks and from the modules, says so in the tree.

**Leave the kernel whole.** One project fewer, and a domain that can name `ICommand`,
`IUnitOfWork` and the general error codes. The first is a style's vocabulary, the second is the
application's, and the third is what ADR 0044 already forbade by rule.

**Move the controllers into the module.** They are the largest duplication between the two hosts.
They are also where the two styles differ visibly, and a controller a registration of the document
can read publishes its summary: twenty-eight operations would gain one, on a change that promised
to leave the document alone.

**Register the document once, from the module.** `TrainingCatalog.Api` sees every contract while
it is the only module. It would also make one context's module the owner of the whole API's
document, and need undoing when the second arrives.

**Rename `Shared.*` to `TrainingCatalog.*` whole.** Half of it is not the catalog. A second
context would have to reference the catalog to reach the outbox, or own a copy of it.

**Make the outbox generic over its context.** `OutboxProcessor<TContext>` works, and the type
parameter then appears on the publisher, the operator's port, the poison probe and every test of
them. A handle resolved from the context keeps all of them unaware of which context it is.

**Move each fact into the module that publishes it.** A closed hierarchy lives in one assembly, and
ADR 0102 traded the open interface for the compiler's exhaustive routing. Splitting the facts
would mean reopening the type.

**Mark the move with an empty migration.** A migration records a change of the model, and the model
does not change.

## Verification

- **The published surface was saved from `master` before the first edit**: the OpenAPI document of
  both hosts, the generated client, and the migration script of both contexts.
- **The document was measured before a contract moved.** Registered from a library above
  `Shared.Api`, it differed from the reference in three descriptions and nothing else, which is
  how the mixed remarks were found; with those written as plain paragraphs, the document is
  identical byte for byte wherever it is registered, and identical again when two libraries
  register it.
- **`Document_DescribesEverySchemaItPublishes` and
  `Document_PublishesNoTextIndentedByTheCommentItCameFrom`**, in the TestKit and so run against
  both hosts, hold every published schema to a description and every published text to no
  indentation — the two facts that say so if a contract ever leaves the generator's reach. Both
  were watched failing: the first with the module's registration taken out of one host, the
  second with one remark given its `para` elements back.
- **The move was measured against the same baseline.** After it, the document of both hosts is
  byte for byte the reference, regenerating the client changes nothing, the migration script of
  both contexts is byte for byte the one `master` produces, and EF Core reports no pending model
  change for either.
- **No test was lost in the split.** The 342 tests of the domain run as 117 for the kernel and 225
  for the catalog's model, and every suite that was divided holds at least what it held; the
  total grows only by the facts and rules this record adds.
- **Every rule this record adds or re-points was watched failing**, twenty-eight in all, against a
  tree broken on purpose and then restored: a reference from a generic layer to the catalog, a
  second reference and an unrecorded package on the catalog's domain, a domain event declared in
  a stack, a source file in a routing project, a module's project left out of every set, a
  consumer nobody registers, the domain events and their handlers taken off one host's mediator
  list together — which compiles without a diagnostic —, a bare `AddDbContext`, a registration
  one host forgot and one nothing calls, a second Mediator type in the kernel, a general code
  with an owner.
- **The three images build from their Dockerfiles and the whole stack starts**: both API hosts
  answer `/health/ready` with every probe healthy, the two contexts migrated at start-up through
  the registry.
