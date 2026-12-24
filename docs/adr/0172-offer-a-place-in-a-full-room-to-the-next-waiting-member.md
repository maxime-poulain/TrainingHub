# 0172 — Offer a place in a full room to the next waiting member

- **Status:** Accepted — amended by [0210](0210-hold-an-offered-seat-for-three-days-while-enrollment-is-open.md): an ordinary offer lasts three days instead of twenty-four hours; amended by [0213](0213-serve-the-members-who-waited-before-the-next-session-opens.md): a request outlives its session and gives its member a priority in the training's next one
- **Date:** 2026-12-20

## Context

A member enrolls for every occurrence at one price. A two-day hybrid session may have room
on Monday and none on Tuesday. When a participant switches to remote on Tuesday,
the room can take one more member for the whole session. If Monday was also full,
that same switch frees only Tuesday ([ADR 0142](0142-let-a-participant-change-seat-for-one-occurrence.md)).
Today any eligible member can take a newly available seat.

The [waiting list rules](../functional/scheduling-rules.md#waiting-list) give the first
eligible member time to decide. Scheduling must protect the place during that time
without counting the member toward the minimum.

## Decision

**Scheduling offers each available onsite seat to the first eligible member waiting
for the whole session and holds it until acceptance, release or the deadline.**

- **Order entries within each session.** A successful join receives the next sequence
  number under the session's row version. The sequence breaks ties between simultaneous
  requests. Keep one live entry per session and `UserId`, enforced by a unique index.
  An offer belongs to that entry. A new entry after leaving gets a new identity and
  position, so an old invitation cannot accept a later offer.
- **Keep reservations separate from occupancy.** Subtract the onsite count on the
  fullest occurrence and one place per live offer from the room's capacity. Allocate
  any positive balance in order, skipping members who no longer qualify (WAI-02).
  Direct enrollment can use only the surplus. A move into the room can use any spare
  place on that day after protecting those offers. Apply the same protection to
  capacity reductions and to the public count of seats left.
- **Allocate in the change that frees capacity.** Include a withdrawal through account
  erasure, a refusal under [ADR 0147](0147-let-a-trainer-refuse-an-enrollment-for-a-motive.md),
  a seat change and an increase in capacity. Releasing an offer also advances the list.
  Every writer updates the session row and saves entries, enrollments and outbox facts
  together through `ISchedulingUnitOfWork`. A stale write commits none of them.
- **Use the deadline even when a worker is late.** Both hosts can process expired offers.
  Each decision uses one server instant (ADR 0113). At the earlier of the offer instant
  plus 24 hours and `EnrollmentPeriod.ClosesAt`, acceptance fails. Until the next offer
  is recorded, protect the next eligible member's place in availability reads, direct
  enrollments, seat changes and capacity edits. At close the list
  has no claim on capacity, even before cleanup. Cancellation or closure to newcomers
  has the same effect.
- **Accept through `EnrollmentDomainService`.** Both the layered Application Service
  and the CQRS command handler identify the caller and use the same domain decision.
  Recheck ownership of the offer, the deadline, eligibility and capacity, crediting
  the caller's own reservation exactly once. An invited member takes the onsite seat
  by accepting the offer. Enrolling remotely instead releases the reservation in the
  same save. Both paths start a confirmed `Enrollment` at the session's price
  (ADR 0127). The existing
  unique index on confirmed enrollments remains in force.
- **Stage the offer in Scheduling's outbox.** The invitation consumer checks the offer
  is still current and reads the member's address and language at delivery. Retrying
  delivery neither grants another seat nor extends the deadline. A confirmed enrollment
  triggers the usual notices, whether the member accepts the onsite offer or enrolls remotely.

## Consequences

Waiting members can decline a session whose dates no longer suit them. A reservation
can leave a session below its minimum at close (ADR 0161). Every join competes with other
changes to the same session. Accepting this proposal will require amending ADR 0142's
availability calculation and ADR 0141's choice of actions for a full hybrid room.

## Alternatives considered

- **Keep direct enrollment alone.** This avoids a queue but rewards whoever checks
  availability most often.
- **Enroll the next member automatically.** This fills the room faster but commits a
  member to the current dates and price without their acceptance.
- **Email everyone waiting.** The fastest reader wins, regardless of when they joined.
- **Count an offer as a confirmed seat.** This reuses occupancy but can confirm a session
  at its minimum with members who never accept.

## Verification

The design is proposed. Before acceptance, exercise both hosts at the deadline and
at close, including a delayed worker. Race two hosts on SQL Server for the same
offer, a direct enrollment and a change into the room. Verify that only one member
can claim each place and that a losing transaction leaves no invitation to deliver.
