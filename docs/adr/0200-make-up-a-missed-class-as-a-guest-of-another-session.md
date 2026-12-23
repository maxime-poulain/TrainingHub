# 0200 — Make up a missed class as a guest of another session

- **Status:** Accepted — amended by [0207](0207-make-up-a-class-only-when-the-absence-was-reported.md): only an absence the participant reported before the class can be made up; amended by [0211](0211-hold-a-place-for-a-make-up-class-from-its-proposal.md): a proposal holds the place for three days instead of twenty-four hours without one, and an absence gives three proposals at most
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md), [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md), [0140](0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md), [0141](0141-give-only-the-room-a-capacity.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md), [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)
- **Date:** 2026-12-22

## Context

A participant who misses a class loses it, even when the same training gives an equivalent class a
week later. A member enrolls in a whole session and never in one occurrence (ENR-01, ADR 0127), so
the only answer was a second enrollment, at full price, for one class.

[Issue #322](https://github.com/maxime-poulain/TrainingHub/issues/322) asked for an individual
make-up. The owner decided: any recorded absence qualifies, justified or not, the trainer of the
session that hosts the participant designates the equivalent class, it starts within ninety days of
the missed one, the participant has twenty-four hours to confirm, the waiting list comes first, and
the make-up is free. [Issue #330](https://github.com/maxime-poulain/TrainingHub/issues/330) asked for
the absence and its make-up to be linked without counting the class twice.

## Decision

**A participant marked absent catches up in one class of another session of the same training, as a
guest who holds a place on that date alone, and the absence stays recorded.**

- **A small aggregate, `MakeUp`.** It holds the exchange between a participant and a trainer: the
  missed class, the class designated, the deadline and the answer. It names the enrollment marked
  absent and never the account, so whatever the enrollment forgets, the make-up forgets too
  (ADR 0184).
- **The place is counted by the host occurrence, and by nothing else.** `EnrollmentDomainService`
  takes it with the room check every other seat passes, reservations of the waiting list included.
  The host session's row version therefore settles a guest against an offer, a change of seat or
  another guest. The session's own count of participants does not move, so neither its minimum, its
  price nor its seats sold know the guest.
- **A proposal holds no place.** The room, the date, the overlaps and the travel are checked again at
  confirmation. A deadline that passes is read from the clock: no worker ends a proposal.
- **One open request per absence, held by a filtered unique index.** A request also writes the
  enrollment and the sheet it relies on, so an exclusion or a corrected mark at the same moment wins
  or loses as a whole.
- **The guest is marked on the host sheet, under their original enrollment.** The absence is made up
  once that sheet marks them present or late and the class was given. Nothing copies the result back:
  the participation summary reads both sheets.
- **What happens to the host class is answered in the same save.** A canceled class, or one declared
  not given, reopens the request. A new date releases the place and asks for a fresh confirmation.
  The end of the enrollment, or a mark corrected to something other than Absent, closes what is still
  open.

## Consequences

- ENR-74 to ENR-84, ATT-34 to ATT-37 and NOT-41 to NOT-44 are implemented.
- A guest who holds the last place in the room on one date refuses a new onsite enrollment in the
  whole session, since that seat is needed on every date (ADR 0142). The owner accepted that a
  make-up takes a place that is free on its date.
- An occurrence may count a seat no participant of its session holds. Whoever reads
  `TrainingOccurrence.Occupancy` reads people expected in the room, not enrollments.
- A session that hosts a guest keeps its promises to them: it cannot return to draft, and that class
  moves only through a recorded reschedule.
- The host trainer marks a guest without grading them, and a guest cannot ask for a review of that
  mark. A no-show leaves the absence unrepaired, and the participant may ask again within the ninety
  days.
- Requests for a training reach the trainer who offers it now. Only the trainer of the host session
  can propose one of its classes.

## Alternatives considered

**Leave a participant to enroll again**, as the code did. Nothing to build. Rejected: they would pay
for a whole session to follow one class of it.

**A second `Enrollment`, limited to one occurrence.** It would reuse the seat, the way in and the
reminder. Rejected: every reader of enrollments means a paying participant of the whole session. The
minimum, the refund, the roster, the thank-you and the waiting list would each need an exception.

**Record the make-up on the original `Enrollment`.** One aggregate fewer. Rejected: a trainer who
owns neither the enrollment nor its session would write to it, and each proposal would compete with
the participant's own changes.

**Hold the guests on the host `TrainingSession`.** The place and the person would share a row.
Rejected: the session would keep a participant's absence from somebody else's class, and an exchange
that has not chosen a class yet would belong to no session.

**Reserve the place as soon as the trainer proposes.** The participant could not lose it. Rejected by
the owner's order of priority: a proposal nobody answers would keep a place from the waiting list
for a day.

**Replace the Absent mark once the make-up is attended.** One total to read. Rejected by the owner:
the class was missed, and the sheet of its trainer says what happened that day.

## Verification

`EnrollmentRules.NoCode_SeatsAGuestExceptTheEnrollmentsDomainService` reads the compiled calls. It was
made to fail by a method of `MakeUp` that took the place and booked it directly.
`EnrollmentRules.AMakeUp_NamesTheEnrollment_AndNeverTheAccount` was made to fail by a `Participant`
property on `MakeUp`.

`MakeUpTests` holds the instants and the refusals, `MakeUpReadTests` the readers and the reactions to
the host class, `MakeUpServiceTests` and `MakeUpHandlerTests` both stacks, `MakeUpPersistenceTests` the
races on SQL Server, `AttendanceTest` the exchange over HTTP on both hosts, and `MakeUpScreenTests` and
`MakeUpRequestsTests` the screens of the participant and of the trainer.
