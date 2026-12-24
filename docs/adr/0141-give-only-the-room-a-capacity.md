# 0141 — Give only the room a capacity

- **Status:** Accepted — amended by [0142](0142-let-a-participant-change-seat-for-one-occurrence.md): the room's capacity is judged day by day, at enrollment, for a change of seat, for the capacity's floor and for the seats on offer; amended by [0195](0195-hold-one-occurrence-elsewhere-when-its-room-is-lost.md): an occurrence held elsewhere has the capacity of its own room; amended by [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md): the place of a guest who makes up a class counts in the room on that date, and against nothing remotely; amended by [0210](0210-hold-an-offered-seat-for-three-days-while-enrollment-is-open.md): a member may also wait for a seat in the full room of a hybrid session; amended by [0211](0211-hold-a-place-for-a-make-up-class-from-its-proposal.md): a place held for a make-up proposal counts in the room on that date like a guest's, and until enrollment is settled the minimum of a session held in a room alone must stay within reach beside those places
- **Amends:** [0128](0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md), [0136](0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md)
- **Date:** 2026-12-17

## Context

A session is delivered in a room, in a remote room, or in both (`DeliveryMode`). Until now
`DeliveryConfiguration` carried two capacities, `OnsiteCapacity` and `RemoteCapacity`, each required
by its mode, and `TrainingSession.ReserveSeat` refused a seat once the compartment it belonged to
was full. A hybrid session with a room of twelve and a remote room of twenty stopped at thirty-two
participants, and a remote session stopped at whatever number its trainer had typed.

The business said the second number means nothing. A room holds so many chairs; a remote room holds
whoever joins it. The trainer was asked for a figure nobody could justify, and a member was refused
a remote seat for a limit nothing imposed. In the business's words: drop the limit on remote
participants; only the number of seats counts, and it counts for the room.

Three things leaned on the two capacities:

- the minimum of participants was bounded by their sum (`TrainingSession.MinimumAboveCapacity`);
- ADR 0128 publishes, for each offered session, "the seats left on site and remotely";
- ADR 0136 carries in each seat fact "the seats of that kind taken and offered", which the trainer's
  notice prints as so many taken out of so many.

## Decision

**Only the room has a capacity. A remote room holds whoever joins it, and nothing counts its seats.**

- **`DeliveryConfiguration` keeps one capacity, `OnsiteCapacity`.** `Onsite` and `Hybrid` require
  it, and `Remote` refuses it, as before. The value answers two questions about itself:
  `Offers(choice)`, a seat in the room when it has a room and a remote seat when it has a remote
  room; and `CanSeat(participants)`, always with a remote room, within the room's seats without one.
- **A seat in the room is refused once the room is full. A remote seat is refused only when the
  session has no remote room.** `TrainingSession.ReserveSeat` compares the seats taken in the room
  with the room's capacity and compares nothing for a remote seat. Two members racing for the last
  seat in the room still meet on the session's row version (ADR 0127).
- **The session still counts both kinds of seat.** `SeatOccupancy` keeps `Onsite` and `Remote`. The
  remote count says how many participants follow remotely: the trainer reads it, the minimum counts
  it and the notices carry it. It is a count, and no longer a share of anything.
- **The minimum of participants is bounded by the room only in a session held in a room alone.**
  With a remote room any minimum can be met, since whoever finds the room full follows remotely, so
  none is refused. Taking the remote room away from a draft brings the bound back.
- **The room's capacity may grow, and may not fall below the seats taken in it.** Nothing changes
  for the room; the same rule for the remote room is gone with its capacity.
- **The offer publishes the seats left in the room, and nothing for the remote room.** This amends
  ADR 0128. `OfferedSessionDto.OnsiteSeatsLeft` is `null` for a session with no room, and the read
  model has no `RemoteSeatsLeft`. A session with a remote room is never full: the screen shows a
  hybrid session whose room is full as open, and offers its remote seat alone.
- **A seat fact carries the room's capacity for a seat in the room, and none for a remote seat.**
  This amends ADR 0136. `IParticipantSeatFact.Seats` is nullable. The trainer's notice counts a seat
  in the room out of the room's capacity, and a remote seat among the remote participants.
- **Nothing stored is rewritten.** The `Delivery` column is a document (ADR 0115). A document
  written earlier still carries `RemoteCapacity`, and the reader leaves that part aside. A fact
  staged earlier for a remote seat still carries a number, and the notice ignores it for a remote
  seat. No migration runs.

## Consequences

- The trainer no longer types a remote capacity, and the delivery form loses the field.
- **The HTTP contract changes.** `ChangeTrainingSessionDeliveryHttpRequest` and
  `TrainingSessionDeliveryHttpResponse` lose `remoteCapacity`, and `OfferedSessionHttpResponse` loses
  `remoteSeatsLeft`. The generated client changes in the same commit. A caller that still sends
  `remoteCapacity` is not refused: the property is read by nothing.
- **Nothing bounds the remote participants of a session.** A remote or hybrid session closes when
  its enrollment period closes, and never for being full. A trainer who wants a small remote group
  has no lever for it. This is the cost the business accepted. A limit on the size of the group, if
  it is ever asked for, is a new decision about the session as a whole, and it would not bring the
  remote capacity back.
- The refusal `TrainingSession.MinimumAboveCapacity` now guards less: a hybrid session may state a
  minimum its room could never hold.
- `TrainingSession.SeatsExhausted` now means one thing, that the room is full, and its message says
  so in the three languages.
- A stored document keeps a part nothing reads until its delivery is next saved.
- A participant can later change, for one day, between the room and the remote room without the
  move to the remote room ever being refused for want of a seat. That decision is not this one.

## Alternatives considered

- **Keep the remote capacity and exempt a change of seat from it.** The capacity would hold at
  enrollment and not afterward, so a session could count more remote participants than its limit.
  A number enforced on one path only is a rule nobody can state.
- **One maximum for the session, beside the room's capacity.** The business first described the
  rule this way: the participants never exceed a maximum, and the room may hold fewer. It then
  dropped the maximum. It would have kept a bound on the size of the group, at the price of a second
  number to type and explain. Nothing asks for it today, and adding it later touches nothing this
  record decides.
- **Keep the field, optional, an absent value meaning no limit.** Two shapes for one meaning, a
  form that must explain the difference, and a refusal path that only some sessions have.
- **Rewrite the stored documents in a migration.** It would remove a part the reader already
  ignores, by editing JSON text in SQL, for no change in behavior.

## Verification

- **`OnlyTheRoom_HasACapacity`**, in `EnrollmentRules`, reads the types. Scheduling's domain
  declares one property of type `Capacity`, `DeliveryConfiguration.OnsiteCapacity`, and no property
  of the backend names a capacity or seats left for a remote room. It was made to fail twice: by
  giving `DeliveryConfiguration` a `RemoteCapacity` property again, and by giving `OfferedSessionDto`
  a `RemoteSeatsLeft` property.
- `TrainingSessionSeatTests.ReserveSeat_ARemoteSeat_IsNeverRefusedForWantOfRoom` takes two hundred
  and fifty remote seats in one session, and
  `TrainingSessionSeatTests.ReserveSeat_AFullRoom_IsRefusedWhileTheRemoteRoomStillSeats` holds the
  room to its capacity beside it.
- `TrainingSessionRepositoryTests.ADeliveryStoredWithARemoteCapacity_StillReads_WithoutIt` reads a
  document written before this record.
