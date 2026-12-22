# 0205 — Close a room without moving the classes already booked in it

- **Status:** Accepted
- **Amends:** [0195](0195-hold-one-occurrence-elsewhere-when-its-room-is-lost.md)
- **Date:** 2026-12-22

## Context

A managed room is a `RoomCode` that a published session books on each of its dates (SES-28). Only
another class can make a room unavailable. When it is painted or its building is shut, trainers go on
booking it, and each learns of it on the day.

[Issue #360](https://github.com/maxime-poulain/TrainingHub/issues/360) asks for a period during
which a room, or every room of a site, cannot be booked. The classes already there must be shown and
never moved or canceled silently, and two requests at once must not leave a class in a closed room
unnoticed. ADR 0195 lets one class move to any managed room that is free, and says nothing of a closed one.

## Decision

**A room can be closed for whole days; no new booking enters them, and the classes already there stay until somebody moves or cancels them.**

- **`RoomClosure` is an aggregate of Scheduling.** It holds one to fifty room codes, a `ClosurePeriod`, a
  reason and its author. The administration alone declares it. Its days are whole and in Brussels time,
  the first and the last included.
- **A site is closed by naming its rooms.** Nothing in the model knows which rooms a site has: a room is a
  code that trainers write.
- **A closure takes the lock that bookings take.** `RoomClosureChange` locks each room with `LockRoomAsync`, in
  one order, and saves before it lets go. A booking that saved first is among the classes affected. One
  that comes after reads the closure and is refused with `RoomClosure.RoomClosed`.
- **One method compares a room's bookings and its closures.** `RoomReservation.CheckAsync` serves
  publication, planning, repeated dates, reschedules, a change of place, a class held elsewhere and a
  replacement.
- **A class that keeps its room and its hours is not a new booking.** Its session can still change its seats
  or its description during a closure.
- **The affected classes are read, never stored.** They are the bookings of the closed rooms that have not
  begun, so the list shortens as organizers act. The trainer of each session concerned is emailed.
- **A closure is lifted, never edited or deleted.** Lifting it frees the rooms at once and keeps who did it.

## Consequences

- SES-30 to SES-34 and NOT-51 are implemented. This amends ADR 0195: a class is held elsewhere only in a
  room that is open.
- Closing a room for half a day closes it for the day.
- Rooms closed by mistake, or for too long, are reopened and closed again. A trainer may book them in between.
- A code with a typing error closes a room nobody uses, and nothing says so. The empty list of affected
  classes is the only hint.
- The reason is read by the administration alone, because it may name somebody. A trainer who is refused reads
  that the room is closed. They do not read until when.
- Participants hear nothing of a closure. They are told when their class moves or is canceled, by the
  notices that exist. Lifting a closure writes to nobody.

## Alternatives considered

**Book the closed room with a fictitious session.** It is what the code allowed, and nothing would be added.
Rejected: the booking would be refused as long as one real class is there, which is when the closure matters.

**Refuse to close a room while classes are booked in it.** No class would ever be in a closed room. Rejected:
a burst pipe does not wait for ten trainers to act.

**Cancel or postpone the classes concerned.** Rejected by the issue: whether a class moves, waits or
is given up depends on the people who come to it.

**A register of sites and rooms.** A site would be closed in one gesture, and a wrong code refused.
Rejected for now: every session's place would have to refer to it, and the issue asks for a closure. A second
need for the register reopens this choice.

**Days and hours.** It would cover a morning of maintenance. Rejected: every closure described in the issue
lasts for days, and hours would raise the clock changes for a case nobody asked for.

## Verification

`RoomClosureRules.EveryBookingOfARoom_ReadsItsClosures` reads the compiled calls. It was made to fail by
comparing the bookings directly in `OccurrenceVenueChange` instead of `RoomReservation.CheckAsync`.
`RoomClosureRules.NoClosure_ChangesASession` was made to fail by saving each affected session in
`RoomClosureChange`.

`RoomClosurePersistenceTests` runs a closure against a booking in both orders on SQL Server, and closures that
share rooms at the same moment. `RoomClosureChangeTests` holds the other rules in both stacks, and
`RoomClosureTest` reads them over HTTP on both hosts.
