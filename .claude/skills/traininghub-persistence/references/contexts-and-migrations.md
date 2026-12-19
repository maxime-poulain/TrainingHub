# Contexts, schemas, units of work and migrations

Whose session maps a table, where the table lives, what commits it and how its schema changes.
Decided by ADR 0114, with ADR 0003, ADR 0040, ADR 0045, ADR 0099 and ADR 0109. Each line names the
file or rule that holds the real answer.

## Contents

1. The map
2. Registering a context
3. The unit of work
4. Across two contexts
5. Generating a migration
6. Reading a migration before keeping it
7. When migrations are applied
8. A new bounded context

## 1. The map

Each bounded context persists through a context, a schema and a unit of work of its own, in the one
database every context shares.

| Owner | Context | Schema | Unit of work | Project under `src/Shared/` |
|---|---|---|---|---|
| Catalog | `TrainingContext` | default | `IUnitOfWork` | `Catalog/TrainingHub.Shared.Catalog.Infrastructure` |
| Scheduling | `SchedulingDbContext` | `scheduling` | `ISchedulingUnitOfWork` | `Scheduling/TrainingHub.Shared.Scheduling.Infrastructure` |
| Identity | `TrainingIdentityDbContext` | default | Identity's own stores | `TrainingHub.Shared.Infrastructure/ThirdParty/Identity` |

- Each bounded context holds an outbox of its own (`modelBuilder.ApplyOutbox()`), in its own schema, and is
  registered with `AddOutbox<TContext, TUnitOfWork>`; a handler stages a fact through
  `IIntegrationEventPublisher<TUnitOfWork>`, naming the unit of work whose save commits it
  (ADR 0132, `EveryBoundedContext_MapsAnOutboxOfItsOwn`, `EveryPublisher_NamesTheUnitOfWorkOfItsContext`).
- `TrainingContext` also holds the search index's tables. It keeps its name and the default schema;
  moving the Catalog into a `catalog` schema is a change of its own with its own record.
- Every context binds the same connection string, `ConnectionStrings:TrainingContext`. A second
  database would turn a transaction across two contexts into a distributed one.
- **No foreign key leaves a schema.** A session names its training and its trainer by value, with
  Scheduling's own `TrainingId` and `TrainerId`. Whether that training exists is a fact of the
  Catalog, asked through a port (ADR 0116, ADR 0119), never enforced by a constraint and never read
  with a join into another context's tables.
- A context's project never references another context's domain (`NoBoundedContext_ReferencesAnother`).

## 2. Registering a context

`AddMigratedDbContext<TContext>` is the only way a context is registered. It adds the context and
its entry in the registry the start-up step and the readiness probes walk; a bare `AddDbContext`
would be migrated by nobody and reported by no probe
(`EveryContext_IsRegisteredWhereTheMigrationStepCanSeeIt`).

`SchedulingServiceCollectionExtensions.AddSchedulingInfrastructure` is the model to copy:

- `UseSqlServer` on the shared connection string, with
  `MigrationsHistoryTable(HistoryRepository.DefaultTableName, SchedulingDbContext.Schema)` so the
  context's ledger lives in its schema;
- the two interceptors each bounded context's session carries, `DomainEventInterceptor` and
  `AuditableEntitiesInterceptor` (Identity's context carries neither);
- `EnableSensitiveDataLogging` in Development only.

The context itself declares `public const string Schema`, calls `HasDefaultSchema(Schema)` and
`ApplyConfigurationsFromAssembly`. `TheSchedulingModel_LivesInItsOwnSchema` reads both halves.

## 3. The unit of work

- A Scheduling use case commits through `ISchedulingUnitOfWork`. It extends the kernel's
  `IUnitOfWork` and adds nothing; the type says which session is saved. Asking for the bare
  `IUnitOfWork` in a host that serves both contexts resolves the Catalog's and saves nothing the
  use case staged (`NoSchedulingType_AsksForTheBareUnitOfWork`).
- Every unit of work makes the same save, `SaveChangesAsUnitOfWorkAsync`: a lost race leaves as
  `ConcurrencyConflictException` and a duplicate key (SQL Server 2601 or 2627) as
  `UniqueConstraintViolationException`. Never call `SaveChangesAsync` on a context from a
  repository or a handler, and never let a provider exception reach the application layer.
- Domain reactions run inside the save and commit with it; an integration fact is written to the
  outbox in the same save and delivered after the commit (ADR 0002). An interceptor, a repository
  and the outbox processor never send anything themselves.

## 4. Across two contexts

One scope holds two sessions. Committing both atomically takes an ambient transaction, as
registration does across the Identity account and the outbox in the Catalog's context (ADR 0040,
ADR 0126, `Registration_RunsInOneAmbientTransaction`), and as an account's erasure does across the
trainer, their trainings and the account (ADR 0085, `TheErasure_RunsInOneAmbientTransaction`). It stays a local transaction only because every
context shares one database. The other way two contexts stay consistent is a fact delivered
through the outbox and answered by a consumer in the context that reacts, as Scheduling does for
what happens to a training or a trainer (ADR 0118).

## 5. Generating a migration

One context at a time, naming the context, its project and a host:

```
dotnet ef migrations add <Name> --context SchedulingDbContext --project src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure --startup-project src/DDD/TrainingHub.DDD.Host
```

The Catalog's follows the same pattern with `--context TrainingContext` and
`--project src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure`.

- `dotnet ef` boots the host in the Development environment, so it reads the host's
  `appsettings.Development.json`, then its git-ignored `appsettings.Local.json`, which wins: a
  local connection string other than the committed one goes there (ADR 0035).
- Name the migration for what it does in the domain's words, as its siblings are named:
  `PriceASession`, `RecordWhyASessionWasCanceled`, `StoreTopicsAsAValueCollection`.
- The files land in the context's own `ThirdParty/EfCore/Migrations/`. A Scheduling change touches
  no file of the Catalog; if the tool wrote one elsewhere, the `--context` was wrong.
- Keep the snapshot and the designer exactly as the tool wrote them. `Migrations/` is declared
  generated code in `.editorconfig`, so nothing there is restyled to satisfy an analyzer.
- Scaffolding uses the design-time model. If SQL Server is unavailable, still try generating
  the migration with the SDK and EF tool. Report any tooling failure separately from the
  database checks you could not run. Never write the snapshot by hand.

## 6. Reading a migration before keeping it

- **Data first.** A scaffolded migration that drops a table or a column drops what it held. When
  the change moves data, write `Up` by hand to add, copy, then drop, and `Down` to do the reverse.
  `StoreTopicsAsAValueCollection` is the model: `FOR JSON PATH` forward, `OPENJSON` back, and a test
  that migrates in both directions against SQL Server.
- **A mapping change that must not move the schema** is proven by a probe: generate a migration
  against the changed model, check that it is empty, and delete it (ADR 0032's verification).
- **The model and its migrations agree on every build.** `TheModel_IsTheOneItsMigrationsDescribe`
  asks `HasPendingModelChanges()` for each context; a configuration changed without its migration
  fails there.
- **A changed storage shape is a schema change nobody detects.** Editing a `Stored*` record needs a
  migration that rewrites the documents already stored, with `JSON_VALUE` and `OPENJSON`.
- **A rule the database must hold under concurrency is an index in the model**, declared in the
  configuration (ADR 0099), not SQL written only in a migration.
- A `Down` that loses data says so in a comment.

## 7. When migrations are applied

- On startup in Development only. Everywhere else the host applies nothing, logs the pending
  migrations of every registered context by name, and the schema is brought up to date out of band
  (ADR 0003, `MigrationsAreApplied_InDevelopmentOnly`).
- `/health/ready` fails while any context has a pending migration, and goes green without a restart
  once it is applied (ADR 0045, `Readiness_AnswersForThePendingMigrations`).
- Never add a `Migrate()` or `EnsureCreated()` call to production code to make something work.
  `EnsureCreated` belongs to the SQLite test stores, which build their schema from the model.

## 8. A new bounded context

A third context gets, in its own `TrainingHub.Shared.<Context>.Infrastructure` project: a
`DbContext` with a `Schema` constant, the history table in that schema, registration through
`AddMigratedDbContext`, a unit of work interface of its own extending `IUnitOfWork` and declared
at the root of its domain project, as `ISchedulingUnitOfWork` is, its own `Migrations` folder, and test suites of its own that do not
reference another context's test kit. Record the decision; ADR 0114 is the precedent to cite.
