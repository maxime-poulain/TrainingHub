---
name: traininghub-persistence
description: Maps, stores and reads TrainingHub data with EF Core 11 under the repository's own conventions, meaning value objects mapped by shape (conversion, complex property, JSON complex collection, JSON document rebuilt through the domain factories), one DbContext, schema, unit of work and outbox per bounded context, migrations generated per context, repositories as named questions, CQRS projections, paging over a total order and row-version concurrency. Use when a domain change adds or reshapes stored data, or when writing or reviewing an entity configuration, a DbContext, a migration, a repository, a unit of work, a query handler, a paged list, a unique index or a test that writes and reads back, even if the request never mentions EF Core or the database. Takes precedence over general EF Core advice.
---

# TrainingHub persistence

The persistence adapts to the model, never the reverse. A value object keeps the one private
constructor its factory calls, an aggregate keeps its read-only views, and the mapping does the
adapting. Nearly every mapping question is already decided by an ADR and held by an architecture
rule, so find the decision and follow the neighbor instead of choosing again.

## Rules that hold for every change

1. **Say whose data it is first.** Catalog persists through `TrainingContext` and `IUnitOfWork`,
   Scheduling through `SchedulingDbContext`, its own `scheduling` schema and `ISchedulingUnitOfWork`.
   No foreign key, join or query crosses a schema (ADR 0114).
2. **Map value objects by shape** (ADR 0032 and 0107). Start with these defaults.
   - One scalar or typed ID → `HasConversion` on one column.
   - One composite value with scalar members → `ComplexProperty` with one column per stored member.
   - A collection of flat values → `ComplexCollection` with `ToJson` on the owner's row, even when
     each element has only one scalar.

   Check the [mapping guide](references/value-objects.md) for searchable scalar members (ADR 0060)
   and nested values EF Core cannot construct (ADR 0115). Never use `OwnsOne`, `OwnsMany`, a
   constructor added for EF Core or `= null!` on a value object.
3. **Apply ADR 0193 first in Scheduling.** Map flat business values with `ComplexProperty` even
   for a single validated member. Use JSON complex collections for flat histories when constructor
   guards preserve the rules and the stored keys stay compatible. Store closed choices by name.
   Rebuild every converted value through its domain factory. For factories returning `Result<T>`,
   use `StoredValue.Read` with the column name so invalid data fails the read. Never return `null!`.
4. **The write side goes through repositories and a unit of work.** Only CQRS query handlers take a
   `DbContext`, and they project straight to DTOs (`NoCommandHandler_TakesADbContext`,
   `NoQueryHandler_TakesARepository`).
5. **Every list is one page of a total order**, paged with `ToPagedResultAsync` (ADR 0001, ADR 0029).
6. **A migration belongs to one context** and is read before it is kept.

## Deliberate departures from general EF Core advice

General EF Core knowledge is welcome for spotting an N+1, a query that will not translate or a read
that tracks for nothing. These choices look like mistakes to a general checklist and are not. Do not
"fix" them. Changing one takes a new ADR that amends the old one (see `traininghub-adr`).

- **Repositories and a unit of work stand over the context** on the write side.
- **No owned type anywhere**, not even `OwnsMany` to keep a row per value.
- **A JSON document column written from a hand-declared storage shape**, where a general guide would
  nest complex types, serialize the domain type or add a table.
- **Two round trips for a page**, a count and then the slice with `OFFSET` (ADR 0001).
- **The layered stack pages whole aggregates while CQRS projects to DTOs.** That difference is the
  comparison the repository exists to show (ADR 0029). A query never returns an aggregate or a
  domain entity, even inside a DTO.
- **A host migrates nothing outside Development** (ADR 0003).
- **An aggregate's own entities are auto-included**, because its rules need all of them.

## Workflow

Copy this checklist and tick it as you go:

```
Persistence change:
- [ ] 1. Owner named: context, schema, unit of work, project folder
- [ ] 2. Shape chosen from the table, neighbor configuration open
- [ ] 3. Reads and writes go through the right door
- [ ] 4. Migration generated for that context alone and read
- [ ] 5. Round trip proven through two sessions, absent case included
- [ ] 6. Verification loop green
```

1. **Name the owner.** The owner gives the context, the schema, the unit of work and the folder. Apply
   `references/contexts-and-migrations.md`. What another context owns is named by value and asked
   through a port.
2. **Choose the shape.** Match the property to the table in `references/value-objects.md` and
   inspect the configuration it names. Check the context, query translation,
   constructor validation and compatibility with stored data. Keep the domain constructor intact.
3. **Use the right door.** A use case that changes something asks a repository a named question and
   commits through its unit of work. A CQRS read projects to its DTO with the application layer's
   projection expression, `AsNoTracking`, and the caller's scope inside the `Where`. A list pages over
   `NewestFirst`, over `OfferedFor` for public session offers (ADR 0128) or over `LastChangedFirst`
   for a trainer's own trainings (ADR 0226). Apply `references/reads-and-writes.md`.
4. **Generate the migration** for the changed context with the command below, then read it. When the
   scaffold drops a table or a column that holds data, rewrite `Up` and `Down` by hand to carry the data
   across. A changed `Stored*` shape needs a migration that rewrites the stored documents, which the
   snapshot will not ask for. Never edit the snapshot or the designer by hand.

   ```bash
   dotnet ef migrations add <Name> --context SchedulingDbContext \
     --project src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure \
     --startup-project src/DDD/TrainingHub.DDD.Host
   ```

   For the Catalog, use `--context TrainingContext` and
   `--project src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure`. Name the migration in
   the domain's words, such as `RecordWhyASessionWasCanceled`.
5. **Prove it against a database.** Write through one session and read through another, so the answer
   comes back through the mapping. Add a fact for the absent case of every optional column, and one for
   a stored row the domain refuses. Prove what only SQL Server does (row versions, races, migrations,
   JSON inside a query) against SQL Server, not SQLite.

## Verification loop

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental
dotnet test tests/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure.Tests -c Release --no-build
dotnet test tests/Catalog/TrainingHub.Shared.Catalog.Infrastructure.Tests -c Release --no-build
dotnet test tests/TrainingHub.Architecture.Tests -c Release --no-build
# With Docker, for row versions, races, migrations and SQL Server translation:
dotnet test tests/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests -c Release --no-build
```

Run the infrastructure tests of the context you changed. When something fails, fix it and rerun only
what failed. `TheModel_IsTheOneItsMigrationsDescribe` fails when a configuration changed without its
migration. Without Docker, say plainly which integration suites did not run.

## Done when

- [ ] No `OwnsOne`, `OwnsMany`, constructor added for EF Core or `=> null!` in a converter.
- [ ] Every converted value is rebuilt through its factory with `StoredValue.Read`, and every document
      is written from private `Stored*` records that hold no domain type.
- [ ] Every stored moment declares `HasPrecision(7)`, and every column has an explicit name and length
      where its neighbors have one.
- [ ] The migration belongs to one context, sits in its `Migrations` folder, and the snapshot is the
      tool's output.
- [ ] A Scheduling use case commits through `ISchedulingUnitOfWork`, never the bare `IUnitOfWork`.
- [ ] Every list pages a total order through `ToPagedResultAsync`, with the order the use case needs.
- [ ] A round-trip test exists for each new column, the absent case included, with AwesomeAssertions.
- [ ] A clean Release build with zero warnings and a green architecture suite.
- [ ] If a decision changed: a new ADR, its index row and its rule, through `traininghub-adr`.

## References

Read all three files in full when this skill loads, before the first step, for a question or a review as
much as for a change. The table says where each one applies, not whether to read it.

| File | Applies to |
|---|---|
| `references/value-objects.md` | Mapping any value object, closed set, collection or entity inside an aggregate |
| `references/contexts-and-migrations.md` | A DbContext, a unit of work, an outbox, a migration or a new bounded context |
| `references/reads-and-writes.md` | A repository question, a query handler, a paged list, a uniqueness or concurrency guard, or a persistence test |

For query performance, apply this skill first, then `optimizing-ef-core-queries`. For a review, check
the diff against the rules and the "Done when" list without editing, and report each finding with its
file, line and the decision it breaks.
