# CLAUDE.md

This repository is a showcase: it exists to demonstrate professional engineering practice, not to
maximize feature delivery. Architectural consistency, readability and long-term evolvability outrank
shipping speed. Understand the existing design before changing it, and if you see a better design
that no accepted record forbids, propose it before implementing it.

## Read first, in this order

1. `README.md` — the architecture, the domain model, the conventions.
2. `docs/adr/README.md` — the index of the architecture decision records, then the records relevant
   to what you are touching. They are the source of truth: an implementation that contradicts an
   accepted record is a defect, unless a later record amends or supersedes it.
3. `docs/functional/` — the business rules of a context, each with its status, the records that
   decided it and the tests that prove it. A change to a business rule changes its row (ADR 0134).
4. `tests/TrainingHub.Architecture.Tests/` — the records' decisions as executable rules. Each rule names
   the record it defends and quotes it, which is often faster than the prose.
5. The skill for the area you are touching, below.
6. The existing implementation.

## Skills

| Skill | Load it when |
|---|---|
| `traininghub-adr` | writing, amending or reviewing a record, or adding or changing an architecture rule |
| `traininghub-domain` | writing or changing an aggregate, entity, value object, domain event, specification, domain service or port |
| `traininghub-persistence` | anything that touches the database: a mapping, a `DbContext`, a migration, a repository, a query handler |
| `traininghub-ui` | anything under `src/Web/`, or the words a screen asks for in `src/TrainingHub.Translations` |
| `frontend-design` | a screen's visual direction, after `traininghub-ui`, which wins wherever they disagree |
| `csharp-refactoring` | a behavior-preserving refactoring |
| `optimizing-ef-core-queries` | an EF Core performance review; `traininghub-persistence` wins wherever they disagree |

The last three are vendored, each kept verbatim beside the license it came with: `frontend-design` is
Anthropic's, under the Apache License 2.0; the other two are the .NET Foundation's, from
`dotnet/skills`, under MIT. Never edit a vendored skill: replace it with a newer upstream copy. The
four `traininghub-*` skills are written here and follow every convention below.

## The map

Two bounded contexts share one database, each through a `DbContext` and a unit of work of its own;
Scheduling's tables sit in the `scheduling` schema, the Catalog's in the default one (ADR 0114). The
[strategic design](docs/strategic-design/README.md) says where the lines are and why.

| Context | Aggregates | Domain services | Persists through |
|---|---|---|---|
| **Catalog** | `Trainer`, `Training` | `TrainingTransferDomainService` | `TrainingContext`, `IUnitOfWork` |
| **Scheduling** | `TrainingSession`, `TrainerCalendar`, `Enrollment`, `AttendanceSheet` | `TrainingSessionPlanningDomainService`, `EnrollmentDomainService` | `SchedulingDbContext`, `ISchedulingUnitOfWork` |

- A session holds its occurrences, `TrainingOccurrence`, an entity that changes through its root.
- An account belongs to no context: ASP.NET Core Identity lives in `TrainingHub.Shared.Infrastructure`,
  and every context names an account with the kernel's `UserId`. Registration opens a member, and a
  member becomes a trainer by choice (ADR 0126).
- `src/Shared/` holds the kernel (`TrainingHub.Shared`: `Result`, `UserId`, `PageRequest`), the three
  layers no context owns (`TrainingHub.Shared.Application`, `.Infrastructure` and `.Api`: the outbox,
  the integration facts, email, storage, Identity, the problem funnel, the probes) and, per context,
  `TrainingHub.Shared.<Context>.Domain`, `.Application`, `.Infrastructure` and `.Api`.
- Two stacks consume it, and every use case exists in both: `src/DDD`, with application services,
  and `src/DDDWithCqrs`, with commands and queries. Each stack is one process, started by
  `TrainingHub.DDD.Host` or `TrainingHub.DDDWithCqrs.Host`. Their `*.Domain` projects are empty on
  purpose, and their READMEs say why.
- The front end is Blazor WebAssembly (`src/Web/TrainingHub.Blazor.Client`) behind a BFF
  (`src/Web/TrainingHub.Blazor`) that holds the access token and proxies the API (ADR 0009).

## Commands

```bash
dotnet build TrainingHub.slnx --configuration Release          # zero warnings, or it is a failure
dotnet test  TrainingHub.slnx --filter "FullyQualifiedName!~IntegrationTests"   # no Docker needed
dotnet test  TrainingHub.slnx                                  # everything; needs Docker
./scripts/generate-clients.sh                                  # after any change to the API surface
./scripts/start-dependencies.sh                                # the 4 dependencies alone; hosts run from the IDE
docker compose --profile full up -d --build                    # the whole stack: 4 dependencies, 3 hosts
```

A migration is generated per context, against the context that changed — `TrainingContext` in the
Catalog's infrastructure, `SchedulingDbContext` in Scheduling's:

```bash
dotnet ef migrations add <Name> --context SchedulingDbContext \
  --project src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure \
  --startup-project src/DDD/TrainingHub.DDD.Host
```

The bare `docker compose up` starts the four dependencies alone — SQL Server, SeaweedFS, Mailpit and
the Aspire Dashboard — because the hosts sit behind the `full` profile (ADR 0075). The BFF container
needs the developer's certificate at `docker/https/traininghub.pfx`, one `dotnet dev-certs` command
given in the README, because its `__Host-` cookie is never stored over plain HTTP.

## Traps that cost a CI round-trip

- **An incremental build skips analyzers.** A local "0 warnings" on a project MSBuild considers up to
  date proves nothing: delete every `bin/` and `obj/`, then rebuild in Release.
  `TreatWarningsAsErrors` and `EnforceCodeStyleInBuild` are on, so an unused `using` (IDE0005), a
  public member without XML documentation (CS1591) or a MudBlazor analyzer finding is an error.
- **The integration suites need Docker.** Without it, run the filtered command and say which suites
  did not run. Never report a suite green that never started.
- **SonarQube Cloud gates the new code: at least 80% coverage and at most 3% duplication**, measured
  over every suite, the integration suites included (ADR 0017, ADR 0049). A new screen needs its bUnit
  tests; the layered controllers are covered only by the TestKit's integration tests, so a measure
  taken without Docker understates them.
- **Where SonarQube and this repository's ruleset disagree, the ruleset wins.** Act on a finding when
  it names a real defect, never to make a rule `.editorconfig` deliberately allows stop reporting;
  every demotion there carries its reason (`EveryDemotedRule_SaysWhyItWasDemoted`). S6966, which asks
  for `await Result.SuccessAsync()` where an asynchronous method answers `Result.Success()`, is a
  false positive: a `Result` is built in memory, and there is nothing to await.
- **Both hosts publish the same operations.** Every endpoint is written twice, in
  `src/DDD/<Context>/TrainingHub.DDD.<Context>.Api/` and
  `src/DDDWithCqrs/<Context>/TrainingHub.DDDWithCqrs.<Context>.Api/`
  (`BothHosts_PublishTheSameOperations`).
- **The README's mermaid graph is compared edge by edge with the project references**: a changed
  `ProjectReference` updates the diagram in the same commit.
- **Every NuGet version lives in `Directory.Packages.props`**, with the comment that file's convention
  requires; a `PackageReference` never carries `Version` (`NoProject_PinsItsOwnPackageVersion`).
- **Never set `RootNamespace` or `AssemblyName`.** A namespace is the project's name followed by its
  folders (`EveryNamespace_AgreesWithItsFolder`).
- **`src/TrainingHub.GeneratedClients/Clients.Generated.cs` is generated.** Regenerate it; never edit it.
- **A kind of file the repository has not held before is declared read or unread** by the spelling
  rule, with its reason, in the commit that adds it
  (`EveryFileThisRepositoryHolds_IsEitherReadOrDeclaredUnread`, ADR 0066).

## Architecture

- **A file belongs to a layer no context owns when it compiles without a type of any context.** A
  project that names no context references none, and one context never references another (ADR 0109,
  `NoGenericSharedProject_ReferencesABoundedContext`, `NoBoundedContext_ReferencesAnother`).
- **Only a host starts a process, and it registers nothing itself.** A `*.<Context>.Api` project is a
  class library, never the web SDK or a `Program.cs`, and publishes one call, `Add<Context>Module`.
  The one exception is `AddMediator`, which a source generator keeps where the process starts
  (ADR 0110, `OnlyTheHostOfAStack_StartsAProcess`, `NoHost_RegistersAServiceItself`).
- **A service is registered by the project that declares it**, in one `Add<Context><Layer>` method in
  that layer's `Extensions/` folder (the CQRS Catalog's infrastructure publishes `AddCatalogDispatchers`,
  because the shared one already holds `AddCatalogInfrastructure`). The module calls each layer's method and registers only what the
  API layer declares; a layer with nothing to register publishes no empty method (ADR 0111,
  `NoModule_RegistersAServiceOfAnotherLayer`).
- **`UserId` is the kernel's**, and no context declares an account identifier of its own (ADR 0112,
  `TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse`). **A trainer is not an account**:
  Scheduling names one with a `TrainerId` of its own whose value is the Catalog's, and `UserId` is for
  an account that acts (ADR 0120, `NoSchedulingType_NamesATrainerByAnAccount`).
- **A Scheduling use case commits through `ISchedulingUnitOfWork`**, never the bare `IUnitOfWork`,
  which is the Catalog's, and no foreign key leaves a schema (ADR 0114,
  `NoSchedulingType_AsksForTheBareUnitOfWork`).
- **A value object is mapped by its shape.** One scalar converts; several flatten as a complex
  property; a collection of flat values is a JSON complex collection; a value object made of value
  objects is one JSON document, written from a private `Stored*` record and rebuilt through the
  domain's factories with `StoredValue.Read`. Never a parameterless constructor for EF Core, never
  `OwnsOne` or `OwnsMany`, never a serialized domain type (ADR 0032, ADR 0107, ADR 0115,
  `EveryStoredDocument_IsRebuiltThroughTheDomainsFactories`).
- **One context asks another through a port no context owns**, declared in
  `TrainingHub.Shared.Application/Queries/`, speaking `Guid`, answering a fact rather than a decision,
  and answered by exactly one adapter in the context that owns the fact (ADR 0116,
  `EveryQuestionAskedAcrossContexts_IsAnsweredByExactlyOneAdapter`). When the fact feeds a rule of an
  aggregate, the aggregate asks a port declared beside it, whose adapter passes the question on
  (ADR 0119, `TheOfferOfATraining_ReachesTheSessionThroughAPortOfItsOwn`). Never read another
  context's tables. A policy another context borrows is named in `Shared.Api`, such as
  `ActiveTrainerPolicy`, and still decided by the context that owns the state.
- **A domain event stays in the transaction; an integration event leaves through the outbox.** Domain
  events are dispatched inside the unit of work, so a handler's writes commit with the change, and no
  handler commits (ADR 0002, `NoDomainEventHandler_Commits`). An integration event is a fact, not an
  intent: a sealed record of primitives with a stable name, one case of a closed set routed at compile
  time, delivered once per consumer by the workers each host runs, one per outbox (ADR 0024,
  ADR 0025, ADR 0034, ADR 0102). **Each context stages its facts in an outbox of its own**, and a handler
  names the unit of work whose save commits the fact: `IIntegrationEventPublisher<IUnitOfWork>` in
  the Catalog, `IIntegrationEventPublisher<ISchedulingUnitOfWork>` in Scheduling. A fact carries a
  cause or a reason, never a confidential note (ADR 0132,
  `EveryPublisher_NamesTheUnitOfWorkOfItsContext`, `NoFact_CarriesAConfidentialNote`).
- **Both hosts page with the kernel's `PageRequest` and `PagedResult` over the same total order**: the
  CQRS handler projects columns, the layered service asks the repository a named question
  (ADR 0001, ADR 0029).

## Domain

The domain is a rich model: business concepts, rules and state transitions belong in the
domain objects responsible for them. Prefer explicit domain semantics over primitive values
and anemic objects, without introducing abstractions that have no business meaning.

### Modeling concepts and avoiding Primitive Obsession

- **Model business concepts explicitly.** Before using `string`, `int`, `decimal`, `Guid`,
  `DateTimeOffset` or `bool` for a domain property or parameter, consider whether the value
  represents a distinct business concept with its own meaning, constraints, equality or behavior.
  When it does, model it as a Value Object or a typed identifier rather than passing the primitive
  throughout the domain.
- **Aggregates accept Value Objects and typed identifiers**, never a `string`, a `Guid` or an
  object shaped like an HTTP request (ADR 0044). Apply this at the domain boundary; do not
  mechanically wrap every primitive or override an explicit architectural decision that requires
  a primitive at an integration or infrastructure boundary.
- A Value Object must earn its abstraction: it should express domain meaning, protect an invariant,
  provide domain behavior, or give a meaningful value-based equality contract. Do not create
  wrappers that merely rename a primitive without adding semantics.
- Prefer existing shared or context-specific Value Objects and typed identifiers when they already
  express the concept. Do not create competing types for the same concept without a deliberate
  domain distinction.
- Keep transport contracts, persistence representations and external integration formats at their
  respective boundaries. Convert them to domain concepts at the boundary rather than allowing
  HTTP or persistence-shaped objects into the domain.

### Value Objects and validation

- **Constructors are private.** A Value Object is built through a factory that can refuse,
  answering `Result<T>`. Follow the existing domain result conventions; do not introduce a
  second validation or error-handling pattern.
- A Value Object owns the rules that determine whether its own value is valid. Validate once,
  at creation, and make invalid instances impossible to obtain through its public API.
- Value Objects are immutable after creation. Expose the value through read-only members and do
  not provide public setters or mutation methods.
- Use value-based equality. Choose the C# representation and equality implementation that fit
  the existing codebase and EF Core mapping decisions; do not assume that every Value Object
  must be a `record`.
- Put behavior on a Value Object when that behavior naturally belongs to the represented value
  (for example, a meaningful comparison, calculation or transformation). Do not turn it into a
  dumping ground for rules that belong to an Entity or Aggregate.
- Do not repeat a Value Object's validation in an Aggregate, application service, controller or
  validator. Boundary validation may provide useful feedback, but the domain remains authoritative
  and must protect its own invariants.

### Entity and Aggregate creation and encapsulation

- Entity and Aggregate creation must be controlled so that mandatory invariants hold before the
  object becomes observable. Follow the repository's private-constructor and factory conventions.
- A factory that can refuse answers `Result<T>`. A factory answers the Aggregate itself when it
  cannot refuse, and an entity answers through its root (ADR 0130, `NoBehaviorOfAnAggregate_AnswersNothing`).
- Avoid public setters and unrestricted mutation. Expose explicit methods that express business
  intent and enforce the rules for each state transition.
- Keep mutable collections private. Expose read-only views and provide Aggregate methods for
  adding, removing or changing their contents; callers must not be able to bypass invariants by
  mutating a collection directly.
- Do not duplicate initialization or business validation across constructors, factories,
  application services or multiple aggregates. Give each invariant one clear owner.
- Do not introduce a factory, builder or generic abstraction when the existing factory or
  Aggregate method already provides controlled creation.

### Where business invariants belong

- **Value Objects** enforce constraints on the value they represent.
- **Entities** enforce rules about their own identity, state and lifecycle.
- **Aggregate Roots** enforce invariants that must hold across the Aggregate and guard all
  changes to its internal Entities and collections.
- **Domain Services** hold domain operations that genuinely do not belong to one Entity or
  Aggregate, following the recorded conventions below.
- Do not move an Aggregate-wide rule into a Value Object merely to make the Value Object appear
  richer. Conversely, do not make an Aggregate repeat a value-level rule already guaranteed by
  a Value Object.
- Business rules must not be scattered across controllers, HTTP validators, application services
  or infrastructure. Application and boundary layers may orchestrate, translate and provide
  early feedback; the domain owns the authoritative business decision.

### Rich domain behavior and existing conventions

- Prefer behavior-rich domain objects over anemic models. A business operation should be expressed
  as a method on the domain object that owns the rule, rather than external code manipulating its
  state.
- A behavior that changes an aggregate answers `Result`, or `Task<Result>` when it asks a port,
  even when nothing can refuse it today; never `void`. Every caller matches on the answer and saves on
  success; inside the domain a second change is chained with `Bind`, never `Tap`. A factory answers
  the aggregate itself when it cannot refuse, and an entity answers through its root (ADR 0130,
  `NoBehaviorOfAnAggregate_AnswersNothing`).
- **A class is sealed unless inheritance is a decision** (ADR 0014), and a base whose cases the code
  already knows is `closed` — `Result`, `IntegrationEvent` — so a switch over it names every case
  instead of ending in a discard (ADR 0101).
- **`Result` exposes no `IsSuccess` and no `Value`**: use `Match`, `MatchAsync`, `Bind`, `Switch`
  (`Result_OffersNoUncheckedWayIn`).
- **An aggregate answers whether a change was allowed; it is not a way of reading state**
  (`NoAggregate_ReturnsData`). The one pinned exception is a boolean question wearing a domain
  specification, `Training.IsOwnedBy` (ADR 0028).
- **A specification names a business rule, or it does not exist**: declared beside its aggregate, one
  expression answering in memory and as a query criterion. Repositories expose named questions and
  never take one (ADR 0028, `NoRepositoryContract_TakesASpecification`).
- **A rule an aggregate cannot settle alone comes to it through a port declared beside it**, such as
  `IUniquenessTitleChecker`: the port answers the fact, the aggregate decides (ADR 0030). A decision
  with no home at all is a recorded domain service: static, stateless, named `*DomainService` in
  full, taking the ports that answer a fact or the aggregates it changes together, which the use case
  loads and saves (ADR 0036, ADR 0117, ADR 0127, `EveryDomainService_ExistsByRecord`).
- **The domain is handed the present instant and never reads a clock.** A behavior whose rule depends
  on the time takes a `DateTimeOffset now`, which the application layer reads once per use case
  (ADR 0113, `NoDomainType_ReadsAClock`).
- **Each aggregate owns the error codes it raises**, prefixed with its own name, such as
  `Trainer.PhotoTooLarge` (ADR 0015); `ErrorCodes.Validation` belongs to the FluentValidation pipeline
  alone (ADR 0016).
- **A local variable that holds a `Result` is named `result`, or a name that ends in `Result`** and
  says what was asked, such as `erasureResult`; never a participle such as `changed`, which reads as
  a fact where the variable may hold a refusal (ADR 0131, `EveryLocalHoldingAResult_SaysResultInItsName`).

### Domain modeling checklist

When creating or changing domain code:

1. Read the relevant functional rules, ADRs, architecture tests and `traininghub-domain` Skill.
2. Identify the business concepts, their constraints, lifecycle and invariants before choosing types.
3. Evaluate whether each meaningful primitive should be a Value Object or typed identifier; record
   why a primitive remains when the choice is not obvious.
4. Assign each invariant to the Value Object, Entity, Aggregate Root or Domain Service that owns it.
5. Design controlled creation and explicit state transitions using the established `Result<T>` pattern.
6. Check that validation and initialization are not duplicated across layers or domain objects.
7. Test valid creation, refused creation, boundary values and every important state transition.
8. Verify that callers cannot bypass invariants through setters, constructors or exposed collections.
9. Preserve the context boundaries, persistence mapping rules and all accepted ADRs.

Do not apply these guidelines mechanically. Prefer the smallest model that expresses the business
language clearly and makes invalid states difficult or impossible to represent. Where an existing
ADR prescribes a specific representation or boundary contract, that decision takes precedence until
a new ADR changes it.

## Use cases, in both stacks

- **The layered stack separates commands from queries by the verb a use case begins with.** A
  creation verb (`Create`, `Enroll`, `Plan`, a closed list) answers `Result<Guid>`, the identifier the
  domain minted; a retrieval verb answers a value; every other verb answers a bare `Result`, and the
  controller reads back what it changed (ADR 0129, `EveryLayeredUseCase_AnswersWhatItsVerbSays`). Its
  services take a `*Request` and answer a `*Dto`.
- **A CQRS command answers a bare `Result`**, and carries its own identifier when it creates; what
  changed is read back with a query (`EveryCommand_AnswersWithABareResult`). A query never changes
  state and answers a `*Dto`. Command handlers live in the application layer, query handlers in
  infrastructure, with one folder per use case and a validator beside every message that carries
  something to refuse. A controller names no command or query: `HttpToApplicationMappings` builds
  them.
- **A query is named for what it retrieves and what scopes it**, so that a reader need not open the
  file: a retrieval verb (`Get`, `Search`, `Retrieve`, `List`, `Find`), what is retrieved, then the
  criterion as `ByX`, such as `GetTrainingsByStatusQuery`, even when the caller supplies it
  (`GetTrainingsByCurrentTrainerQuery`). `ById` only where the identifier is that of the thing just
  named; paging is not a criterion; a search is its own, so `SearchCatalogQuery` takes no `ByX`. A
  read port such as `ICatalogDetailQuery` is not a message and keeps its name (ADR 0081,
  `EveryQuery_IsNamedForWhatItRetrieves`).
- **A message whose criterion is its caller says `Current`** and carries no identifier, such as
  `EditCurrentTrainerCommand`; a message that carries an identifier never says it (ADR 0086,
  `EveryMessageActingForItsCaller_SaysCurrent`).
- **An event handler is named `{Reaction}When{Event}Handler`**, the event's full type name embedded:
  `DeleteTrainingWhenTrainerDeletedDomainEventHandler` (ADR 0087,
  `EveryHandler_IsNamedForTheEventItHandles`).
- **Every identifier a command or query carries is refused empty by its own validator**, even where
  the HTTP contract already refuses it (ADR 0046,
  `EveryIdentifierAMessageCarries_IsRefusedEmptyByItsValidator`).
- **A use case decides whose session it is before it changes it**, and answers somebody else's as not
  found (ADR 0122, `NoUseCase_LoadsASessionPastTheOwnershipGuard`). A training's ownership is decided
  at the boundary by `TrainingOwnerPolicy`, whose refusal is answered as not found too: a requirement
  of ownership carries `IOwnershipRequirement` (ADR 0152, `EveryRequirementOfOwnership_IsAnsweredAsNotFound`).
- **An owner deletes only a training they have withdrawn**, through `Training.MarkForDeletion`; only
  the erasure of its trainer calls `Training.EraseWithItsTrainer`, which refuses nothing (ADR 0151,
  `NoCode_ErasesATrainingButTheErasureOfItsTrainer`).

## HTTP boundary

- **The published contracts are `*HttpRequest` and `*HttpResponse`**, under the `Contracts/` folder
  of the API library that owns them: `TrainingHub.Shared.Api` for what no context owns,
  `TrainingHub.Shared.<Context>.Api` for each context's. No controller names a command, a query or an
  application DTO, and no inner layer names a contract (`NoInnerLayer_NamesAnHttpContract`).
- **The qualifier says which boundary a type belongs to.** `EditTrainerHttpRequest` is what a client
  sends; `TrainerEditionRequest` is what the layered application accepts. Both end in `Request`, so no
  rule may place a type by that suffix (ADR 0048,
  `EveryLayeredServiceSignature_SaysWhichBoundaryItIsOn`,
  `NoInnerLayer_DeclaresATypeNamedForTheTransport`).
- **Every controller derives from one of the shared bases.** An anonymous one derives from
  `AnonymousControllerBase`, and the BFF forwards exactly those paths without a token (ADR 0062,
  `EveryController_DerivesFromOneOfTheSixSharedBases`,
  `TheProxysAnonymousPaths_AreExactlyTheApisAnonymousControllers`).
- **Every failure leaves as RFC 7807 Problem Details**, with the domain codes under `domainErrors`
  (ADR 0004, ADR 0012).
- **Every action declares the statuses it can answer, and every route identifier is constrained**
  (`{trainingId:guid}`); a creation answers 201 with the address of what was created (ADR 0011,
  `EveryAction_DeclaresWhatItCanAnswer`, `EveryIdentifierInARoute_IsConstrained`).

## Localization

- **The words live in `src/TrainingHub.Translations`**, neutral English with `fr` and `ru` beside it,
  and that project references nothing; no inner circle references it (ADR 0088,
  `NoInnerCircle_ReferencesTheTranslations`). The domain authors codes; sentences are the boundary's.
- **A word between the tags of a `.razor` is a red build** (`NoScreen_ShowsAWordItDidNotAskFor`).
  Each surface reads whole sentences from its own resource family, and a new screen ships its words
  in the three languages from its first commit (ADR 0089). A key a source file asks for exists in its
  family (`EveryKeyAScreenAsks_ExistsInItsFamily`), and a culture file carries exactly the neutral
  file's keys (`EveryCultureResource_CarriesExactlyTheDefaultsKeys`).
- **An email is composed through `INotificationComposer`**, whose adapter sits in
  `Shared.Infrastructure/Email/`, the one corner of the infrastructure that reads the translations,
  **in its recipient's language, read where their address is read** (ADR 0090, ADR 0091,
  `EveryNotice_ReadsItsLanguageWhereItReadsItsAddress`).
- **The culture is resolved once, by the BFF** — the culture cookie, then `Accept-Language`, then
  English — and restated to the API, which reads the header alone; never resolve it a second time
  (ADR 0088, ADR 0100, `BothApiHosts_ResolveTheSameCulture`).
- **The account doors read their sentences from `AccountResources`**, Identity's refusals included
  through `LocalizedIdentityErrorDescriber`, and no application layer reads the culture of the
  request: a notice's language is the one its account recorded (ADR 0158,
  `EveryAccountSentence_IsReadFromTheAccountFamily`, `NoApplicationLayer_ReadsTheCultureOfTheRequest`).
- **The problem funnel translates per entry**: a `domainErrors[].errorCode` found in
  `DomainErrorResources` answers the culture's sentence, and a miss passes the domain's own sentence
  through (ADR 0089, `EveryDomainErrorKey_IsACodeTheDomainRaises`).
- Adding a language means growing `SupportedLanguages`, adding its resx beside every neutral file, and
  declaring its compound extension unread in `AmericanSpellingRules`.

## Observability

- **Only the telemetry seam touches OpenTelemetry**: `AddApiTelemetry` in `Shared.Api`, called by both
  API hosts, and the BFF's own `Telemetry/` corner. Everything else speaks the BCL's `ActivitySource`
  and `Meter` (ADR 0095, `OnlyTheTelemetrySeam_TouchesOpenTelemetry`). A blank
  `Telemetry:OtlpEndpoint` registers nothing, which is what CI and the test factories run under.
- **The instrumentation names are a contract**, and every metric tag comes from a set the code
  closes: never an identifier, an address, a URL or a localized sentence (ADR 0096,
  `TheInstrumentationNames_AreTheRecordedOnes`). The CQRS host's `TelemetryPipelineBehavior` traces
  commands and queries; handlers carry no telemetry of their own.
- **Each outbox delivery is a new root span linked to the trace that committed the fact**, never its
  child (ADR 0097, `TheOutboxEnvelope_CarriesItsProducersTraceContext`).

## C# style

The build enforces the style, so match what is there rather than normalizing it.

- **Both member forms are deliberate**: a block where there is a guard clause, an arrow where the
  member is one expression. Do not convert one into the other. Properties, indexers and accessors
  must use expression bodies.
- **Primary constructors for injected dependencies** — controllers, handlers, adapters — and ordinary
  constructors elsewhere; IDE0290 is a suggestion on purpose.
- File-scoped namespaces, `var`, Allman braces, and the analyzer severities `.editorconfig` sets:
  those at warning or error are enforced at build time, and the rest are demoted with their reason
  (ADR 0019, ADR 0020).
- An example written in a document follows the same rules: a complete member rather than a fragment.

## Tests

- Behavior changed → unit tests. A screen changed → bUnit tests in
  `tests/TrainingHub.Blazor.Client.Tests`.
- API behavior changed → an integration test in
  `tests/Catalog/TrainingHub.Shared.Catalog.Api.TestKit/`, which both hosts' suites run. Scheduling's
  HTTP facts live there too and speak JSON rather than its contract types, because the kit is the
  Catalog's and one context never references another.
- Assertions are AwesomeAssertions; `Assert.*` is refused (ADR 0007, `NoTest_CallsXunitAssert`).
- An architectural decision → a rule carrying
  `[ArchitectureRule("NNNN", "the decision in the record's own words")]`. Before trusting it, break
  what it defends with a change that compiles, and watch it fail: a rule that has never failed has
  never been shown to check anything.

## Documentation

- **A new decision is a record, its row in the index, and a rule that defends it**, or an entry in
  `Traceability/UnguardedRecords.cs` saying why no rule can (ADR 0013). The `traininghub-adr` skill
  is the checklist.
- **A merged record is never rewritten**; only its status line changes. A changed decision is a new
  record that amends or supersedes it, and both records say so (ADR 0039,
  `EveryAmendment_IsDeclaredByBothRecords`).
- **A business rule lives in `docs/functional/`**, with an identifier it keeps for life, a status
  that says what master does, and the records and tests that back it. A change to the rule changes
  its row in the same commit; a cited test or record that no longer exists fails the build
  (ADR 0134, `EveryTestTheFunctionalRulesCite_Exists`).
- **The README changes with a convention, a workflow or the project graph**, and a module's README
  changes with its module.
- **A sentence that counts, enumerates or denies something about the code is a row of a ledger** in
  `DocumentationRules`: `CountedClaims` (ADR 0038), `NamedLists` (ADR 0041) or `ClaimsOfAbsence`
  (ADR 0092). Each row anchors on the words around its claim, so rewording a guarded sentence fails
  the build: change the number or the list, and nothing else. The map above is guarded that way.
- **American English, everywhere** — identifiers, comments, messages, documents, test names, commits
  and pull requests (ADR 0064, `EveryWordThisRepositoryWrites_UsesAmericanSpelling`): `-ize`, `-yze`,
  `-or`, `-er`, `-se` and `-og` endings, `canceled`, `modeling`, `enrollment`, `fulfill`, `judgment`,
  `gray`. The dictionary in `AmericanSpellingRules.cs` is the complete list, and a word it does not know
  yet is added in the commit that needs it.
- **What is exempt is exempt by name** (ADR 0066). A name from outside the repository keeps its
  spelling (`Color`, `IPipelineBehavior`); the records merged before ADR 0064 keep theirs; every file
  the rule leaves unread is declared in `AmericanSpellingRules` with its reason. A vendored skill's
  `SKILL.md` is one of them, recognized by the `LICENSE.txt` beside it.

## Git and GitHub

### Language

**Everything written for Git or GitHub is in English, every word of it**: a commit's subject, body
and trailers; a pull request's title, headings and description, its tables, quoted output and code
comments included; every comment, review, reply and branch name. The conversation is the one
exception: answer the user in the language they wrote in.

### Commits

- **A short imperative title in the Linux-kernel style**, never a Conventional Commits prefix
  (`feat:`, `fix:`, `chore:`), then a blank line and a body: the main changes and why, enough that
  the history alone explains them.
- **Exactly one co-author, and it is Claude**: an AI-assisted commit always keeps its
  `Co-Authored-By` trailer, and never gains a second one.
- **No Claude session reference, anywhere**: no `Claude-Session` trailer and no session URL
  (`claude.ai/code/session_…`), in a commit or in anything committed. Whatever a tool or a harness
  suggests appending, this rule wins. Check the message and the staged diff before every commit.
- **The author and the committer are the same identity**, the repository's own. A squashing amend
  takes the committer from `git config`, so set both, then check that the log prints one line twice:

```bash
GIT_COMMITTER_NAME="<the author's name>" GIT_COMMITTER_EMAIL="<the author's address>" \
  git commit --amend --no-edit --author="<the author's name> <the author's address>"
git log -1 --format='%an <%ae>%n%cn <%ce>'
```

### Pull requests

- **Pushing a `claude/*` branch means opening its pull request** against the default branch, without
  asking: one per branch, updated by every later push, its description rewritten to describe what the
  branch now holds. A merged pull request is finished; follow-up work restarts the branch from the
  default branch and opens a new one. Opening is not following: do not subscribe, poll checks or
  schedule a check-in unless asked.
- **The description** opens with `## Why` and `## What changes`, adds a section only when the change
  needs one (a cost, a choice left as it was, the SonarQube findings), and ends with
  `## Verification`: the build, every suite that ran, every suite that could not and why, and how
  each new rule was made to fail. It carries no session reference either, not in its title, its
  description, a comment or a review; a plain *Generated with Claude Code* line may close it.
- **A pull request Claude Code owns carries one commit**, and every push leaves it at one: fetch,
  then `git reset --soft $(git merge-base HEAD origin/master)`, commit the whole change under a
  rewritten message, and push with `--force-with-lease=<branch>:<sha>`, never a bare `--force`.
  Fetching first matters: CI commits the regenerated client to the branch, and a squash computed
  from a stale view deletes it. `git log --oneline origin/master..HEAD` then prints one line.
- **Only a branch Claude Code owns, and only before review.** Never rewrite a branch anyone else pushes
  to. Once a reviewer has commented, add commits instead: the squash merge delivers one commit to
  `master` either way.

## Before calling it done

- Clean Release build, zero warnings.
- Every suite you could run passes; name the ones you could not run and why.
- No dead code, no comment describing something that is no longer true.
- Documentation and implementation agree.
