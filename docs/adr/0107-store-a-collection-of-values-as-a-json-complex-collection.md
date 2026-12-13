# 0107 — Store a collection of values as a JSON complex collection

- **Status:** Accepted — amended by [0115](0115-store-a-value-object-made-of-value-objects-as-a-document.md): a collection of values made of value objects is one JSON document rebuilt through their factories, where a collection of values made of scalars stays a complex collection
- **Amends:** [0032](0032-flatten-a-value-object-as-a-complex-property-not-an-owned-entity.md)
- **Date:** 2026-12-08

**What this changes in 0032.** That record decided value-object persistence by shape, and its third
branch kept a collection of value objects in a relational side table: `Topics` as an `OwnsMany` into
`TrainingTopic`, "never in a JSON column". The owned mapping turned out to lose data, silently, and
this record replaces that branch: a collection of values is a complex collection stored as JSON on
its owner's row. It also settles two things the same audit found in the mapping of the other value
objects, which 0032 left as they were: the parameterless constructors kept "for the ORM", and the
converters that answered `null` for a value the domain refused.

## Context

An audit of every value object against EF Core 11's complex types, run before any change, found the
mapping sound except in three places.

**The topics.** An owned entity has an identity, and `Topic` is a closed enumeration: every training
filed under *Programming* holds the very same static instance, `Topic.Programming`. One change
tracker cannot track one instance as a row of two owners. When two trainings sharing a topic were
saved in one unit of work, EF Core moved the shared instance from the first owner to the second, and
the first was written with fewer topics than it had, or none, without an exception or a log line.
Measured on the development seeder, which saves a whole dataset at once: 333 of its 500 trainings
lost at least one topic, and 464 of its 1,000 topic links were never written. The hosts save one
training per request, so production rarely met the case, but nothing in the model prevented it —
any future use case saving two trainings together would have met it the first time.

**The constructors.** Nine value objects declared a private parameterless constructor whose comment
said *For ORM*, with `= null!` on the properties it left unset, and a rule demanded one on every
value object. None was needed. EF Core binds a constructor whose parameters name the properties —
`Name(firstname, lastname)`, `Email(fullAddress)`, `TrainingTitle(value)`, `Topic(name)` — and a
converted value object is rebuilt by its converter through the factory. Each of the nine was a way
to build an instance with nothing in it, kept for a framework that never called it.

**The converters.** The training's description, prerequisites and acquired skills convert through
their factories, and on a refusal the converter answered `null!`. A row the domain refuses — edited
by hand, or written under a rule since tightened — came back as a training holding a null its type
says it cannot hold, and failed later, somewhere else, as a `NullReferenceException`.

## Decision

**A collection of value objects is a complex collection in a JSON column, never an owned entity with
an identity of its own.**

- **`Topics` is mapped with `ComplexCollection` over the aggregate's `_topics` field**, into a
  `Topics` JSON column on `Training`: `[{"Name":"Programming"}]`. The field, because EF Core maps a
  complex collection only onto an `IList<T>` and the aggregate exposes a read-only view; the domain
  does not change. A topic has no key and no tracked identity, so sharing one instance between two
  trainings is no longer an event.
- **The migration that moves them is written by hand.** The scaffolded one added the column and
  dropped `TrainingTopic`, deleting every topic ever chosen. `StoreTopicsAsAValueCollection` adds
  the column, copies each training's topics into it with `FOR JSON PATH`, and only then drops the
  table; its `Down` recreates the table and copies them back with `OPENJSON`.
- **The readers name the field.** The search indexer and the catalog detail read the column whole
  with `EF.Property` and map the names in memory, because SQLite, which the infrastructure suite
  runs on, cannot unpack JSON inside a query. The CQRS host's two training reads hand EF Core the
  shared `TrainingProjections.ToDtoExpression`, which names `Training.Topics` as the application
  layer should; `StoredTopics.ReadFromTheirColumn` rewrites that one member into the field before
  the query sees it, and SQL Server unpacks the names in the `SELECT`. The projection stays written
  against the domain, and the adapter does the adapting.
- **`NoConfiguration_OwnsACollectionOfValueObjects`** replaces
  `EveryValueObjectCollection_LivesInARelationalSideTable`: no configuration declares `OwnsMany`.
  EF Core refuses a complex collection anywhere but in JSON, so that is all a scan needs to hold.

**A value object declares one private constructor, the one its factory calls, and none for the ORM
alone.** The nine parameterless constructors and their `null!` initializers are removed.
`EveryValueObject_DeclaresOnePrivateConstructor` replaces `EveryValueObject_HasAPrivateConstructorForTheOrm`,
which demanded the opposite.

**A stored value the domain refuses fails the read and names its column, never comes back as a null
the type forbids.** The three converters call `StoredValue.Read`, which throws an
`InvalidOperationException` naming the column and the domain's refusal. A method rather than a
lambda, because a converter is an expression tree and an expression tree cannot hold a `throw`.
`NoConverter_AnswersNullForAValueTheDomainRefuses` keeps `=> null!` out of the configurations.

## Consequences

- **The topics leave the relational surface**, which is what 0032 refused for them, and what it
  listed against JSON no longer holds. The column was length-bound, but a topic is one of sixteen
  names the domain resolves, so no other value could ever reach it. It was indexable, but nothing
  reads trainings by topic from that table: the catalog filters through the search index's own
  `TrainingSearchTopic` (ADR 0069), typed, bounded and indexed, and the administration does not
  filter by topic at all.
- **One row holds the whole training.** Replacing the topics is an update of the training's row,
  which the row version already guards; the comment in `TrainingRepository` that relied on the side
  table no longer had to.
- **An invalid row now fails loudly** where it used to produce a half-built aggregate. That is a
  500 where there used to be a later, less legible 500, with the column named in the log.
- **The schema changes**, for the first time since 0099: `TrainingTopic` is gone and `Training`
  gains `Topics nvarchar(max) NOT NULL`.

## Alternatives considered

**Keep `OwnsMany` and give each training its own `Topic` instances.** The domain would copy every
topic before handing it to a training, so that no two owners share one. That is the domain changing
its shape to work around the mapping, which is the direction this repository refuses: the
persistence adapts to the model, never the reverse.

**Convert the collection to a delimited string.** One column, no identity, and a format only the
converter understands; the JSON column is the same column in a format SQL Server can read.

**Keep the parameterless constructors and only stop demanding them.** They would stay as nine ways
to build an empty value, now with no rule saying why they exist.

## Verification

- **The defect, reproduced** before the change: `TwoTrainingsSharingTopics_SavedTogether_EachKeepTheirTopics`
  failed under `OwnsMany`, finding an empty collection, and passes on the complex collection;
  `EditingTheTopics_ReplacesThemOnTheStoredTraining` passes beside it.
- **The migration, against SQL Server**: `TheTopicsMigration_CarriesEveryTopicAcross_InBothDirections`,
  in the TestKit and so run by both suites, migrates a database of its own to the step before, writes
  topics into `TrainingTopic`, migrates forward and reads them through the model, then migrates back
  and reads the table. Watched failing twice: with the forward copy emptied, and with the backward
  one.
- **`AStoredDescriptionTheDomainRefuses_FailsTheRead_NamingTheColumn`**, watched failing with
  `StoredValue.Read` answering `default!`: the read returned instead of throwing.
- **The three rules, watched failing**: an `OwnsMany` and a `=> null!` written into
  `TrainerConfiguration`, a second constructor added to `Topic`. Restoring the parameterless
  constructor without its initializer did not even compile — `Name` was left unset — which is what
  the `null!` had been hiding.
- **The CQRS reads, against SQL Server.** The first full run had both training reads of the CQRS
  host answering 500 — twenty-odd facts red — because the shared projection named a property the
  model ignores; the SQLite suite never runs those handlers. With the projection rewritten they pass,
  and `GetById_Existing_Returns200WithETag` now asserts the topics it reads back, in both suites.
- **Every suite that materializes the model** — the SQLite infrastructure suite and both integration
  suites — passes with no parameterless constructor left, which is EF Core binding the others.
