# 0108 — Give a module its own layers, and let the shared ones name none

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

`TrainingHub.Shared.*` was named for what it was shared *between*: the two application styles,
`src/DDD` and `src/DDDWithCqrs`, which consume one domain. Under that reading the name was exact.
The four projects hold the kernel's neighbors — the domain, the application contracts, persistence
and the HTTP boundary — and both stacks reference them.

A second bounded context is now being designed; the strategic design has listed scheduling and
enrollment under *Not decided* since it was written. The day it arrives as code, *shared* stops
meaning *shared by two styles* and starts meaning *shared by two modules*, and under that reading
the name is wrong for roughly half of what it covers. Some 185 of the four projects' 370 source
files are the Training Catalog and nothing else: its aggregates, its use-case contracts, its
repositories and migrations, its search index, its HTTP contracts and policies. The other half is
genuinely reusable — the outbox, the interceptors, the email and object-storage adapters, the
problem funnel, the health probes, the Identity store. A second module set down beside that would
reference the catalog's internals through a project called *Shared*, and nothing would look wrong.

So the catalog has to move out, and the move is large: more than eleven hundred `using` directives
in over four hundred files name one of the four projects. Size is not what makes it dangerous.
Seven places make a purely mechanical move unsafe, and every one of them fails without a red
build:

1. **The model finds its mappings by scanning its assembly** — the outbox's two tables included.
   Move the context and leave the outbox behind, and the model silently loses two tables.
2. **The outbox and three probes inject the concrete context.** `OutboxIntegrationEventPublisher`,
   `OutboxOperations`, `OutboxProcessor`, `OutboxPoisonHealthCheck`, `PendingMigrationsHealthCheck`,
   `SqlServerHealthCheck` and the start-up migration step all name `TrainingContext`, a type that
   belongs to the catalog.
3. **One method composes everything.** `AddInfrastructure` registered the catalog's repositories
   and the shared adapters together, and `AddApiAuthorization` did the same for the policies.
4. **Two classes mix both kinds of code**: the mappings from application DTOs to published
   contracts, and the ordering extensions over a query.
5. **The OpenAPI document reads its descriptions from one place.** `Microsoft.AspNetCore.OpenApi`
   takes XML documentation from the project that calls `AddOpenApi` and from the projects that one
   references. A contract declared anywhere else is still published, from its type, without a
   single description — and the client generated from the document changes with it.
6. **The architecture suite named one assembly per layer**, each through a type that is about to
   move. A marker that moves takes its rule with it: the rules about the domain would follow the
   catalog out and stop reading the shared projects, passing all the while.
7. **The rules that read files or namespaces select by a literal** — a folder, a host's entry
   point, a namespace prefix. A literal that matches nothing selects nothing, and an empty
   selection satisfies any rule placed after it; one that still matches the half left behind
   passes over that half and says nothing of the other.

That is the shape of the risk. A move of this size does not break the build; it quietly stops
things from being checked, registered or described.

## Decision

**`TrainingHub.Shared.*` holds what any module could reuse and names no module. A module owns its
business, in four layers of its own.**

The sorting rule is one question asked of each type: *does it name a module's business?* An
aggregate, a value object, a use-case contract, a repository, a consumer of the module's facts, a
published contract, a policy that reads the module's data — those belong to the module. What
remains reusable without naming any of them is shared.

```
src/
├── TrainingHub.Shared/                 the kernel: Entity, AggregateRoot, Result, the CQS contracts
├── TrainingHub.Shared.Application/     the integration facts, the outbox and email ports,
│                                       the notification composer, the Identity ports
├── TrainingHub.Shared.Infrastructure/  the outbox, the EF Core interceptors, email, object storage,
│                                       generic paging, the Identity store
├── TrainingHub.Shared.Api/             problem details, health, authentication, logging, telemetry
├── TrainingCatalog/
│   ├── Domain/                         TrainingHub.TrainingCatalog.Domain
│   ├── Application/                    TrainingHub.TrainingCatalog.Application
│   ├── Infrastructure/                 TrainingHub.TrainingCatalog.Infrastructure
│   └── Api/                            TrainingHub.TrainingCatalog.Api
├── DDD/  and  DDDWithCqrs/             the two styles, each consuming the modules
└── Web/
```

- **The arrows run one way.** A module references the shared layers; a shared project references
  no module, and no stack. `TrainingHub.Shared.Domain` disappears: it held the catalog's domain and
  one identifier only the catalog uses.
- **The seventeen integration facts stay in `Shared.Application`.** They are the published language
  — what one module is allowed to know about another — and `IntegrationEvent` is a closed record,
  whose cases must share its assembly (ADR 0102). Their consumers do not stay: the sixteen that
  react for the catalog move with it, the four that answer an account's own facts remain.
- **Identity stays shared**, with the ports the application asks it through, and so does
  `INotificationComposer`. `ICurrentUserService` stays in the kernel, `TrainerId` included.
  `TrainingContext` keeps its name, which is also the name of its connection string.

**The seams are cut before anything moves**, so that the shared code stops naming the catalog while
both still live in the same projects:

- **The outbox works through `OutboxSession`**, a handle over whichever context hosts its tables.
  The module that owns that context calls `AddOutbox<TContext>()` when it composes itself and
  `ApplyOutbox()` when it builds its model. The two outbox mappings become static, in the form the
  Identity mappings already use, so the assembly scan cannot find them: the explicit call is the
  only path, and a model that forgets it differs from its migrations.
- **A context joins a registry when it is registered.** `AddMigratedDbContext<TContext>()` records
  a `MigratedContext`; the start-up step and the two probes walk the registry instead of naming
  two types. Same messages, same order.
- **Composition is per owner.** `AddSharedInfrastructure` and `AddTrainingCatalogInfrastructure`,
  `AddApiAuthorization` and `AddTrainingCatalogAuthorization`, each called by both hosts. The
  catalog is composed first, because it hosts the outbox and hosted services start in the order
  they were registered: the delivery worker stays ahead of the object-storage bootstrapper, as it
  always was.
- **The two mixed classes are split**: `TrainingCatalogToHttpMappings` beside
  `ApplicationToHttpMappings`, `SearchIndexOrderingExtensions` beside `QueryableOrderingExtensions`.
- **The document's transformers are registered by one public method**, `AddApiTransformers`, so the
  call to `AddOpenApi` can sit wherever every contract is visible without the five transformers
  being restated there.

**The architecture suite reads a layer as a set of assemblies.** `Solution.Domains`,
`Applications`, `Infrastructures` and `ApiLibraries` each name a type on both sides of the line and
keep the distinct assemblies those live in: one element while the catalog shares a project with
the shared code, two the day it does not, with no rule edited. `Layout` derives a layer's folders
and the hosts' entry points from those assemblies, in place of the literal prefixes, and the rules
that refuse a dependency by namespace take the names from the same sets. A literal that names one
file stays where it is: a file that is gone throws, and a throw is not silence.

**Every list written by hand is closed against what the code declares**, by seven rules:

| Rule | What it refuses |
|---|---|
| `NoSharedProject_ReferencesAModule` | a shared project referencing anything but a shared project or the translations |
| `EveryProject_IsUnderInspection` | a project of the product in no set of `Solution` and not declared read another way |
| `EveryIntegrationEventConsumer_IsRegistered` | a consumer no registration method names, or one named twice |
| `EveryAssemblyHoldingAHandler_IsGivenToTheMediator` | a handler a host can reach and its mediator never registered |
| `BothApiHosts_ComposeTheSameModules` | a registration method one host calls and the other does not, or that nothing calls |
| `EveryContext_IsRegisteredWhereTheMigrationStepCanSeeIt` | a bare `AddDbContext` outside the registry |
| `EveryReinclusion_NamesAFolderThatExists_InBothIgnoreFiles` | a `!path` in an ignore file naming nothing, or carried by one file only |

The last one guards a path no compiler reads. One use case is a folder named `Release/`, which both
ignore files exclude by a blanket pattern and re-include by exact path; a folder that moves leaves
that path behind, and its files leave the next commit without a word.

**The move is three changes, each a single commit, each holding the same four things still: the
routes, the SQL schema, the OpenAPI document and the generated client.**

1. **The seams** — this record, the rules, and no file changing project.
2. **The move** — the four catalog projects are created and the files moved into them; namespaces
   and `using` directives follow; no logic changes. The call to `AddOpenApi` moves to
   `TrainingCatalog.Api`, which sees every contract.
3. **The styles by module** — each style's libraries sit under the module they implement. The two
   hosts keep their name and their place: a host's assembly name is its service name in telemetry,
   the name of its OpenAPI document and the entry point of its image.

## Consequences

- **Nothing a client or a database can observe changes**, in any of the three steps. No migration is
  generated: table names are explicit, fact names are registered and consumer names are constants,
  so nothing persistent was ever derived from a namespace.
- **A host composes itself in two calls per layer where it made one**, and in a stated order.
- **The probes speak of whatever is registered.** The pending-migrations probe reads every
  registered context, and the database probe asks the first one whether it can connect. Both
  contexts share one database today, so each answer is the one it always gave.
- **Adding a module has a checklist the build runs**: its projects join the sets in `Solution`, its
  consumers are registered, its assemblies are given to each host's mediator, both hosts call its
  registration methods, its context goes through the registry.
- **Four more projects**, a longer graph, and a diagram to redraw in the second step.

### Not decided here

- **The unit of work and the outbox are singular.** `IUnitOfWork` is implemented once, over the
  catalog's context, and the outbox is staged in that same session. A second module with a database
  of its own could not publish a fact atomically through this seam. The shared Identity services
  that announce a fact — `PasswordRecoveryService`, `EmailVerificationService` — already commit
  through the catalog's unit of work for that reason.
- **Where the document is registered once there are two modules.** `TrainingCatalog.Api` sees every
  contract only while it is the only module that publishes any. With a second one the call has to
  rise to the hosts, and their documentation files with it.
- **How two modules talk to each other.** There is one. The facts stay shared so that the answer
  can be *through published facts* without moving them a second time.
- **Two questions the third step raises**: where the code of a style that belongs to no module
  lives — the mediator's plumbing, the operator's use cases over the outbox — and whether a second
  module is written in both styles or once.

## Alternatives considered

**Move first, and fix what breaks.** Nothing breaks. The seven places listed above each degrade to
a green build that checks, registers or describes less than it did.

**Leave the catalog where it is and put the new module beside it.** *Shared* would then hold one
module's business under a name that invites the other to reference it, and the dependency between
the two contexts would be invisible in the graph — both would simply reference *Shared*.

**Rename `Shared.*` to `TrainingCatalog.*` whole.** Half of it is not the catalog. A second module
would have to reference the catalog to reach the outbox, or own a copy of it.

**One project per module, with folders for layers.** The dependency rule here is held by project
references, which the compiler enforces and `ProjectGraphRules` reads. Folders would leave it to
convention inside each module, at the moment the number of modules starts to grow.

**Make the outbox generic over its context.** `OutboxProcessor<TContext>` works, and the type
parameter then appears on the publisher, the operator's port, the poison probe and every test of
them. A handle resolved from the context keeps all of them unaware of which context it is.

**Move each fact into the module that publishes it.** A closed hierarchy lives in one assembly, and
ADR 0102 traded the open interface for the compiler's exhaustive routing. Splitting the facts
would mean reopening the type.

**Mark the move with an empty migration.** A migration records a change of the model, and the model
does not change: `TheModel_IsTheOneItsMigrationsDescribe` holds before and after.

## Verification

- **Every rule was watched failing once**, and the tree restored to the byte afterward:
  - a reference from `Shared.Application` to a stack — `NoSharedProject_ReferencesAModule`;
  - a layer taken out of `Solution.Backend`, an exemption for a project under inspection and one
    for a project that does not exist — the three branches of `EveryProject_IsUnderInspection`;
  - the welcome email's consumer left unregistered and the erasure notice's registered twice —
    both branches of `EveryIntegrationEventConsumer_IsRegistered`;
  - the domain events and their handlers taken off one host's mediator list together —
    `EveryAssemblyHoldingAHandler_IsGivenToTheMediator`, on a build that stayed green. Taking the
    handlers off alone is already a compile error: the generator refuses a message it can see and
    finds no handler for. The rule exists for what the generator was never shown, which is how a
    new module's assemblies arrive;
  - `AddTrainingCatalogAuthorization` removed from one host, then from both, then left as a
    comment — `BothApiHosts_ComposeTheSameModules`;
  - a bare `AddDbContext` in the Identity registration —
    `EveryContext_IsRegisteredWhereTheMigrationStepCanSeeIt`;
  - the re-inclusion pointed at where the folder will move, removed from `.dockerignore`, and a
    second one added to `.gitignore` alone —
    `EveryReinclusion_NamesAFolderThatExists_InBothIgnoreFiles`.
- **`ApplyOutbox()` removed from the model** turns `TheModel_IsTheOneItsMigrationsDescribe` red:
  the explicit call is load-bearing, and the existing rule is what holds it.
- **The rules rewritten over a set select what they selected.** The folders and names `Layout` and
  `Solution` derive were printed and compared with the literals they replace — identical, one
  element each — and `TheDomain_ReferencesTheKernelAndNothingElse`, the one whose shape changed,
  was watched failing again.
- **The published surface is unchanged.** The OpenAPI document and the generated client were saved
  from `master` before the first edit; `./scripts/generate-clients.sh` on this change reproduces
  both byte for byte.
- **No file under either `Migrations/` folder is touched.**
- **`Document_DescribesEverySchemaItPublishes`**, in the TestKit and so run against both hosts,
  holds every published schema but the framework's own `ProblemDetails` to a description — the
  fact that will say so if a contract ever moves out of the generator's reach.
