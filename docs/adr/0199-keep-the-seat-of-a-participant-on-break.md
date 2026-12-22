# 0199 — Keep the seat of a participant on break

- **Status:** Accepted
- **Amends:** [0138](0138-give-each-participant-the-way-in-from-their-own-seat.md), [0140](0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md), [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)
- **Date:** 2026-12-22

## Context

A participant of a long session who is away for a few weeks had two answers. They could leave for
good (ENR-58), or report an absence for each class (ATT-30), stay expected on every sheet and be
marked absent by whoever took attendance. Until now, holding a seat for an occurrence and being
expected at it were one fact: the sheet, the reminder and the way in all read the seat.

[Issue #329](https://github.com/maxime-poulain/TrainingHub/issues/329) asked for a temporary break.
The owner decided: the seat is guaranteed on every date, the trainer responsible for the session
approves, a missed class is neither present nor absent, and a break without a return is refused.

## Decision

**A participant on break keeps the seat of every occurrence they miss, and is expected at none of
them, from the approval of the session's trainer until the return they named.**

- **A list of occurrences, never a range of dates.** `ParticipationBreak` holds the
  `TrainingOccurrenceId` and the start shown of each occurrence, and the one the participant returns
  for. A class moved past the return is still missed. A class moved into the period is not.
- **A record on the enrollment, whose status stays `Confirmed`.** `EnrollmentDomainService` reads the
  session, and only `Enrollment` changes. No seat, occupancy, price or commitment moves, so an early
  return cannot be refused for want of a place.
- **Two questions for two facts.** Who holds a seat is still asked of the seat. Who is expected is
  asked of `IsOnBreakFor` in the domain and of `SeatExpectedOn` in the projections. The sheet, the
  reminder, the way in, the reconfirmation and the notices about reaching a room ask the second. The
  offer, the occupancy, the overlapping commitments and the notices about a date ask the first.
- **An approval answers what was shown.** A start changed since the request, or a class that has
  begun, refuses the approval and saves nothing. Each change also writes the session's row, so a class
  moved at the same moment wins or loses as a whole.
- **A break never reaches the ledger of reminders.** The staging query passes over it without a
  waived row, and pages on, so an early return the day before a class is still reminded of.
- **The end of the enrollment ends the break**, in the same change, and correcting an exclusion
  revives none of it.

## Consequences

- ENR-67 to ENR-73, ATT-33 and NOT-39 are implemented.
- A seat stays empty while its holder is away, and nobody waiting is offered it. The owner accepts
  that cost: the participant paid for the whole session.
- A new reader of enrollments has to choose between the two questions. The compiler cannot tell it
  which one it means.
- The trainer reads two lists on a sheet, the participants expected and the ones on break. Closing
  the sheet marks the first alone, and a statement of attendance proves nothing for the second.
- The breaks are one JSON document on the enrollment. No query filters on it in SQL: the readers
  narrow by session or by time, and look at the breaks in memory.

## Alternatives considered

**Leave the choice between a departure and one absence per class**, as the code did. Nothing new to
explain. Rejected: the first gives up a seat the participant wants back, and the second leaves an
agreed interruption to be recorded as an absence.

**A `Paused` status of the enrollment.** One word on every screen. Rejected: a status covers the whole
session, so every reader that asks for a confirmed enrollment would drop the classes the participant
does attend.

**Release the seats and take them back at the return.** The room could be filled meanwhile. Rejected
by the owner: the return could find the room full.

**Store a start and an end date.** It is shorter. Rejected: a class rescheduled across either date
would change what the trainer approved without anybody deciding it.

**Record the missed classes as justified absences** (ATT-30). The type exists. Rejected: an absence
counts in the participation record and in the support offered to a participant, which a break does not.

## Verification

`OccurrenceDecisionRules.ABreak_ChangesWhoIsExpected_AndNeverWhoHoldsASeat` approves a break on the
compiled domain and compares the seats, the status and the sheets. It was made to fail by removing
`IsOnBreakFor` from `AttendanceSheet.WasExpected`, which put the participant back on both sheets.

`ParticipationBreakTests` holds the instants, the stale answers and every end of an enrollment,
`ParticipationBreakReadTests` the readers of both questions, `SchedulingPersistenceTests` the approval
against a moved class on SQL Server, and `AttendanceTest` the exchange over HTTP on both hosts.
