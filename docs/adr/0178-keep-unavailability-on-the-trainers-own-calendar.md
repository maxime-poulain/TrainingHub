# 0178 — Keep unavailability on the trainer's own calendar

- **Status:** Accepted
- **Date:** 2026-12-20
- **Amends:** [0117](0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)

## Context

[ADR 0117](0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)
gave the planning service exclusive access to calendar changes. At the time,
every entry represented an occurrence, and delivery and publication changed a
session alone. A trainer may now declare unavailability before planning anything.
A change of delivery can put two commitments in different cities.

## Decision

**Commitments change with the session. A declaration changes the calendar alone.**

The calendar exposes the three operations to declare, change and remove a private
interval. A declaration is a start, an exclusive end and an identifier. No medical
evidence or reason is collected. Overlapping commitments stay in place. The trainer
reads the affected occurrences from the current calendar. When the trainer leaves the catalog, Scheduling clears their private intervals
even if they never planned a session. Moving the occurrence
or withdrawing the declaration clears the conflict without a second write.

Planning, moving and rescheduling check the calendar. Delivery changes and publication
also go through the planning domain service. Use the physical address for onsite
and hybrid delivery. Count only free minutes toward a journey. Retain the last
physical destination and intervening remote teaching as long as they can affect
the next trip. [ADR 0176](0176-check-travel-and-unavailability-on-the-trainers-calendar.md)
records the alternatives for travel and existing reservations.

Both kinds of write use the same calendar row version. The first declaration can
create that row without a session. The empty calendar has an eight-byte zero version
and simultaneous first writes compete on the trainer key. A stale conditional
declaration requires a fresh read (ADR 0164).

## Consequences

The Scheduling migration fills the address of each existing commitment from its
session. It carries no venue instructions or remote access details. A rollback
preserves the former commitments and removes the new unavailability column.
A trainer must resolve any conflict explicitly. Declaring a period sends no notices
and changes no enrollment.

## Alternatives considered

A separate absence calendar would allow a booking and a conflicting declaration to
pass independent version checks. Keeping declarations on a session would require
inventing a session for a trainer who has never planned one. Storing a conflict flag
on each occurrence would require clearing it on either kind of edit.

## Verification

`SessionAndCalendarRules` protects the two paths. Exposing a commitment operation
directly on the calendar breaks the boundary. The shared HTTP scenarios exercise
the first declaration, a stale edit, conflicting bookings, rescheduling and the
60-minute travel boundary on both hosts. The migration test reads the upgraded
commitments and compares the former document after rollback.
