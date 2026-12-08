# 0099 — Let the model declare the unique title again

- **Status:** Accepted
- **Amends:** [0060](0060-look-inside-the-column-a-search-has-to-read.md)
- **Date:** 2026-12-08

**What this changes in 0060.** That record made `Training.Title` a complex property so a substring
match would translate, and paid for it with the unique index on `(TrainerId, Title)`: EF Core 10
refused to index a scalar nested in a complex type, so the index *"leaves the model and stays in the
database"*. It named the way back itself — *"A future EF Core 11 lets the index come home"* — and
rejected waiting for it only because the wait bought nothing. ADR 0098 moved the solution to EF
Core 11. The complex property stands, and so does everything else in 0060; the one consequence it
recorded as temporary ends here.

## Context

A business rule lives in three places when it is enforced against a race. "A trainer cannot have two
trainings with the same title" is decided in the domain, checked upfront through
`IUniquenessTitleChecker` for a clean message, and settled under concurrency by the unique index
`IX_Training_TrainerId_Title`, which `UnitOfWork` turns into `Training.DuplicateTitle` and a `409`.
Since ADR 0060 the third place was invisible to the model. `TrainingConfiguration` carried a long
comment saying why, and `TheUniquenessTheModelCannotExpress_IsStillCreatedByAMigration` read the
migrations' source text to keep the index from being squashed away, because the model was *"where
the claim no longer is"*.

That arrangement had a cost 0060 did not have to name, because it could not change it: the model
and the database disagreed, and the snapshot recorded the model. The day somebody squashed the
history and regenerated the schema from the model, the index would not be in it, and the rule
reading the old migration's text would go with the file it read.

EF Core 11 lets `HasKey`, `HasAlternateKey` and `HasIndex` traverse non-collection complex
properties. Run against this model rather than read in a release note:

| Asked | Answered |
|---|---|
| `HasIndex(t => new { t.TrainerId, t.Title.Value }).IsUnique()` | accepted; the index is named `IX_Training_TrainerId_Title` and covers `Training.TrainerId` and `Training.Title#TrainingTitle.Value` |
| the create script for that model | `CREATE UNIQUE INDEX [IX_Training_TrainerId_Title] ON [Training] ([TrainerId], [Title])` — the statement `AddUniqueTrainingTitlePerTrainer` already ran, name for name |
| `HasPendingModelChanges()` before any migration | `true`: the snapshot does not hold the index |
| `dotnet ef migrations add` | a migration whose `Up` creates the index |

The last line is the trap. Every database this context has migrated already carries that index,
under that name, over those columns, unique. The generated statement would fail on all of them.

## Decision

**The model declares the unique index on `(TrainerId, Title)` again, through the complex property a
search reads, and the migration that records it changes no database.**

- **`TrainingConfiguration` declares the index**, over `TrainerId` and the title's single member,
  and keeps a short comment saying where it was in between and why. The long explanation of an
  absence goes, because the absence does.
- **`DeclareTheUniqueTitleIndex` is an empty migration**, and says why in both halves. Its `Up`
  does not create what every database already has; its `Down` does not drop what
  `AddUniqueTrainingTitlePerTrainer` created and drops in its own `Down`. What it carries is the
  snapshot and the designer: the model catching up with the database, not the reverse.
- **The snapshot is the EF Core 11 tool's output, unedited.** It is the first migration generated
  under EF Core 11, so the snapshot comes back in that version's own shape: a file-scoped
  namespace, `ToTable("Training")` instead of `ToTable("Training", (string)null)`, and the new
  `LastMigrationId` that lets EF notice diverged migration trees. Only the migration's class name
  was edited, from `_20261208085128_DeclareTheUniqueTitleIndex` to the bare name its twenty
  siblings use; EF identifies a migration by its `[Migration]` identifier, never by its class.
- **The rule moves from the migrations' text to the model.**
  `TheUniqueTitle_IsDeclaredByTheModel_ThroughTheComplexTitle` builds the model with the production
  provider and no server, and holds both halves: the title is a complex property (ADR 0060's
  decision, which needed a rule of its own once its only rule left) and a unique index covers
  exactly the trainer and the title's member. `TheModel_IsTheOneItsMigrationsDescribe` asks
  `HasPendingModelChanges()` on every build, which is ADR 0005's acceptance check — an empty probe
  migration — asked without a human.
- **`TheUniquenessTheModelCannotExpress_IsStillCreatedByAMigration` is deleted.** Its premise is
  false now, and the two rules above cover what it covered: an index missing from the model fails
  the first, and a model that drifted from its snapshot fails the second.

## Consequences

- **The model is where the rule is again.** A squash, a regeneration, an `EnsureCreated` in a test
  — every path that builds a schema from the model now builds the index, instead of only the path
  that replays one historical migration.
- **The SQLite suites gain the constraint.** They create their schema from the model, so a unique
  index that used to exist only on SQL Server exists there too. Nothing in them inserted two
  trainings under one title for one trainer, which the full run confirms rather than assumes.
- **A deployment applies one more migration, and it does nothing.** ADR 0045's readiness probe
  fails while it is pending, as it would for any other; it applies in Development on startup, as
  every other does, and elsewhere through the out-of-band path ADR 0003 describes.
- **Generated migrations now arrive in EF Core 11's shape.** The twenty migrations already written
  keep their block-scoped namespaces — they are history, and nothing reads their style — while the
  snapshot and every migration from this one on are file-scoped. The `.editorconfig` section that
  exempts `Migrations/` from the analyzers already covers both.

## Alternatives considered

**Leave the index where 0060 put it.** The arrangement worked, and its rule caught the careless
squash it was written for. Rejected because the reason it existed is gone, and what is left is a
model that knowingly disagrees with its database — the kind of standing exception that outlives
everybody who remembers why.

**Accept the generated `CreateIndex`.** It would fail on every existing database. Guarding it —
`IF NOT EXISTS` in raw SQL — makes a migration that creates something in no database anybody has,
and hides the fact that the schema did not change behind code that suggests it did.

**Edit the snapshot by hand and write no migration**, which is what 0060 did when the index left.
It worked then because EF Core 10's snapshot named no migration. EF Core 11's carries
`LastMigrationId`, so a hand-edited snapshot either lies about the last migration or invents one; an
empty migration is the tool's own way of moving the snapshot, and the probe below proves it moved
the right distance.

**Rename the index or rebuild it.** A drop-and-create under a new name would make the generated
migration honest, at the price of a window with no constraint on a live table, to change nothing a
caller can see.

## Verification

- **The four measurements above**, against the model this repository builds, with the production
  provider.
- **ADR 0005's acceptance check, by hand:** `dotnet ef migrations add Probe` against the new model,
  through the layered host, produced an `Up` and a `Down` with nothing in them, and was removed.
- **Both rules watched failing first**, with `.IsUnique()` removed from the declaration: the model
  rule named the missing unique index, and the snapshot rule named the drift.
- **`TitleUniquenessTests` and every SQLite-backed suite**, now running against a schema that
  carries the index.
- **`Create_DuplicateTitleForSameTrainer_Returns409` and `Create_SameTitleForAnotherTrainer_Returns201`**,
  in both integration suites, against a SQL Server migrated from empty through all twenty-one
  migrations — the empty one included.
