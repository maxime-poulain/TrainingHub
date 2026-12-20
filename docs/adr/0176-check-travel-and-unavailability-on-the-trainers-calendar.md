# 0176 — Check travel and unavailability on the trainer's calendar

- **Status:** Proposed
- **Date:** 2026-12-20

## Context

A trainer finishes in Brussels at noon and is booked in another city at 12:30.
Neither session sees the other. The calendar accepts the second commitment because
the two intervals do not overlap. It also forgets the first one as soon as it ends.

[CAL-08 through CAL-11](../functional/scheduling-rules.md#travel-and-unavailability)
require 60 minutes to travel and allow a trainer to declare unavailability even
when an occurrence is already planned. The trainer must see what needs to move.
The calendar currently knows the schedule of a commitment and its identifiers.
It knows neither the place nor the trainer's periods of unavailability.

## Decision

**We propose that the trainer's calendar check travel and own the intervals when
the trainer is unavailable.** The rules below describe the proposed implementation.

- Carry only the location needed for the comparison on each commitment. Compare
  normalized physical addresses for onsite and hybrid delivery. Two classes at
  the same address may touch. Remote teaching requires no trip, occupies the
  trainer's time and cannot supply travel time between two physical locations.
- Check both sides of a candidate, even when dates arrive out of order. Keep the
  last physical commitment long enough to enforce travel after it ends. Recheck
  the commitments when the trainer supplies or changes a draft's delivery and
  before publication. A missing address in a draft cannot prove a journey feasible.
- Record a private interval with a start and an exclusive end. Store no diagnosis,
  reason or certificate. Show the trainer the existing commitments that overlap
  the interval. Derive the list from the calendar so a moved occurrence drops
  off it. Block new overlapping reservations, including moves and repeated dates.
- Save the declaration against the calendar's version. If a simultaneous reservation
  wins, refresh the calendar before retrying. If the declaration wins, a competing
  reservation must see the block. The declaration itself changes no session and
  produces no participant notice.

## Consequences

[ADR 0117](0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)
keeps session and calendar changes together. Before accepting this proposal, amend
that record and its architecture checks to cover changes of delivery that affect
commitments and the separate calendar operation for unavailability. Keep both
application stacks on the same domain rules.

Existing commitments will need location data before travel checks can be enforced.
The current cleanup of ended commitments must preserve enough information for a
trip still in progress. Both decisions affect persistence.

## Alternatives considered

**Check in Planning alone.** A second request can reserve the time after preview.
A direct API request would also bypass the check.

**Decline the declaration until the trainer moves every occurrence.** This leaves
the trainer open to more bookings while they arrange replacements.

**Cancel conflicting sessions automatically.** One conflict would end unrelated
occurrences and enrollments before the trainer could choose a replacement date.

## Verification

Before acceptance, exercise both hosts at 59 and 60 minutes, at the same address,
with remote teaching between locations, after cleanup and on a change of delivery.
Race a reservation against a declaration. Verify that only the trainer sees the
conflicts, rescheduling clears them, and no session or enrollment changes when the
trainer declares unavailability. Extend the session and calendar architecture checks
to distinguish a declaration from a change that must update both aggregates.
