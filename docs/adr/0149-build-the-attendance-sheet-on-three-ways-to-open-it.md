# 0149 — Build the attendance sheet on three ways to open it

- **Status:** Accepted — amended by [0150](0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md): a sheet moves with its day when the day is rescheduled after it was opened. [0162](0162-remember-a-sitting-that-began-before-a-move-or-cancellation.md) records an interruption when a cancellation cuts a day short. [0168](0168-keep-attendance-corrections-for-each-occurrence.md) limits trainer edits and keeps each correction
- **Amends:** [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)
- **Date:** 2026-12-18

## Context

[ADR 0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md) decided that a day is
proven by a sheet its trainer closes and left four things to the record that builds it: the closed set
of causes of a day not given, what removing an occurrence does to its sheet, how the status migrates,
and, implicitly, how a sheet comes to exist at all. Building it forces each choice.

- **A sheet has no natural moment of birth.** A day that was held by a published session has one
  sheet, and three different things need one: the trainer who takes the marks, the cancellation of a
  session that had already held some days, and the worker that presumes a day nobody opened.
  `AttendanceSheet` has a unique index on its occurrence, so a second sheet for a day is a failed save,
  not a duplicate to tidy up.
- **The days a canceled session held keep an outcome** (ATT-11), and the refund rules will read it
  (FIN-12). A canceled session is never visited by the worker that completes sessions, and which of
  its days were held depends on the instant of the cancellation, which no later query can read.
- **A sheet's marks are not its outcome.** ADR 0145 said that an outcome never changes. It did not say
  whether a trainer may still correct a mark afterwards, and ADR 0146 leaves "until when" to OPEN-08.

## Decision

**A sheet is opened by its trainer's first gesture on a day that has begun, by the cancellation of a
session for each day it held, or by the settlement for a day it presumes, and by nothing else.**

- **The trainer's gesture opens it, idempotently.** `AttendanceSheet.Open` is refused before the
  occurrence starts (`AttendanceSheet.NotStarted`), and lists the enrollments that hold a seat on that
  day, with the seat each holds. Opening a sheet that exists answers success and changes nothing; two
  gestures racing for the same day leave one sheet, the other being read back.
- **A cancellation opens the sheet of every day the session held**, in the save that canceled it,
  whether anybody joined or not. A day is held when it ended before the cancellation. A day whose
  sheet its trainer already opened is left as it is, marks included. The enrollments that were
  canceled with the session appear on a sheet when they held a seat on a day that had begun.
- **The settlement opens the sheet of a day nobody opened, to presume it**, `OpenToPresume`, on the
  seventh day after it ended. It is the one place that opens a sheet already settled. The same worker
  presumes the open sheets that reach their seventh day, and completes the sessions whose every day
  has an outcome. Nothing else calls `AttendanceSheet.PresumeGiven` or `TrainingSession.Complete`.
- **The causes of a day not given are `TrainerUnavailable`, `VenueUnavailable` and `Other`**, the
  causes of a cancellation by its trainer without `InsufficientDemand`, which a day already begun
  cannot be for; a closed set that the value object `NotGivenCause` resolves by name. The optional note is a `CancellationNote`, which stays confidential like a
  cancellation's (ADR 0132).
- **A mark stays open to correction after the outcome**, through the trainer, because the outcome
  never changes and the mark is not the outcome. No window is built: OPEN-08 stays open, and ADR 0146
  stays `Proposed`.
- **No sheet is made for a session canceled before this change.** Its held days have no sheet and no
  outcome, and nothing creates one: no row of a canceled session is touched.

## Consequences

- **Every day has at most one sheet, and every held day eventually has an outcome**, wherever the
  first gesture came from: the trainer's, the cancellation's or the worker's.
- **A session canceled before this change owes its held days nothing in the model.** That gap is
  accepted on purpose: it is a handful of sessions at most, no refund exists to read them, and a
  backfill that invented outcomes would be the only place a day is proven by nobody.
- **A day removed after its sheet was opened leaves the sheet behind, read by nobody.** Removing an
  occurrence is possible only until the first enrollment, and a sheet opened for a day nobody joined
  lists nobody. The leftover is harmless and is not worth a cascade.
- **A trainer can leave a mark wrong until somebody notices it.** The correction keeps no history
  (ATT-05 is still decided and not built), and an administrator corrects nothing (ADR 0146).
- **The status gains `Completed`, and a session read back as `Completed` is final.** The migration
  adds one table, `AttendanceSheet` in the `scheduling` schema, with its unique index on the
  occurrence; no existing row changes, because the status is stored by name.
- **No screen reads or takes a sheet yet.** The use cases, the HTTP surface of both hosts and the
  generated client exist; the trainer's screen is the next change.

## Alternatives considered

**Open every sheet at the start of its day, by a worker.** One place makes every sheet, and the
trainer's first gesture never races. Rejected: it makes sheets nobody will ever take for every day of
every session, and the cancellation would still need its own opening for days that began between two
passes of the worker.

**Let the cancellation presume the days it held.** It would settle the day in the same save.
Rejected: ADR 0145 gives the trainer seven days to attest a day, and a cancellation is the moment a
trainer is least likely to have done so; the outcome would be a presumption made at once, with no
chance for the attestation the record asks for.

**Backfill the sessions canceled before this change.** It closes the gap. Rejected: the cancellation
instant of such a session is kept, so the held days are computable, but the outcome would be
presumed for days whose trainer was never asked, and nothing reads the outcome of a canceled session
yet.

**Freeze the marks when the outcome is recorded.** The sheet would then be one immutable fact.
Rejected: a trainer who notices a mistake the day after closing would have no recourse, and ADR 0146
decides who corrects a mark and until when, which this record leaves to it.

## Verification

`NoCode_OpensASheetExceptTheTrainersGestureTheCancellationAndTheSettlement` reads the compiled bodies
and lists every caller of `AttendanceSheet.Open` and `AttendanceSheet.OpenToPresume`: only
`AttendanceChange`, the cancellation's handler and `AttendanceSettlement` may appear, and each of
the three must. It was made to fail by calling `AttendanceSheet.Open` from a stray internal class of
the application project, which compiled, and the rule named it. The causes are proven by
`AttendanceSheetTests`, and the day whose sheet was opened before the cancellation by
`AttendanceSheetsOnCancellationTests.ADayWhoseSheetWasAlreadyOpened_KeepsIt_WhenTheSessionIsCanceled`,
which fails with a unique-index violation without the handler's check.
