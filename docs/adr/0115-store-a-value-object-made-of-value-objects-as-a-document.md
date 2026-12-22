# 0115 — Store a value object made of value objects as a document its factories rebuild

- **Status:** Accepted — amended by [0193](0193-map-scheduling-values-as-complex-types-when-their-rules-survive.md) for Scheduling values with scalar members
- **Amends:** [0032](0032-flatten-a-value-object-as-a-complex-property-not-an-owned-entity.md), [0107](0107-store-a-collection-of-values-as-a-json-complex-collection.md)
- **Date:** 2026-12-13

**What this changes in 0032 and 0107.** Those records decide value-object persistence by shape: one
scalar converts, several scalars flatten as a complex property, a collection of values is a JSON
complex collection. Every value object they met was made of scalars. This record adds the shape
they did not meet, a value object whose parts are value objects, and says what a collection of
those is stored as. Nothing they decided for the shapes they name changes.

## Context

The Catalog's value objects are flat: a name is two strings, a photo is an identifier and three
scalars. Scheduling's are not. A `DeliveryConfiguration` holds a mode, an optional
`TrainingLocation`, an optional `RemoteAccess` and two optional `Capacity`; a `TrainingLocation`
holds a `PostalAddress`, an optional `VenueName` and optional `AccessInstructions`. An
`OccurrenceReschedule` holds two `OccurrenceSchedule`, a reason, an account and an optional note.
A `CalendarCommitment` holds two identifiers and an `OccurrenceSchedule`.

Mapping them as complex properties was tried first, since that is what 0032 says of several values
in one table. EF Core 11 refuses the model:

> No suitable constructor was found for the type 'DeliveryConfiguration'. Cannot bind 'location',
> 'onsiteCapacity', 'remoteAccess', 'remoteCapacity' […] only mapped properties can be bound to
> constructor parameters.

EF Core builds a complex type through a constructor whose parameters are scalar properties, then
sets the nested complex properties one by one. A value object made of value objects has one
constructor, private, taking its parts whole, because that is the one its factory calls. The
framework's way out is a parameterless constructor, and 0107 removed the nine of those the Catalog
had, with a rule: *a value object declares one private constructor, the one its factory calls, and
none for the ORM alone*.

There is a second cost, which would remain even if the model built. A complex type is filled
property by property, so nothing runs the factory. `DeliveryConfiguration.Create` is where the rule
lives that an onsite session has a place and no remote room; a row that breaks it would come back
as a delivery configuration the domain cannot build.

## Decision

**A value object made of value objects is stored as one JSON document in one column, written from
a storage shape of plain parts and rebuilt through the domain's factories.**

- **The column is a converted property**: `Delivery` on `TrainingSession`. A null property is a
  null column, with no convention about which part means absence.
- **What is serialized is a storage shape, never the domain type.** Each mapping declares, beside
  the configuration, the records it writes: text, numbers, moments, and other such records.
  `DeliveryDocument` writes a `StoredDelivery`; no serializer is ever handed a
  `DeliveryConfiguration`. Renaming a property of the domain therefore cannot change what is
  stored, and the stored format changes only where somebody edits a storage shape on purpose.
- **Reading goes back through every factory.** `DeliveryDocument.Read` calls
  `PostalAddress.Create`, `TrainingLocation.Create`, `Capacity.Create`, `RemoteAccess.Create` and
  `DeliveryConfiguration.Create`, each through `StoredValue.Read`. A stored value the domain
  refuses fails the read and names its column, as 0107 decided for a converted scalar; a column
  that does not hold the document fails the same way, through `StoredDocument.Read`.
- **A collection of such values is one document too**, mapped on the aggregate's field with a
  comparer that compares the values: `Reschedules` on `TrainingOccurrence`, `Commitments` on
  `TrainerCalendar`. A collection of values made of scalars remains a JSON complex collection
  (0107); the JSON is the same, and what differs is who builds the values on the way back.
- **A flat value object is unchanged.** `OccurrenceSchedule`, `EnrollmentPeriod` and
  `SeatOccupancy` are complex properties with a column per moment or count, and
  `MinimumParticipants` converts to one column (0032). The occurrence's start and end are columns a
  query can compare; nothing is put in a document that could have been a column.
- **An entity inside an aggregate keeps one constructor, naming its identifier.** EF Core cannot
  bind a complex property to a constructor parameter of an entity either. `TrainingOccurrence` is
  built by `TrainingOccurrence.Plan`, which calls the constructor and sets the schedule, the way
  every aggregate root of this repository is built by its factory.

## Consequences

- **The parts of a delivery configuration leave the relational surface.** No column holds the
  city or a capacity, so no index covers one and a filter on one reads the document. Nothing
  filters on them today: a session is read whole, by identifier. A read model that needs the city
  as a column will hold its own copy, as the search index does for a training's title.
- **The domain's rules apply to what is read**, composite rules included. Tightening one makes the
  rows that break it fail loudly instead of loading, which is the behavior 0107 chose.
- **A storage shape is a contract with the rows already written.** Changing one takes a migration
  that rewrites the documents, like any other change of schema, and the snapshot will not ask for
  it. That is why the shapes are private records beside their mapping and not the domain types.
- **The whole calendar is one row.** Every reservation rewrites the `Commitments` column, so the
  calendar's row version settles two reservations racing for a slot.
- **SQL Server can still read every part**, with `JSON_VALUE` and `OPENJSON`, for a diagnostic or a
  data migration.

## Alternatives considered

**A parameterless constructor on each composite value object.** The model then builds, with a
column per part. Rejected: it is the constructor 0107 removed, a way to hold a value object with
nothing in it, and a row would still load without its factory having run.

**One converter into one column was rejected by 0032, for `Name`.** It was, for a value of two
strings that fits two typed columns. Here the columns cannot be had without changing the domain for
the mapping, the format is JSON that the database reads, and the constraint that matters most, the
rule between the parts, is one no column type can state.

**A persistence model.** Plain classes mapped by EF Core, and a mapper between them and the
aggregates. It keeps every column. Rejected: it doubles every type of the model and puts a mapper
on every read and write of both aggregates, to solve a problem three properties have.

**Owned entity types.** They nest. Rejected by 0032 and 0107 for what an owned type is: an entity,
with a key and a tracked identity a value does not have.

## Verification

- **The limit, measured** on EF Core 11.0.1 before the mapping was written: a complex type whose
  only constructor takes complex types fails the model with the message quoted above, and so does
  an entity whose constructor takes one.
- `TrainingSessionRepositoryTests` and `TrainerCalendarRepositoryTests` write through one session
  and read through another: a hybrid delivery with every optional part, a draft with none, a
  reschedule with its note, a calendar's commitments.
- `AStoredDeliveryTheDomainRefuses_FailsTheRead_NamingTheColumn` and
  `AStoredDeliveryThatIsNoDocument_FailsTheRead_NamingTheColumn`.
- `ASession_ComesBackFromSqlServerAsItWasWritten` reads the same documents back from SQL Server.
- `NoStoredDocument_HoldsADomainType` was made to fail by giving `StoredCommitment` a
  `TrainingSessionId`, and `EveryStoredDocument_IsRebuiltThroughTheDomainsFactories` by returning
  the commitments without `StoredValue.Read`.
