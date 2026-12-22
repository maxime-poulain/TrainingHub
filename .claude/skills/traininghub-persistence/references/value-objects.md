# Mapping a value object by its shape

How each shape of value is stored, with the configuration that already does it. Read the neighbor
before writing: the file named in each row holds the real mapping, and it wins if this page ever
disagrees with it. Decided by ADR 0032, amended by ADR 0060, ADR 0099, ADR 0107, ADR 0115 and ADR 0193.

## Contents

1. The table
2. One scalar
3. Several scalars
4. A collection of flat values
5. A value object made of value objects
6. A collection of such values
7. An entity inside an aggregate
8. What never to write

## 1. The table

Start with the property on the aggregate. Is it a collection? If so, inspect the element type.
For a single value, count the members that must be stored. A flat value has only scalar members
after any typed IDs have been converted.

[TrainingConfiguration](../../../../src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure/ThirdParty/EfCore/Configurations/TrainingConfiguration.cs)
shows all three choices on one aggregate.

- `Description` wraps one string. `HasConversion` writes that string and calls the factory on read.
- `IndicativePrice` combines an amount and a VAT rate. `ComplexProperty` keeps them in separate
  columns. The calculated price including VAT needs no column.
- `Topics` contains multiple values. Each `Topic` has just one name, yet the list needs
  `ComplexCollection` and `ToJson("Topics")`. EF Core stores the elements together without giving
  them individual keys.

Use the first matching row below. Check Scheduling and search requirements before choosing a
scalar conversion. Keep existing documents when direct construction would skip validation or
change the stored JSON (ADR 0193).
Paths are under `src/Shared/`.

| Shape | Stored as | Neighbor to copy |
|---|---|---|
| A typed identifier | One column with `HasConversion` | `AggregateRootTypeConfiguration` for the key; `TrainingSessionConfiguration` for `TrainingId` and `TrainerId` |
| A value of a closed set (a status, a mode) | One column holding the word, never an ordinal | `Status` in `TrainingConfiguration` |
| Scheduling flat business value (ADR 0193) | `ComplexProperty` with validated members | `MinimumParticipants`, `AgreedTitle` |
| Scheduling history with scalar members and complete constructor guards (ADR 0193) | `ComplexCollection` with `ToJson` preserving existing keys | `SeatChanges`, `Unavailabilities` |
| One scalar a query must look inside | `ComplexProperty` with one member | `Title` in `TrainingConfiguration` |
| One scalar | `HasConversion` on one column, rebuilt through the factory | `Description` in `TrainingConfiguration` |
| Several scalars | `ComplexProperty`, one column per stored member | `Name` and `Photo` in `TrainerConfiguration`; `EnrollmentPeriod`, `Price` in `TrainingSessionConfiguration`; `Schedule` in `AttendanceSheetConfiguration` |
| A collection of flat values | `ComplexCollection` with `ToJson` on the owner's row | `Topics` in `TrainingConfiguration` |
| A value object made of value objects | One JSON document in one converted column | `Delivery` with `DeliveryDocument`, `Cancellation` with `CancellationDocument`, the nullable `Outcome` with `OccurrenceOutcomeDocument` |
| A collection of values made of value objects | One JSON document on the aggregate's field | `Commitments` with `CommitmentsDocument`, `Entries` with `AttendanceEntriesDocument` (the field `_entries`, compared with `ValueList.Comparer`); `Reschedules` with `ReschedulesDocument` sits on the entity `TrainingOccurrence`'s field |
| An entity inside an aggregate | A table of its own, reached only through its root | `TrainingOccurrenceConfiguration` |

Where things live: an aggregate's configuration derives `AggregateRootTypeConfiguration` and sits
in its context's `ThirdParty/EfCore/Configurations/`; Scheduling's documents sit in
`ThirdParty/EfCore/Documents/`. The shared helpers `StoredValue`, `StoredDocument` and
`AggregateRootTypeConfiguration` are in
`TrainingHub.Shared.Infrastructure/ThirdParty/EfCore/Configurations/`.

`AggregateRootTypeConfiguration` already maps the key, the audit stamps at full precision and the
row version. A configuration overrides `ConfigureAggregate` and never repeats them.

## 2. One scalar

In Scheduling, `MinimumParticipants.Count` and `AgreedTitle.Value` use `ComplexProperty` with
validation on the member. This keeps the existing column names and nullability (ADR 0193).

In Catalog, map a scalar such as `Description` to an ordinary column with `HasConversion`. Reading goes
back through the factory, and a stored value the domain refuses fails the read naming its column
(ADR 0107, `NoConverter_AnswersNullForAValueTheDomainRefuses`):

```csharp
builder.Property(training => training.Description)
    .HasConversion(
        description => description.Value,
        value => StoredValue.Read(TrainingDescription.Create(value), "Description"))
    .HasMaxLength(500)
    .IsRequired();
```

- `StoredValue.Read` is a method on purpose: a converter is an expression tree, and an expression
  tree cannot hold a `throw`.
- EF Core maps a null property to a null column without calling the converter.
- A closed set is stored as its `Name` and read with `FromName`, with a `HasMaxLength`: a column a
  reader can interpret without a lookup table, and one that keeps its meaning when a value is
  added in the middle of the set. Inside a document, a set whose stored name the domain should
  refuse is read through a refusing factory within `StoredValue.Read`, so that a bad name fails the
  read and names its column: the marks of `AttendanceEntriesDocument` are read through
  `AttendanceEntry.Create`, which calls `AttendanceMark.Parse`.
- **Catalog search exception (ADR 0060).** EF Core cannot translate `Title.Value.Contains(term)`
  through a converter. Mapping `Title` as a complex property exposes
  `Value` to the query translator. EF Core 11 can index a scalar nested in a complex
  type, so the unique `(TrainerId, Title)` index is declared by the model through it (ADR 0099,
  `TheUniqueTitle_IsDeclaredByTheModel_ThroughTheComplexTitle`). Explain the search requirement
  in a comment.

## 3. Several scalars

`ComplexProperty` gives each stored member a column in the owner's table without assigning a key
(`NoConfiguration_FlattensAValueObjectAsAnOwnedType`).

```csharp
builder.ComplexProperty(session => session.EnrollmentPeriod, periodBuilder =>
{
    periodBuilder.IsRequired(false);
    periodBuilder.Property(period => period.OpensAt)
        .HasColumnName("EnrollmentOpensAt")
        .HasPrecision(7);
    periodBuilder.Property(period => period.ClosesAt)
        .HasColumnName("EnrollmentClosesAt")
        .HasPrecision(7);
});
```

- Name every column explicitly, and give text its length.
- Optionality belongs to the complex property (`IsRequired(false)`), not to its members: an absent
  `Bio` is a null `Bio`, while a `Bio` that exists keeps a required `Value`.
- An optional complex property needs at least one required member. EF Core reads an absent value
  as every column null, so it cannot tell an absent value from one whose members are all null.
  EF Core's own way out is a discriminator column, which nothing here uses: a value object with no
  required member is a question to raise, not a column to add in passing.
- Every stored moment declares `HasPrecision(7)` rather than inheriting a default (ADR 0005,
  `EveryMomentTheModelStores_IsStoredAtFullPrecision`).
- A member that is itself a typed identifier converts inside the complex property, as `PhotoId`
  does.
- EF Core binds the value object's own constructor, whose parameters name the properties. Nothing
  is added to the domain for it.

## 4. A collection of flat values

For Scheduling histories such as `SeatChanges`, verify that the constructor rejects invalid values
and that the mapping preserves JSON keys and order. Keep the document reader when the factory checks
a complete decision across nullable fields, as for absence reports (ADR 0193).

In Catalog, map `Topics` as a complex collection in a JSON column on the owner's row (ADR 0107,
`NoConfiguration_OwnsACollectionOfValueObjects`). An owned collection gave each value an identity,
and two trainings sharing one `Topic` instance silently lost topics when saved together.

```csharp
builder.Ignore(training => training.Topics);
builder.ComplexCollection<List<Topic>, Topic>(TopicsField, topicsBuilder =>
{
    topicsBuilder.ToJson("Topics");
    topicsBuilder.Property(topic => topic.Name)
        .IsRequired();
});
```

- Map the aggregate's private field, because EF Core sets a complex collection only through an
  `IList<T>` and the aggregate exposes a read-only view. Declare the field's name once, as an
  `internal const` on the configuration, and ignore the public property.
- A reader that projects the collection names the field too, through `EF.Property`. SQLite cannot
  unpack JSON inside a query, so the readers the SQLite suite runs read the column whole and map in
  memory; `StoredTopics.ReadFromTheirColumn` rewrites the application's projection for the CQRS
  host. Check `StoredTopics` before writing a query that filters on such a collection.
- Nothing filters trainings by topic from this column: the catalog filters through the search
  index's own table. A value a query has to find belongs in a column, here or in a read model.

## 5. A value object made of value objects

EF Core 11 builds a complex type through a constructor of scalar properties and cannot bind a
complex property to a constructor parameter, so a value object whose parts are value objects fails
the model. The way out is not a parameterless constructor. It is one JSON document in one converted
column, written from a storage shape and rebuilt through every factory (ADR 0115).

```csharp
builder.Property(session => session.Delivery)
    .HasConversion(delivery => DeliveryDocument.Write(delivery!), json => DeliveryDocument.Read(json));
```

The document is an `internal static class` named for what it stores, usually its column, declared beside the mapping (`AttendanceEntriesDocument` writes the column `Entries`, `OccurrenceOutcomeDocument` the column `Outcome`):

- `Write` builds private `sealed record Stored*` types and hands them to `StoredDocument.Write`.
- `Read` calls `StoredDocument.Read<Stored*>(json, Column)`, then every factory of every part, each
  through `StoredValue.Read(..., Column)`. A row the domain would refuse today fails the read and
  names the column, composite rules included
  (`EveryStoredDocument_IsRebuiltThroughTheDomainsFactories`).
- A storage shape holds text, numbers, moments and other storage shapes, never a domain type, typed
  identifiers included: an identifier is stored as its `Guid`
  (`NoStoredDocument_HoldsADomainType`). A shape several documents share is a record of its own, as
  `StoredSchedule` is.
- No serializer is ever handed a domain type, so renaming a domain property cannot change what is
  stored.

**A storage shape is a contract with the rows already written.** Changing one takes a migration
that rewrites the documents, and the model snapshot will not ask for it.

**Nothing goes in a document that could have been a column.** The parts leave the relational
surface: no index covers them. `OccurrenceSchedule` stays two columns because queries order and
compare them. A read model that needs a part as a column keeps its own copy.

## 6. A collection of such values

One document too, mapped on the aggregate's field with a comparer:

```csharp
builder.Ignore(calendar => calendar.Commitments);
builder.Property<List<CalendarCommitment>>(CommitmentsField)
    .HasColumnName("Commitments")
    .HasConversion(
        commitments => CommitmentsDocument.Write(commitments),
        json => CommitmentsDocument.Read(json),
        ValueList.Comparer<CalendarCommitment>())
    .IsRequired();
```

The comparer is not optional. A converted column is compared whole and by reference; the aggregate
keeps one list for its whole life, so without `ValueList.Comparer` the tracker never sees an added
or removed value and nothing is written.

Keeping the collection on the root's row is also what lets the row version settle two writers: two
reservations racing for one slot both rewrite `Commitments`, and the second loses.

## 7. An entity inside an aggregate

An entity has an identity, so it has rows of its own, and they live and die with the root:

- `HasMany(...).WithOne()` with a shadow foreign key declared as a constant, required, with
  `DeleteBehavior.Cascade`; the domain declares no navigation back to the root.
- `Navigation(...).AutoInclude()`, so no caller can hold an aggregate missing the part its rules
  need.
- The identifier is `ValueGeneratedNever()`. The domain hands the entity its identifier and the
  tracker finds it in the root's collection; a key the tracker believed it generates would make a
  new entity look stored and write it as an `UPDATE` of a row that does not exist.
- The entity keeps one constructor naming its identifier, and its factory sets the complex
  properties, as `TrainingOccurrence.Plan` does.

## 8. What never to write

- `OwnsOne` or `OwnsMany`, for any shape.
- A `ComplexProperty` nested in another for a value object made of value objects. EF Core allows
  the nesting only for a type it can fill property by property; here the value object keeps its one
  constructor, EF Core 11 cannot bind a complex property to a constructor parameter, and the model
  fails to build. That shape is a document (section 5).
- A parameterless or second constructor on a value object, or `= null!` on its properties
  (`EveryValueObject_DeclaresOnePrivateConstructor`).
- A converter answering `null!` or `default!` for a value the factory refuses.
- `JsonSerializer` over a domain type, or a `Stored*` record with a domain type in it.
- A converter packing several scalars into a string of its own format; a persistence model that
  doubles the aggregates. Both were considered and refused in the records above.
