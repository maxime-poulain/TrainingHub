# 0210 — Hold an offered seat for three days while enrollment is open

- **Status:** Accepted — amended by [0213](0213-serve-the-members-who-waited-before-the-next-session-opens.md): a seat held before enrollment opens to everybody has deadlines of its own, and the seats published do not subtract it
- **Amends:** [0141](0141-give-only-the-room-a-capacity.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md), [0172](0172-offer-a-place-in-a-full-room-to-the-next-waiting-member.md)
- **Date:** 2026-12-23

## Context

When a seat in a full room becomes free, Scheduling offers it to the first eligible waiting member and
holds it for them (ADR 0172). The code has worked that way for some time, while the record stayed
Proposed. It holds the seat for twenty-four hours, or until enrollment closes when that comes first.

Twenty-four hours is short for a session of several days. The member has to read the email, look at the
dates and the price, and often ask an employer. Whoever answers on the second day finds their turn gone.

The same twenty-four hours were written twice in `TrainingSession`, once for that offer and once for the
invitation a trainer sends after the close (ADR 0192). Nothing told the two apart.

The project owner confirmed the rule of ADR 0172 and decided on three days for the ordinary offer alone
([Issue #390](https://github.com/maxime-poulain/TrainingHub/issues/390), WAI-15).

## Decision

**A seat offered from the waiting list while enrollment is open is held for three days, or until
enrollment closes when that comes first.**

- **ADR 0172 is accepted, and only its duration changes.** Its order, its reservation, its acceptance and
  its outbox stand.
- **Each member in turn gets three days of their own.** A seat declined or left without an answer goes to
  the next member, whose three days start when the seat is offered to them. Once nobody waits, the seat is
  open to everybody.
- **Three days are seventy-two elapsed hours.** An offer made on a Saturday at 10:00 in Brussels, the day
  before the clocks go forward, ends on Tuesday at 11:00. In autumn it ends at 09:00. The email and the
  screen show the exact deadline.
- **Both deadlines are exclusive.** The last instant to accept is the one just before.
- **An invitation sent after the close keeps its twenty-four hours, or the first start** (ENR-61,
  ADR 0192).
- **Each duration has a name**, `TrainingSession.SeatOfferDuration` and
  `TrainingSession.LateInvitationDuration`, and is written once.
- **An offer keeps the deadline it was given.** The deadline is stored with the offer, and every reader
  compares that value with the present instant. Nothing computes it again. An offer made before this
  change ends after its twenty-four hours, and no migration runs.

ADR 0172 announced two amendments that its acceptance would need. This record makes them.

- **ADR 0142 counts the seats left in the room. The seats on offer are now subtracted too**: for the
  seats published, a direct enrollment, a change toward the room and the lowest capacity a trainer may set.
- **ADR 0141 leaves a member the remote seat alone when the room of a hybrid session is full. They may
  now also wait for the room.** The remote room still has no limit.

## Consequences

- **A seat can stay empty for three days per waiting member who does not answer.** Six silent members in
  a row use up eighteen days, and a chain of them can use up the whole enrollment period while somebody
  who would enroll at once is refused. Declining passes the seat on immediately, and nothing obliges a
  member to do it.
- **A session can reach its close below its minimum with a seat on offer.** An offer never counts toward the
  minimum (ADR 0172, WAI-06), and it can now be pending for longer.
- **More offers are ended by the close.** That is now every offer made in the last three days instead of
  the last one. Their members keep their place for an invitation after the close (WAI-07, ENR-61). An offer
  that runs out its three days before the close loses that place.
- **Exactly three days before the close, both deadlines are one instant and the member keeps their
  place.** The place is recognized by a deadline equal to the close. A close cannot move under an offer,
  because the first enrollment freezes the enrollment period and a waiting list needs a full room.
- **ADR 0186 keeps the ordinary rule for a session that awaits a new date**, and calls it the twenty-four
  hours of its day. That rule is now three days.

## Alternatives considered

**Keep twenty-four hours**, as the code did. The seat moves fast and is rarely empty for long. Rejected:
a member who is away for one day loses a turn they waited weeks for, and the owner decided otherwise.

**Hold the seat until enrollment closes.** Nobody is rushed. Rejected: one silent member would block the
seat for everybody behind them, for weeks.

**Three days for the late invitation as well.** One duration for every offer. Rejected: enrollment has
closed, the first class is near and the trainer needs an answer. The owner left it at twenty-four hours.

**Three calendar days, ending at the same time of day.** It reads better on the two weekends when the
clocks change. Rejected: the other delays of Scheduling count elapsed time, the exact deadline is always
shown, and one hour twice a year does not justify a second way of counting.

**Shorten each turn as the list grows or the close approaches.** It limits what a silent chain costs.
Rejected: a member could not know how long they have before the email arrives, and nobody asked for it.

**Extend the offers already made.** Everybody would get three days at once. Rejected: the deadline was
sent by email, and moving it would contradict what the member and the next in line were told.

## Verification

Both rules are in `EnrollmentRules` and ask the compiled domain.
`EveryOrdinaryOffer_LastsThreeDaysOrUntilTheClose` holds this record. It was made to fail by giving
`SeatOfferDuration` twenty-four hours, then by giving the late invitation the ordinary duration.
`AReleasedSeat_IsHeldForTheFirstWaitingMember` holds ADR 0172. It was made to fail by offering the seat to
the last member first, then by leaving the offered seat out of the places protected from a direct enrollment.

They see one session at a time. The rest is proven by tests. `WaitingListTests` holds the instants around
three days, around three days before the close and across a change of the clocks, and failed on the old
duration. `SchedulingPersistenceTests.AcceptanceAndARivalForTheRoom_OnlyOneTakesTheHeldSeat` races an
acceptance against a direct enrollment and against a change into the room on SQL Server, each committing
first in turn. `EnrollmentTest.TheWaitingList_HoldsAReleasedSeatThreeDaysForEachMemberInTurn` follows two
members in turn on both hosts.
