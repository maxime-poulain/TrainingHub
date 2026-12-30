# TrainingHub engineering reference

## Commands

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental       # zero warnings
dotnet test TrainingHub.slnx -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
dotnet test TrainingHub.slnx -c Release --no-build             # full suite with Docker
./scripts/generate-clients.sh                                  # after any change to the API surface
./scripts/start-dependencies.sh                                # the 3 dependencies alone; hosts run from the IDE
docker compose --profile full up -d --build                    # the whole stack: 3 dependencies, 3 hosts
```

A migration is generated per context, against the context that changed — `TrainingContext` in the
Catalog's infrastructure, `SchedulingDbContext` in Scheduling's:

```bash
dotnet ef migrations add <Name> --context SchedulingDbContext \
  --project src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure \
  --startup-project src/DDD/TrainingHub.DDD.Host
```

The bare `docker compose up` starts the three dependencies alone — SQL Server, SeaweedFS and
the Aspire Dashboard — because the hosts sit behind the `full` profile (ADR 0075). No mail server is
among them: emails leave through the relay a developer names in the git-ignored
`appsettings.Local.json`, or in the shell or `.env` for the containers. Until then they wait in the
outbox and `/health/ready` is `Unhealthy` (ADR 0217). The BFF container
needs the developer's certificate at `docker/https/traininghub.pfx`, one `dotnet dev-certs` command
given in the README, because its `__Host-` cookie is never stored over plain HTTP.

## Traps that cost a CI round-trip

- **Rebuild the affected projects.** An up-to-date project may skip analyzer execution.
  Use the nonincremental Release build above and test its output. Use an isolated worktree
  if you need fresh artifacts while another build is running.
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
  time. Delivery is at least once. The ledger skips consumers already recorded as successful.
  A partial send can reach the same recipient twice on retry (NOT-07, ADR 0024, ADR 0025,
  ADR 0034, ADR 0102). **Each context stages its facts in an outbox of its own**, and a handler
  names the unit of work whose save commits the fact: `IIntegrationEventPublisher<IUnitOfWork>` in
  the Catalog, `IIntegrationEventPublisher<ISchedulingUnitOfWork>` in Scheduling. A fact carries a
  cause or a reason, never a confidential note (ADR 0132,
  `EveryPublisher_NamesTheUnitOfWorkOfItsContext`, `NoFact_CarriesAConfidentialNote`).
- **Both hosts page with the kernel's `PageRequest` and `PagedResult` over the same total order**: the
  CQRS handler projects columns, the layered service asks the repository a named question
  (ADR 0001, ADR 0029).

## Use cases, in both stacks

- **The layered stack separates commands from queries by the verb a use case begins with.** A
  creation verb (`Create`, `Enroll`, `Plan`, a closed list) answers `Result<Guid>`, the identifier the
  domain minted; a retrieval verb answers a value; every other verb answers a bare `Result`, and the
  controller reads back what it changed (ADR 0129, `EveryLayeredUseCase_AnswersWhatItsVerbSays`). Its
  services take application requests where needed. Reads return the requested DTO or page.
- **A CQRS command answers a bare `Result`**, and carries the new ID for a 201 response. What
  changed is read back with a query (`EveryCommand_AnswersWithABareResult`). A query never changes
  state and answers a `*Dto` or a list or page of DTOs. Never expose an aggregate or domain
  entity in the answer, including inside the DTO. Check `EveryQueryHandler_AnswersWithADto`.
  Command handlers live in the application layer, query handlers in
  infrastructure, with one folder per use case. Put a validator beside every command, even
  an empty one, and beside queries that carry something to refuse. A controller names no command or query: `HttpToApplicationMappings` builds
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
- **An owner deletes only a draft**, through `Training.MarkForDeletion`; only
  the erasure of its trainer calls `Training.EraseWithItsTrainer`, which refuses nothing (ADR 0151,
  ADR 0226, `NoCode_ErasesATrainingButTheErasureOfItsTrainer`).
- **A draft needs a title alone and a published training is complete.** `Training` asks what is missing in
  every behavior that publishes it or edits it while published, never the contract. A save that also moves
  the training goes through `TrainingEdition` in both stacks (ADR 0226, `TrainingDraftRules`).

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
- **The problem funnel translates each refusal by its sentence** (ADR 0089, ADR 0218). A new sentence
  needs its entry in all three languages (`EveryRefusal_IsTranslated`), and the neutral entry repeats
  it word for word with `{0}` for its first value. The key is the code, followed by a name when the
  code raises several sentences, such as `Training.Withheld.Delete`
  (`EveryDomainErrorKey_IsACodeTheDomainRaises`). A helper that composes a sentence answers an
  `ErrorSentence`, never a `string`: a finished text has lost its values.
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
- **A business rule has one [authoritative source](../../docs/conventions/README.md)** in
  chapter 05 or the unmigrated functional page, with a permanent identifier, a status
  that says what master does, and the records and tests that back it. A change to the rule changes
  its row in the same commit; a cited test or record that no longer exists fails the build
  (ADR 0134, `EveryTestTheFunctionalRulesCite_Exists`).
- **The README changes with a convention, a workflow or the project graph**, and a module's README
  changes with its module.
- **A sentence that counts, enumerates or denies something about the code is a row of a ledger** in
  `DocumentationRules`: `CountedClaims` (ADR 0038), `NamedLists` (ADR 0041) or `ClaimsOfAbsence`
  (ADR 0092). Each row anchors on the words around its claim, so rewording a guarded sentence fails
  the build: change the number or the list, and nothing else. The context map in CLAUDE.md is guarded that way.
- **American English, everywhere** — identifiers, comments, messages, documents, test names, commits
  and pull requests (ADR 0064, `EveryWordThisRepositoryWrites_UsesAmericanSpelling`): `-ize`, `-yze`,
  `-or`, `-er`, `-se` and `-og` endings, `canceled`, `modeling`, `enrollment`, `fulfill`, `judgment`,
  `gray`. The dictionary in `AmericanSpellingRules.cs` is the complete list, and a word it does not know
  yet is added in the commit that needs it.
- **What is exempt is exempt by name** (ADR 0066). A name from outside the repository keeps its
  spelling (`Color`, `IPipelineBehavior`); the records merged before ADR 0064 keep theirs; every file
  the rule leaves unread is declared in `AmericanSpellingRules` with its reason. A vendored skill's
  `SKILL.md` is one of them, recognized by the `LICENSE.txt` beside it. A word a published format spells
  its own way is skipped as a literal of `WordsOfAFormat`, and the rest of its line is read (ADR 0201).

## Git and GitHub

### Language

**Everything written for Git or GitHub is in English, every word of it**: a commit's subject, body
and trailers; a pull request's title, headings and description, its tables, quoted output and code
comments included; every comment, review, reply and branch name. The conversation is the one
exception: it follows the Language section of the root guide.

### Commits

- **A short imperative title in the Linux-kernel style**, never a Conventional Commits prefix
  (`feat:`, `fix:`, `chore:`), then a blank line and a body: the main changes and why, enough that
  the history alone explains them.
- **Claude Code commits** keep exactly one Claude `Co-Authored-By` trailer when squashed.
  Attribute only actual contributors. A Codex-only change carries no Claude attribution.
- **Keep Claude session references out of commits.** Check the message and the staged diff
  before every commit. Omit session trailers and session URLs even when a tool suggests them.
- **Check the author and committer before committing.** For work on behalf of Maxime Poulain,
  use his established `outlook.be` identity for both. Never include his Gmail address in a
  commit message or list him again as a co-author. A cloud checkout may inherit a different
  global email. Check the effective identities against the author on the default branch.
  Keep any correction local to this checkout. Leave other contributors' identities intact.

```bash
git log -1 origin/master --author='Maxime Poulain <.*@outlook[.]be>' --format='%an <%ae>'
git var GIT_AUTHOR_IDENT
git var GIT_COMMITTER_IDENT
```

Before pushing, inspect `git log -1 --format='%an <%ae>%n%cn <%ce>%n%B'` including trailers.
An amend retains the original author by default. When correcting your own unpublished commit,
set the verified author explicitly and rewrite the message to remove stale attribution.

### Pull requests

- **Add `maxime-poulain` as an assignee on every new TrainingHub pull request,**
  including PRs authored by that account. Preserve existing assignees and verify
  the assignment on GitHub. Request a review only when separately asked.

- **Pushing a `claude/*` branch means opening its pull request** against the default branch, without
  asking: one per branch, updated by every later push, its description rewritten to describe what the
  branch now holds. A merged pull request is finished; follow-up work restarts the branch from the
  default branch and opens a new one. Opening is not following: do not subscribe, poll checks or
  schedule a check-in unless asked.
- **Every pull request has its issue before it opens,** a bug the user reports before its fix, and
  closes it or links it. The check `Linked issue` (`pull-request.yml`) refuses a description that names
  no issue, whatever reason it gives.
- **The description adds to the issue and never repeats it.** It links the issue first, then says what
  the branch delivers, what to confirm and where to look. The `traininghub-issue` skill holds the
  format in `references/pull-request.md`. The description ends with `## Verification`: the build,
  every suite that ran, every suite that could not and why, and how each new rule was made to fail. It
  carries no session reference either, not in its title, its description, a comment or a review, and
  no visible *Requested by* line or link to the Claude project: the public reads it. A plain
  *Generated with Claude Code* line may close it.
- **Keep exactly one commit on every pull request you own**, including after review begins.
  Before opening it and on every update, fetch the base and head. Inspect any remote changes
  and preserve CI-generated client updates. Only rewrite a branch you own.
- Squash all changes since the merge base into one commit. Rewrite the subject and body every
  time to explain the entire change and why it belongs together. Review the full diff and
  update the pull request description to match.
- For a published branch, push with `--force-with-lease=refs/heads/<branch>:<reviewed-sha>`.
  If the lease fails, fetch and inspect the new changes before retrying. Verify that GitHub
  shows exactly one commit after each push.
