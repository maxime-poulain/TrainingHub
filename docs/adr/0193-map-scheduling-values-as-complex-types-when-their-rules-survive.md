# 0193 — Map Scheduling values as complex types when their rules survive

- **Status:** Accepted
- **Amends:** [0032](0032-flatten-a-value-object-as-a-complex-property-not-an-owned-entity.md), [0060](0060-look-inside-the-column-a-search-has-to-read.md), [0115](0115-store-a-value-object-made-of-value-objects-as-a-document.md)
- **Date:** 2026-12-22

## Context

An enrollment records seat changes as a JSON array. The occurrence identifier and both choices
each occupy a single JSON field. EF Core can bind them as scalars and retain the array on the
enrollment row. A calendar interval has the same shape. EF Core calls the private constructor
directly. Without its interval guard, a reversed interval loaded successfully.

## Decision

**Scheduling maps flat business values as complex properties and flat histories as JSON complex collections while preserving validation and stored names.**

- **Keep the existing columns.** Map optional `AgreedTitle.Value` and `MinimumParticipants.Count`
  through `ComplexProperty` and validate their members through the factories on read.
- **Preserve order and ownership.** Map `_seatChanges` and `_unavailabilities` as
  `ComplexCollection` on the owner's versioned row. Their constructors enforce the same
  invariants as the factories. Each instant is normalized to UTC.
- **Persist the name of a choice.** A delivery choice, session status or attendance mark has
  a stable domain name. Read that name through the corresponding domain lookup. Numeric
  aliases cannot identify which name was chosen. Typed identifiers retain their scalar keys.
- **Keep a document when direct construction loses information.** Delivery, outcome, attendance
  entries, evaluations, commitments, reschedules and corrected exclusions contain nested parts
  or histories. Cancellation and exclusion documents depend on the author and sequence of actions.
  Absence reports, attendance reviews and reprimands validate complete decisions across nullable
  fields. Direct materialization would bypass those checks. Replacement selections are arrays
  of identifiers. Changing them to objects would change the stored JSON. These mappings retain
  their readers under ADR 0115 until a replacement proves equivalent validation and compatibility.

## Consequences

The model snapshot changes while column types, nullability and JSON keys stay in place.
Constructor guards must remain consistent with the public factories. A client reading corrupt
history receives an exception. Commands with invalid input still return domain errors.

## Alternatives considered

**Convert whole histories.** This centralizes validation but hides the individual fields from
the model even when EF can bind them safely.

**Map every nested part directly.** EF Core 11 cannot bind a nested complex property to
a constructor parameter. A parameterless constructor would also bypass composite rules.

## Verification

`SchedulingValues_KeepTheirComplexMappings` inspects the SQL Server model.
Renaming the JSON column to `Periods` made it report `TrainerCalendar._unavailabilities`.
`AnInvalidStoredInterval_NamesItsColumn` checks reversed intervals.
`SeatChanges_KeepNamesAndRejectAnUnchangedSeat` checks the JSON and reads a corrupted row.
