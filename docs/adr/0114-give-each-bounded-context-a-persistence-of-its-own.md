# 0114 — Give each bounded context a persistence of its own, in the one database

- **Status:** Accepted — amended by [0132](0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md): Scheduling's facts are staged in an outbox of its own, in its schema. Also amended by [0120](0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md) — Scheduling identifies a session's trainer by its own `TrainerId`
- **Date:** 2026-12-13

## Context

Until now one context wrote the business data: `TrainingContext`, the Catalog's, in the default
schema, committed through the kernel's `IUnitOfWork`. There was one bounded context with a model,
so nothing had to say whose tables these were or whose unit of work that was.

Scheduling now has a model to store: `TrainingSession` with its occurrences, and
`TrainerCalendar`. Three things have to be settled before its first table exists, because each is
cheap to decide now and a migration of live data later:

- **Whose session maps the new aggregates.** Adding them to `TrainingContext` would make the
  Catalog's persistence project reference Scheduling's domain, which
  [ADR 0109](0109-keep-what-no-context-owns-in-projects-that-name-none.md) forbids, and would make
  every Scheduling change a migration of the Catalog.
- **Where the tables live.** In one flat namespace a table says nothing about its owner, and a
  join from one context into another's table is one `JOIN` away with nothing to refuse it.
- **Which unit of work a use case commits.** A host serves both contexts, so one scope holds two
  sessions, and `IUnitOfWork` names one of them without saying which.

## Decision

**Each bounded context persists through a context, a schema and a unit of work of its own, in the
database every context shares.**

- **One `DbContext` per bounded context.** `SchedulingDbContext` lives in
  `TrainingHub.Shared.Scheduling.Infrastructure`, written once for both stacks, and maps the
  Scheduling aggregates and nothing else.
- **One SQL schema per bounded context.** Every table of `SchedulingDbContext` is in
  `scheduling`, and so is the history of its migrations: `scheduling.__EFMigrationsHistory`. Each
  context has a ledger of its own, so a migration of one is never listed, applied or reverted
  with another's.
- **One database.** `SchedulingDbContext` binds the connection string every context binds,
  `ConnectionStrings:TrainingContext`. Two contexts written in one ambient transaction stay a
  local transaction only while they share a database
  ([ADR 0040](0040-register-the-trainer-and-the-account-in-one-transaction.md)), and a use case that
  changes a session and something of another context will be exactly that.
- **No foreign key leaves a schema.** A session names its training and its trainer by value, with
  Scheduling's own `TrainingId` and the kernel's `UserId`
  ([ADR 0112](0112-keep-the-identifier-of-an-account-in-the-kernel.md)). Whether that training
  exists is a fact of the Catalog, asked through a port and never enforced by a constraint that
  would tie two schemas together.
- **One unit of work per bounded context.** A Scheduling use case commits through
  `ISchedulingUnitOfWork`, declared beside the repositories it completes. It extends the kernel's
  `IUnitOfWork` and adds nothing: the contract is the same, and the type says which session is
  saved. No Scheduling type asks for the bare `IUnitOfWork`, which in a host that serves both
  contexts is the Catalog's.
- **Every unit of work makes the same save.** `SaveChangesAsUnitOfWorkAsync`, in the shared
  infrastructure, turns a lost race into `ConcurrencyConflictException` and a duplicate key into
  `UniqueConstraintViolationException`. The Catalog's unit of work and Scheduling's both call it.
- **The context is registered through the registry of migrated contexts**, like every other, so
  the start-up step applies or reports its migrations and the readiness probes read it without
  naming it (ADR 0109).

**What this record does not change.** `TrainingContext` keeps its name and its tables stay in the
default schema. Giving the Catalog the same shape, a `CatalogDbContext` in a `catalog` schema, moves
every existing table and is a change of its own, with its own migration and its own record. The
outbox stays where it is, in the Catalog's context: Scheduling publishes no fact yet, and where its
facts are staged is decided with the first one.

## Consequences

- **The database says who owns a table.** `scheduling.TrainingSession` cannot be mistaken for a
  table of the Catalog, and a query that reaches across is visible in its own text.
- **Scheduling evolves alone.** Its migrations live in its own project and its own ledger; adding a
  column to a session touches no file of the Catalog.
- **Two sessions per scope.** A request that touches both contexts opens two connections one after
  the other. Committing both atomically takes an ambient transaction, as registration already does
  across the Catalog and Identity.
- **A unit of work is no longer one type.** A use case states which context it commits by the type
  it asks for, and a Scheduling use case handed the Catalog's unit of work would save nothing it
  staged. The rule below refuses the mistake before a test has to find it.
- **Three ledgers of migrations in one database**: Identity's and the Catalog's in the default
  schema's history table, Scheduling's in its own.

## Alternatives considered

**One context for every bounded context.** One session, one unit of work, one ledger. Rejected: the
project that declares it would reference every domain, which is the dependency ADR 0109 exists to
refuse, and every context's migrations would be one ordered list.

**One database per bounded context.** The strongest isolation. Rejected for now: a transaction
across two databases needs a coordinator this platform does not have, and nothing here is deployed
separately. A schema is the boundary that costs nothing today and can become a database later.

**A keyed registration of the kernel's `IUnitOfWork`.** No new type. Rejected: the key would be a
string in a constructor attribute, and forgetting it would compile and resolve the other context's
unit of work.

**One unit of work that saves every context.** A use case would not have to choose. Rejected: it
would open a transaction over every session on every save, and hide which context a use case
changes, which is the first thing a reader of a use case wants to know.

## Verification

- `TheSchedulingModel_LivesInItsOwnSchema` reads the built model and the context's registration. It
  was made to fail twice: by mapping `TrainerCalendar` to `dbo`, and by removing the call that
  places the migrations history in the schema.
- `NoSchedulingType_AsksForTheBareUnitOfWork` was made to fail by giving `TrainingSessionRepository`
  a constructor parameter of type `IUnitOfWork`.
- `Registration_RunsInOneAmbientTransaction` now reads a third registration, and was made to fail by
  binding `SchedulingDbContext` to a connection string of its own.
- `TheModel_IsTheOneItsMigrationsDescribe` compares both models with their snapshots, and was made
  to fail by widening a column of `TrainingSession` without a migration.
- Against SQL Server, in `TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests`, a suite
  of the context's own that composes the module through `AddSchedulingInfrastructure` and applies
  its migrations: `TheMigrations_PutTheTablesAndTheirOwnHistoryInTheSchedulingSchema`,
  `TwoWritersOfOneSession_TheSecondLosesTheRace` and
  `TwoReservationsOfOneCalendar_TheSecondLosesTheRace`. The first was made to fail by removing the
  history-table call. The suite is not written in the catalog's test kit, which
  `NoBoundedContext_ReferencesAnother` forbids to reference this context.
