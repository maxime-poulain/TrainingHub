---
name: traininghub-persistence
description: TrainingHub's own EF Core 11 persistence conventions — a value object mapped by its shape (conversion, complex property, JSON complex collection, JSON document rebuilt through the domain's factories), one DbContext, schema and unit of work per bounded context, migrations generated per context, repositories as named questions, paging over a total order, row versions. Use it whenever you write, change or review anything that touches the database (an entity configuration, a DbContext, a migration, a repository, a unit of work, a query handler or infrastructure query that reads through EF Core, a test that writes an aggregate and reads it back) and whenever a domain change adds or reshapes something an aggregate stores, even when the request never mentions EF Core or the database. Let it win wherever general EF Core advice disagrees.
---

# TrainingHub persistence

The persistence adapts to the model, never the reverse. A value object keeps the one private
constructor its factory calls, an aggregate keeps its read-only views, and the mapping does the
adapting. Nearly every question a mapping raises here has already been decided in a record under
`docs/adr/` and is held by an architecture rule, so the work is to find the decision that applies
and follow its neighbors, not to choose again.

## How this skill relates to general EF Core advice

General EF Core knowledge is welcome for what it does well: spotting an N+1, a query that will not
translate, a read that tracks for nothing, a provider's behavior. Several decisions of this
repository look like mistakes to a general checklist and are not. Do not "fix" them:

- **Repositories and a unit of work stand over the context.** The write side loads aggregates
  through repositories and commits through its context's unit of work; only the CQRS read side
  takes a `DbContext` (`NoCommandHandler_TakesADbContext`, `NoQueryHandler_TakesARepository`).
- **No owned type anywhere**, not even `OwnsMany` to keep a row per value, and no parameterless
  constructor on a value object "for the ORM".
- **A JSON document column written from a hand-declared storage shape**, where a general guide
  would nest one complex type in another, serialize the type or add a table.
- **Two round trips for a page**, a count and then the slice, with `OFFSET` (ADR 0001).
- **The layered stack pages whole aggregates** while the CQRS stack projects columns. The
  difference is the comparison this repository exists to show (ADR 0029).
- **A host migrates nothing outside Development** (ADR 0003).
- **An aggregate's own entities are auto-included**, because its rules need all of them.

A general finding is worth acting on when it names a real defect. When it contradicts one of the
decisions above, the change is a new record that amends the old one, never a quiet edit.

## The method

1. **Say whose data it is.** That gives the context, the schema, the unit of work and the folder:
   read `references/contexts-and-migrations.md`. Something another context owns is named by value
   and asked through a port; no foreign key and no query leaves a schema.
2. **Map by shape, with the neighbors open.** `references/value-objects.md` gives the mapping for
   each shape and the existing configuration that shows it. Never bend the domain to make a mapping
   build; if EF Core refuses the model, the shape is one further down the table.
3. **Ask the database through the right door.** A use case that changes something goes through a
   repository's named question; a CQRS read projects straight to its read model; a list is one
   page of a total order. See `references/reads-and-writes.md`.
4. **Generate the migration for that context alone, and read it before keeping it.** A scaffolded
   migration that drops a table or a column holding data is rewritten by hand to carry the data
   across, in both directions.
5. **Prove it against a database.** Write through one session and read through another, so the
   answer comes back through the mapping and not from objects the test still holds. What only SQL
   Server does (row versions, migrations, JSON inside a query) is proven against SQL Server.

## Before calling it done

- No `OwnsOne`, no `OwnsMany`, no constructor added for EF Core, no `=> null!` in a converter.
- Every converted value object comes back through its factory with `StoredValue.Read`, naming its
  column; every document is written from private `Stored*` records that hold no domain type.
- Every stored moment declares `HasPrecision(7)`; every column has an explicit name and length
  where its neighbors have one.
- The migration belongs to one context, sits in that context's `Migrations` folder, and the
  snapshot is the tool's output, unedited. `TheModel_IsTheOneItsMigrationsDescribe` passes.
- A Scheduling use case commits through `ISchedulingUnitOfWork`, never the bare `IUnitOfWork`.
- A list goes through `NewestFirst` and `ToPagedResultAsync`; no query reads the clock, it is handed
  the moment as a parameter.
- A round-trip test exists for each new column, the absent case included, with AwesomeAssertions.
- A clean Release build with zero warnings and the architecture suite green. If a decision changed,
  a new record, its row in `docs/adr/README.md` and the rule that holds it.
