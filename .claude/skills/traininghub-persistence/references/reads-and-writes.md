# Reading, writing, paging and proving it

How a use case reaches the database on each side, how a list is paged, how two writers are told
apart, and where the tests go. Each line names the file or rule that holds the real answer.

## Contents

1. The write side
2. The read side
3. Paging
4. Concurrency and uniqueness
5. Time
6. Tests

## 1. The write side

- **A repository is a port of the domain and answers named questions.** `GetPublishedAsync`,
  `GetPageByTrainingAndTrainerAsync`, `GetDueForEnrollmentSettlementAsync`: the name says what is
  asked and only values travel. No predicate, no ordering, no specification and no include crosses
  the contract (ADR 0028, `NoRepositoryContract_TakesASpecification`,
  `NoRepositoryQuestion_TakesAPredicateOrAnOrdering`). A new need is a new named question.
- **A command handler never takes a `DbContext`**, and a controller takes neither a repository nor
  a context (`NoCommandHandler_TakesADbContext`, `NoController_TakesARepositoryOrADbContext`).
- **`Update` marks the root.** For an aggregate with entities of its own, `Update` is
  `MarkRootAsChanged`: the root's row is always written, so its row version is always checked,
  whatever part of the aggregate changed. `DbSet.Update` would mark the whole graph modified and
  write a new occurrence as an `UPDATE` of a row that does not exist. The aggregate must have been
  read or added through its repository in the same scope.
- **A repository stages, the unit of work commits.** `Add`, `Update` and `Delete` touch the
  tracker; nothing in a repository saves.
- **A consumer that runs after the commit reads through a port that cannot write**, never through a
  repository (`NoIntegrationEventConsumer_ReadsThroughARepository`).
- A question the database can answer is answered by the database, on columns: the due set of
  `GetDueForEnrollmentSettlementAsync` is found on the status, the flag and the close. A decision
  about what was found is left to the domain.

## 2. The read side

The two stacks differ here on purpose.

- **CQRS stack.** A query handler takes the context, never a repository
  (`NoQueryHandler_TakesARepository`). It projects straight into the read model with the
  application layer's expression, such as `TrainingSessionProjections.ToDtoExpression`, so SQL
  selects only the columns the read model names, no aggregate is loaded to be read and nothing is
  tracked. `GetTrainingSessionByIdQueryHandler` is the model for one row,
  `GetTrainingSessionsByTrainingIdQueryHandler` for a page.
- **Layered stack.** A service reads through the repository and maps the aggregates it is handed.
  A read that changes nothing uses `AsNoTracking()` inside the repository.
- **Whose it is belongs in the query.** A clause on the caller is part of the `Where`, not a check
  after the read, so somebody else's row is simply not found (ADR 0122).
- **A projection is written against the domain.** Where a property is stored through a field or in
  a document, the adapter rewrites the projection; the application layer does not learn the
  storage. See `StoredTopics`.
- A part stored in a JSON document cannot be filtered or ordered by an index. If a read needs it,
  that is a reason to give the read model a column, not to query into the document.

## 3. Paging

Every list is one page of a total order (ADR 0001, ADR 0029, `NoAction_AnswersABareCollection`).

```csharp
=> await schedulingDbContext.TrainingSessions
    .AsNoTracking()
    .Where(session => session.TrainingId == trainingId && session.TrainerId == trainerId)
    .NewestFirst<TrainingSession, TrainingSessionId>()
    .ToPagedResultAsync(paging, cancellationToken)
    .ConfigureAwait(false);
```

- `ToPagedResultAsync` takes an `IOrderedQueryable<T>`, and `NewestFirst` is what produces one for
  an aggregate: `CreatedOn` descending, ties broken by identifier. The tie-break is required,
  because `CreatedOn` is not unique. Write both type arguments out; C# cannot infer the identifier.
- **A trainer's own trainings use a different order.** Both `TrainingRepository.GetPageByTrainerIdAsync`
  and `GetTrainingsByCurrentTrainerQueryHandler` use `LastChangedFirst`, the training changed last
  first, ties broken by identifier (ADR 0226).
- **Public offers use a different order.** Both `TrainingSessionRepository.GetOfferedPageByTrainingAsync`
  and `GetOfferedSessionsByTrainingIdQueryHandler` use `OfferedFor` (ADR 0128). The earliest
  enrollment close comes first, with the session ID breaking ties. Test two pages with equal
  deadlines and a newer session that closes later. Named search orders belong to the index
  (ADR 0071).
- The overload with a projection is the CQRS handlers'; the overload without is the repositories'.
- The page a caller asks for is a `PageRequest`, the answer a `PagedResult<T>`, both in the kernel.
  The maximum page size is held twice, at the HTTP boundary and in `PageRequest`.
- An unpaged question stays only where every row is genuinely needed, such as a deletion cascade.

## 4. Concurrency and uniqueness

- **The aggregate is the unit of concurrency.** `AggregateRootTypeConfiguration` declares the
  `rowversion` once for every root. A lost race surfaces as `ConcurrencyConflictException`, and the
  HTTP contract carries the version as an ETag (ADR 0010).
- Putting state that two writers contend for on the root's own row is a design tool: the whole
  calendar is one row so that two reservations of one slot cannot both win (ADR 0115).
- **A uniqueness rule is checked upfront for fast feedback and held by a unique index for
  correctness.** The check-then-act race is settled by the index; the unit of work turns the
  duplicate key into `UniqueConstraintViolationException`, and the application layer catches that
  and answers the same domain error the upfront check gives, or, where the use case is idempotent,
  success, as opening an attendance sheet does (`AttendanceChange.OpenAsync`). Both halves are needed.

## 5. Time

- Read the instant once in the orchestrator when time affects the answer. For example,
  `GetOfferedSessionsByTrainingIdQueryHandler` reads its injected `TimeProvider` and passes
  the instant to `OfferedFor`. Keep clock reads out of domain code, LINQ expressions and
  repositories. A due batch takes `GetDueForEnrollmentSettlementAsync(DateTimeOffset now, ...)`.
- The audit stamps come from `AuditableEntitiesInterceptor`, which reads `TimeProvider` once per
  entity. Nothing else sets `CreatedOn` or `ModifiedOn`.

## 6. Tests

A mapping is proven against a database, through the real model, never against a mocked context.

| What is proven | Where | Database |
|---|---|---|
| A mapping round-trips; a repository question answers; a refused row fails the read | `tests/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure.Tests`, `tests/Catalog/TrainingHub.Shared.Catalog.Infrastructure.Tests` | SQLite in memory, schema built from the model |
| Row versions and races, migrations and their ledger, what SQL Server alone translates | `tests/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests` | SQL Server in a container, the module's own registration and migrations |
| API behavior, on both hosts | `tests/Catalog/TrainingHub.Shared.Catalog.Api.TestKit` | SQL Server in a container |

- **Write through one session, read through another.** `SchedulingStore.OpenSession()` gives each
  a context of its own, so the answer comes back through the mapping.
- **Cover the absent case.** Each optional column gets a fact for null: a draft with no delivery,
  a trainer with no bio.
- **Cover the refused row.** Change the row behind the model's back with
  `SchedulingStore.ExecuteAsync` and assert that the read fails naming the column, as
  `AStoredDeliveryTheDomainRefuses_FailsTheRead_NamingTheColumn` does.
- **Know what SQLite cannot show.** It has no `rowversion`, cannot compare a `DateTimeOffset` (the
  test model stores instants as numbers) and cannot unpack JSON inside a query. A fact about any of
  these belongs in the SQL Server suite. A query that passes on SQLite and reads a JSON column in
  its `SELECT` still has to be run against SQL Server.
- The SQL Server suites need Docker. Without it, run
  `dotnet test TrainingHub.slnx -c Release --filter "FullyQualifiedName!~IntegrationTests"` and say plainly
  that the integration suites were not run.
- Assertions are AwesomeAssertions; `Assert.*` is refused by a rule (ADR 0007). A fact is named as
  the sentence it proves.
- A new architecture rule carries `[ArchitectureRule("<adr>", "...")]`, and is watched failing
  once, by breaking what it defends, before it is trusted.
