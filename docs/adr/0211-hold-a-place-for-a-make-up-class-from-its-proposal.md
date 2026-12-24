# 0211 — Hold a place for a make-up class from its proposal

- **Status:** Accepted
- **Amends:** [0141](0141-give-only-the-room-a-capacity.md), [0195](0195-hold-one-occurrence-elsewhere-when-its-room-is-lost.md), [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md)
- **Date:** 2026-12-23

## Context

A participant marked absent makes up the class as a guest of another session (ADR 0200). The trainer of
that session proposes one of its classes, and the participant had twenty-four hours to confirm it. The
proposal held no place: the room was checked again at confirmation, so somebody who answered within the
hour could still read that the room had filled up meanwhile.

Nothing limited the number of proposals within the ninety days, and nothing protected the minimum. In a
room of ten that needs ten participants, one guest leaves nine places, and the session can no longer
reach its minimum however many people want to enroll.

The project owner decided to hold the place, to give three days and three proposals, and to keep the
minimum within reach ([Issue #389](https://github.com/maxime-poulain/TrainingHub/issues/389), ENR-100 to
ENR-104).

## Decision

**A make-up proposal holds one place on that date for three days, counted by the host occurrence like a
guest's, and a missed class gives three such proposals at most.**

- **The proposal takes the place, and the confirmation keeps it.** `EnrollmentDomainService` seats the
  guest in the save that records the proposal. A confirmation takes nothing more, unless the participant
  chooses the other kind of seat. The deadline never passes the start of the class.
- **The occurrence counts its guests beside its seats.** `OccurrenceOccupancy` holds the onsite seats,
  the remote seats and, among the onsite ones, those of guests. One value moves both counts, so neither
  can drift from the other. A place held and a place confirmed count the same.
- **The room is asked first, and a hybrid session offers a remote seat once its room is full.** Places
  reserved for the waiting list are never free (ADR 0172). A remote guest leaves the minimum alone (ADR
  0141).
- **In a session held in a room alone, the capacity less the guests never falls below the minimum until
  enrollment is settled.** The number enrolled plays no part. The refusal is
  `TrainingSession.GuestsLeaveTooFewSeats`. A higher minimum and a smaller room are held to the same
  limit, the room of one occurrence held elsewhere included.
- **Settlement ends that limit, not the close.** `TrainingSession.EnrollmentSettled` is the boundary.
  Between the close and the settlement the session is not confirmed yet, so the limit still holds.
  Afterward the minimum decides nothing more (ADR 0121), and only a free place is needed. The owner
  decided this on 23 December 2026.
- **A proposal waits until enrollment is open to everybody** (`EnrollmentPeriod.HasOpenedAt`), so that a
  make-up never overtakes the members who wait for a seat.
- **A participant has one make-up place in a class at most.** `ProposeMakeUpAsync` refuses a class where they
  already have one, proposed or confirmed, for another of their absences (`MakeUp.PlaceAlreadyHeld`). A second
  place there could never be confirmed, and its silence would use a proposal. `HoldsAMakeUpPlaceAsync` answers
  the fact. The proposal writes the host session's row, so of two at once only one is saved.
- **Only what the participant decides uses one of the three.** A proposal declined or left without an
  answer counts, and so does a class confirmed and then given up or missed. A class the trainer cancels
  or moves, a refusal by the trainer and a request taken back before any proposal count for nothing.
- **A class without a date or a trainer is lost already, so leaving it is free.** That holds for a
  proposal declined and a booking given up while the class is in that state, and for silence when it is
  in that state at the deadline. A class nobody came to teach was without a trainer at its start,
  whichever worker reads it first.
- **A class that moves keeps the place.** The participant has three fresh days to answer, never past the
  new start, and any answer to that move is free, silence included. A class confirmed at its new date and
  then given up counts like any other.
- **Enrolling in the host session takes the seat in place of the one held.** The save that seats the
  participant gives back what that session holds for them, and the request opens again for free. A lapsed
  proposal counts as it would have. This holds for an open enrollment, a transfer, a waiting-list offer
  and a late invitation. Members who wait still come first, and a refused enrollment changes nothing. A
  class already confirmed stays a commitment, and refuses the enrollment.
- **Their own request for a seat does not stop them.** Whoever takes an onsite place held for them while they
  wait for a seat follows the seats already offered and the requests made before their own, never their own
  request or a later one. `TrainingSession.ReserveSeat` is told who the holder is. Without a request of
  their own, they follow everybody who waits.
- **`EnrollmentSettlementWorker` gives lapsed places back**, through `MakeUpSettlement`, one host
  session per save. A proposal, a refusal, a cancellation or a move that reaches a lapsed proposal first
  gives the place back in its own save, by the same rule. The place returns once, to the waiting list
  first.

## Consequences

- **A participant who answers in time keeps their place.** Only a class that moved or awaits a date or
  a trainer, their other commitments and enrollments, and a change of seat can still refuse it.
- **A participant who does not answer keeps a place empty for up to three days**, nine in all for one
  absence, and three more each time the trainer moves the class. Anybody else's onsite enrollment in the
  whole session is refused meanwhile when that was the last place on that date. Declining frees it at once.
- **The trainer cannot take a proposal back.** One made by mistake keeps its place until the participant
  answers, the class moves or is canceled, or the time ends.
- **A lapsed place counts for up to a minute more.** The worker polls every minute by default. Both sides
  already read that the time has passed, and confirming is refused from the deadline on, but nobody else
  can take the place before the worker, or an action on that proposal, gives it back. A host that is down
  makes that minute longer.
- **A class that loses its date or its trainer keeps the place until the deadline.** The participant may
  leave it for free meanwhile. The state at the deadline decides what silence costs: it counts once a
  trainer was found again before then.
- **A change of trainer between the deadline and the worker is read as if it came before.** Nothing records whether a
  class had a trainer at a past instant. If a class without one gets one, moves or is canceled alone within
  that minute, silence counts. If its trainer reports an absence then, silence is free.
- **The public offer counts a held place as taken, for everybody.** It is anonymous, so it cannot say whose
  place it is. In front of a full room, the training's page reads the signed-in member's own enrollments,
  and offers the enrollment to the one whose place is held there. It cannot tell whether the other dates
  have room: the server decides, and after such a refusal the page offers the waiting list again.
- **No email says that a request opened again because its participant enrolled.** The one sent for a lost
  class would announce that it will not take place. Both sides read the open request on their screens.
- **A place held survives a later move of the opening.** The trainer may move the opening of a session nobody
  has enrolled in yet. The guest keeps the place and may confirm before the new opening, because the
  proposal was made while enrollment was open to everybody (ENR-104).
- **A corrected exclusion can leave somebody with a seat and a place held in the same session.** Excluded
  from it, they may be proposed one of its classes. If the exclusion is then corrected, their seat, which was
  never released, stands beside the place held. Confirming is refused, and silence uses a proposal.
- **The host session is held from the proposal on.** It cannot return to draft, and its schedule, mode and
  place freeze while the place is held, before anybody has confirmed (LIF-05, SES-16, SES-17).
- **A session held in a room alone whose minimum equals its capacity hosts no guest before it is
  settled.** The trainer proposes a class of another session.
- **A departure after the close settles a session that met its minimum before the worker does** (ADR
  0161). The limit ends at that instant too.
- **The confirmation, the settlement and every other claim on the place meet on the row version of the
  host session.** One wins, and the other reads again.
- **A proposal pending at deployment keeps its twenty-four hours and holds no place.** The migration
  counts the guests already booked and gives nobody a place that might not exist. Until those hours
  pass, the screens say that a place is held for such a proposal while confirmation still checks the
  room. Its lapse uses none of the three. If the trainer moves its class, the request opens again, and the
  next proposal holds a place. Such a proposal does not keep its session, which may be discarded meanwhile:
  the settlement then ends it with no place to give back. A place held in a session that is gone stays an
  error.
- **Every absence starts at zero.** Proposals refused or lapsed before this change are not counted.

## Alternatives considered

**Hold no place, for twenty-four hours**, as the code did. No seat is ever empty for nothing. Rejected:
the participant could accept in time and still be refused, and one day is short to arrange another.

**Keep a separate list of holds on the session, judged by the clock.** No worker would be needed to give
a place back. Rejected: every reader of the room, the queries included, would have to subtract the holds
still alive, and the waiting list would only move when somebody else touched the session.

**Hold the place in `MakeUp` alone.** The host session would not change. Rejected: an enrollment and a
proposal could then take the last place together, because nothing they both write would settle the race.

**Put the guest on the waiting list with a live offer.** The reservation exists already. Rejected: such
an offer reserves a seat on every occurrence and belongs to a member who wants the whole session.

**Count the guests of a date by querying the make-ups.** No second count to keep. Rejected: the session
would judge its minimum on a fact read before its own save, and two proposals at once would both pass.

**Let the limit on the minimum last until the class.** One rule with no boundary. Rejected by the owner:
once the session is confirmed, a free place kept from a guest protects nothing.

**End that limit at the close.** Nobody enrolls after it. Rejected: until settlement the session may
still be canceled for its minimum.

## Verification

Both rules are in `EnrollmentRules`. `NoCode_SeatsAGuestExceptTheEnrollmentsDomainService` reads the
compiled calls, and now covers giving a place back, changing its kind and letting a proposal lapse. It
was made to fail by a lapse of `MakeUp` that released the place directly.
`AProposal_HoldsOnePlaceForThreeDays_AndTheThirdIsTheLast` asks the compiled domain. It was made to fail
by a proposal that took no seat, by a delay of one day, by four proposals and by a limit one place too
low.

Tests hold the rest. `MakeUpTests` holds the instants, what counts among the three, each path that moves
a guest's seat, and the limit just before and just after the settlement. `MakeUpSettlementTests` shows
that one session that fails does not stop the others, and that a proposal whose session is gone is settled once.
`MakeUpReadTests` holds who already has a place in a class. On SQL Server, `MakeUpPersistenceTests` races two
proposals, a proposal against a change of seat and an offer, a confirmation against the settlement, and
an enrollment against the same participant's answer. `HeldPlacesMigrationTests` counts the guests of
classes that have moved or were canceled.
`AttendanceTest.AProposal_HoldsAPlace_AndThreeAreTheMost` follows three proposals on both hosts.
`HeldPlaceEnrollmentTests` reads the full room as the participant, another member and a visitor.
