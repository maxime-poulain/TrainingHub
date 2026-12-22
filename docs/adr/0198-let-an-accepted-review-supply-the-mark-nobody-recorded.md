# 0198 — Let an accepted review supply the mark nobody recorded

- **Status:** Accepted
- **Amends:** [0146](0146-let-only-the-trainer-take-the-attendance-sheet.md), [0169](0169-correct-recorded-attendance-from-administration.md)
- **Date:** 2026-12-22

## Context

A participant may challenge the mark of an occurrence, a missing one included, for thirty days after
it ends (ATT-31, `AttendanceReview.RequestDays`). The trainer records a first mark for seven
(ADR 0168, `AttendanceMark.RecordingPeriod`). ADR 0146 and ADR 0169 let an administrator replace a
recorded mark and never supply one. From the seventh day, a request about a missing mark could
therefore be refused but not accepted: `AttendanceSheet.DecideAttendanceReview` answered
`AttendanceSheet.InvalidCorrection`, and nobody else could record the mark. The participant kept a
statement without their presence, whatever proof they brought.

## Decision

**Once the trainer's recording window has closed, accepting a participant's pending request supplies
the mark nobody recorded.**

- **Only the answer to a request supplies a first mark.** `AttendanceSheet.DecideAttendanceReview`
  records the mark the participant asked for. The direct correction,
  `AttendanceSheet.CorrectMarkByAdministrator`, still refuses a missing mark.
- **Exactly one party may record a missing mark at any instant.** `AttendanceMark.CanSupplyOnReview`
  is true from the end of the window, when `AttendanceMark.CanRecord` becomes false. Before that the
  first mark belongs to the trainer, and the administration follows up with them.
- **The supplied mark is an administrative correction like any other.** `AttendanceCorrection` keeps
  `NotRecorded` as the previous mark, the new one, the administrator, the instant and the private
  reason. The trainer's sheet shows the change without the reason, and only the administration may
  change that mark again.
- **Nothing else moves.** Interrupted occurrences and occurrences not given stay excluded, the
  outcome does not change, no event leaves the sheet, and a decision made on another request or mark
  answers 409 and leaves the request pending.

## Consequences

- **Every request can be accepted by somebody until attendance expires.**
- **The platform may now assert a presence its trainer never recorded**, which ADR 0146 refused. The
  cost is accepted on purpose: the participant asked, a named administrator answers for it, and the
  written reason says on what evidence.
- **A stored correction may start from `NotRecorded`.** The entries document keeps its shape, so no
  migration is needed, but a version of the application older than this record cannot read a sheet
  that carries one.

## Alternatives considered

**Keep the trainer as the only source of a first mark.** It is what ADR 0146 and ADR 0169 decided,
and no presence is ever recorded by somebody who did not see it. Rejected: it leaves twenty-three
days in which a participant may ask and nobody may answer yes.

**Shorten the request period to the trainer's seven days.** The two limits would agree without a new
power. Rejected: a participant often discovers the missing mark on their statement, after the
session, and the thirty days were chosen for that.

**Reopen the trainer's window for the entry under review.** The person who was there would decide.
Rejected: the trainer may be suspended or gone, which is the case ADR 0146 gave the administration
its correction for, and grading would have to stay closed on a sheet that is open again.

**Let the administration supply any missing mark.** One rule instead of two. Rejected: without a
request nobody claims to have been there, and the administration would fill in a sheet its trainer
neglected.

## Verification

`AttendanceRules.AFirstMarkFromAdministration_AnswersAReviewOnceTheTrainersWindowClosed` reads both
windows on each side of the deadline and tries the direct correction on a missing mark. It was made
to fail by dropping the `CanRecord` condition from `AttendanceMark.CanSupplyOnReview`.
