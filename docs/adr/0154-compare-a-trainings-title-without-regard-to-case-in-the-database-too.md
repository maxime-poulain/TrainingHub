# 0154 — Compare a training's title without regard to case in the database too

- **Status:** Accepted
- **Date:** 2026-12-18

## Context

`TrainingTitle` compares two titles without regard to case, so a trainer cannot have *Secure
design* and *SECURE DESIGN* at once (TRG-03). Two guards hold it: `IUniquenessTitleChecker` asks
first, and the unique index `IX_Training_TrainerId_Title` holds it under a race (ADR 0099).

The index compares as the column's collation does, and the column declared none. It inherited the
server's default, `SQL_Latin1_General_CP1_CI_AS` on the server this repository runs, which is
case-insensitive. A server installed with a case-sensitive default would have let a race store the
two titles the model calls one, and nothing in the repository said that the rule depended on it.
The functional rules recorded it as **OPEN-43**.

## Decision

**The database compares a training's title as the model does, without regard to case, under a
collation the model declares.**

- **`TrainingContext.TitleCollation`, `SQL_Latin1_General_CP1_CI_AS`, is declared on the `Title`
  column**, the collation the column already had, so the migration changes no row and no answer.
- **It is declared for SQL Server alone.** A collation names something one provider has, and the
  SQLite the unit suites run on knows none of SQL Server's names. `TrainingContext.OnModelCreating`
  declares it when the provider is SQL Server; the rule is proven against SQL Server itself.
- **`DeclareTheTitlesCollation` drops and rebuilds the unique index around the change**, because
  SQL Server refuses to alter the collation of a column an index covers.

## Consequences

- **The rule travels with the migrations**, to any server, whatever its default.
- **The model branches on its provider once**, for a concept only one provider has. A second such
  branch would deserve a record of its own.

## Alternatives considered

**Rely on the server's default, as before.** Nothing to write, and it holds today. Rejected: it
holds by an accident of installation, which is exactly what a unique index exists to stop relying
on.

**A computed, lowercased column under the index.** It holds whatever the collation. Rejected: a
second column carrying the same value, and a culture's idea of lowercase, to do what a collation
does by name.

**Declare the collation in `TrainingConfiguration` for every provider.** One place, no branch.
Rejected: SQLite refuses a SQL Server collation name, and the unit suites build their schema from
the same model.

## Verification

`TheTitleOfATraining_IsComparedWithoutRegardToCase_ByTheDatabase` builds the model EF Core builds
for SQL Server and fails when the title's collation is not `TitleCollation`, or is not
case-insensitive. It was made to fail by removing the declaration from `TrainingContext`. The
TestKit's `TrainingLifecycleTest.ATitleDifferingOnlyByCase_IsRefusedByTheIndexItself` reads the
column's collation from SQL Server and has the index refuse a recased title inserted beneath the
domain, against both hosts.
