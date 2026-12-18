# 0150 — Keep an attendance sheet on its day when the day moves

- **Status:** Accepted
- **Amends:** [0149](0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)
- **Date:** 2026-12-18

## Context

[ADR 0149](0149-build-the-attendance-sheet-on-three-ways-to-open-it.md) has a sheet copy its day's
schedule when it is opened, so that closing it (`AttendanceSheet.NotOver`) and presuming it
(`AttendanceSheet.NotYetPresumable`) are judged on the day's end without loading the session. It
said nothing of a day that moves after its sheet was opened, and that happens: a trainer opens the
sheet when the day begins, and an `Unforeseen` reschedule is accepted until the day was due to end
(RES-03, RES-04). Before this record the only handler of `TrainingOccurrenceRescheduledDomainEvent`
published the fact. The sheet kept the former schedule, so a day moved to the afternoon could be
closed in the morning, and a day moved a week ahead could be presumed against its former end.
The functional rules recorded it as an observed gap (ATT-20).

## Decision

**A sheet keeps the schedule of its day: when a day is rescheduled after its sheet was opened, the
sheet moves with it in the save that moved the day, and the marks already taken stay.**

- **A domain event handler moves it.** `RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler`
  answers `TrainingOccurrenceRescheduledDomainEvent` inside the transaction (ADR 0002), finds the
  day's sheet, and hands it the new schedule through `AttendanceSheet.Reschedule`. A day nobody
  opened has no sheet, and nothing is done: a sheet opened later copies the day as it is then.
  Nothing else moves a sheet.
- **The marks stay.** A mark has no effect of its own (ATT-06) and the trainer overwrites it at the
  new sitting if it no longer holds (OPEN-08). Clearing them would lose what was noted, since a
  correction keeps no history yet (ATT-05).
- **A day that has its outcome does not move.** It is over, and a day that is over is never
  rescheduled (RES-04); `Reschedule` refuses it all the same (`AttendanceSheet.AlreadyHasOutcome`).

## Consequences

- **Closing and the presumption are judged on the day as it stands**, wherever the day went.
- **A day moved to a later start keeps a sheet that was opened before it.** Its marks cannot be
  retaken until the new start (`AttendanceSheet.NotStarted`), and are read as they were.
- **The reschedule's save writes one more row** when the sheet exists, and the sheet's version
  meets a trainer marking it at that instant, one of the two answered a conflict.

## Alternatives considered

**Stop copying the schedule: the sheet reads its day from the session each time.** One source of
truth. Rejected: every behavior of the sheet would need the session loaded or the schedule handed
in, and the worker's question for the open sheets ended a week ago would join the occurrences of
every session, where it reads one table today.

**Refuse a reschedule once the day's sheet is opened.** The sheet never goes stale. Rejected: the
session cannot see the sheets without a port, and the unforeseen move of a day under way is
exactly the emergency the reschedule exists for.

**Move the sheet and clear its marks.** The sheet would describe only the new sitting. Rejected:
what was noted at the interrupted sitting would be lost with no history to keep it, and the trainer
can overwrite a mark anyway.

## Verification

`NoCode_MovesASheetExceptTheRescheduleOfItsDay` reads the compiled bodies: the only caller of
`AttendanceSheet.Reschedule` is the handler named above, and it must call it. It was made to fail
by calling `AttendanceSheet.Reschedule` from a stray internal class of the application project,
which compiled. `AttendanceSheetsOnRescheduleTests` and the TestKit's
`AttendanceTest.ADayMovedWhileUnderWay_TakesItsSheetAlong` prove the behavior on both hosts; the
latter fails when the handler hands the sheet the former schedule.
