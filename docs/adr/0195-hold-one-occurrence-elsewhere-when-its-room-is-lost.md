# 0195 — Hold one occurrence elsewhere when its room is lost

- **Status:** Accepted — amended by [0205](0205-close-a-room-without-moving-the-classes-already-booked-in-it.md): a class is held elsewhere only in a room that is open; amended by [0211](0211-hold-a-place-for-a-make-up-class-from-its-proposal.md): until enrollment is settled, the new room must also leave the minimum within reach beside the guests
- **Amends:** [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md), [0141](0141-give-only-the-room-a-capacity.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md)
- **Date:** 2026-12-22

## Context

The first enrollment freezes a session's mode, place and room (SES-17), because participants chose
them. A burst pipe does not wait for that. The trainer could then cancel a class that a nearby room
would have saved, or meet the participants at a door nobody announced.

[Issue #313](https://github.com/maxime-poulain/TrainingHub/issues/313) asked who may move a class,
with what notice, and what the participants may do about it. The owner decided: the responsible
trainer or the administration, with a reason, without a minimum notice, until the class begins. In a
hybrid session a participant may then switch to the remote room until the start. No new refund
follows.

## Decision

**One occurrence of a published session may be held in another place until it begins, and the
session's own place, mode and other occurrences stay as they are.**

- **The occurrence carries its own place.** `TrainingOccurrence.ReplacementVenue` holds an
  `OccurrenceVenue`, a location and the capacity of its room, and `VenueChanges` keeps each move with
  its previous and new place, reason, author and instant. `DeliveryConfiguration.At` answers how that
  day is delivered. Ordinary edits stay frozen, and a session with several unusable days is moved
  one day at a time.
- **The new room seats whoever is expected.** Fewer seats than are taken that day, seats on offer
  included, refuse the move. The capacity of a day is that of the room it is held in, which amends
  ADR 0141.
- **The trainer can get there, and the room is free.** The move goes through
  `TrainingSessionPlanningDomainService`, which checks the journeys of whoever teaches the class. A
  managed room is booked under the same lock as any other (SES-28).
- **The remote room is open until the class begins.** A participant may leave the moved class's room
  for the remote one after the forty-eight hours of ADR 0142 have run out. The way back keeps the
  ordinary limit, and only the moved day is concerned.
- **Every reader names the place of the day.** The way in, the reminder, the calendars and the
  journeys between two classes read the occurrence's own place before the session's. This amends
  ADR 0138. The open offer names its town and
  its venue, and never its street or its room (ADR 0128).
- **An occurrence that awaits a date moves nowhere.** Neither a journey nor a booking can be checked
  without one.

## Consequences

- SES-29 and ENR-63 are implemented, NOT-30 is settled, and SES-17 names its exception.
- Participants who come to the room and the trainers read the new place at once. The reason is read
  by the organizers alone, because it may name somebody.
- A participant whose journey becomes too short is warned and keeps their seat, as after a change of
  date (ENR-60).
- A participant of an on-site session who cannot reach the new place has no remote room to switch to.
  They may report an absence, and nothing is owed. The cost is accepted by the owner.
- The occurrence gains columns for its place and a document for its moves. Existing occurrences have
  none and are held where their session is.

## Alternatives considered

**Unfreeze the session's place**, keeping one place per session. No type is added. Rejected: it
moves every other class too, and forgets what the participants agreed to.

**Require forty-eight hours' notice.** Participants could plan. Rejected: the reason for the move is
one that gives no notice, and the refusal would leave cancellation as the only way out.

**Turn the class remote when the room is lost.** Nobody travels. Rejected: a class on site may need
what the room holds, and a participant who chose the room did not agree to a screen.

**Offer a refund to whoever cannot follow.** It would compensate a longer journey. Rejected by the
owner: the class is given, and the ordinary rules on leaving still apply.

## Verification

`OccurrenceDecisionRules.AnOccurrenceHeldElsewhere_MovesAlone` moves one of two occurrences and reads
the session's delivery and the other day. It was made to fail by moving
every occurrence of the session in `TrainingSession.ChangeVenue`.

`OccurrenceVenueChangeTests` holds the capacity, the journeys, the instants and the switch to the
remote room. `AttendanceTest` moves a day over HTTP on both hosts and reads it from every side.
