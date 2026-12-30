# Occurrences and recurrence — Scheduling rules

Use the [acceptance scenarios](../acceptance-criteria/occurrences-and-recurrence.md) to check how these rules work together.

## Sessions and individual occurrences

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SES-01 | A training can have several sessions. | Implemented | ADR 0118 | `TrainingSessionRepositoryTests.TheSessionsOfATraining_AreEveryTrainersAndNoOtherTrainings` |
| SES-02 | A session refers to exactly one training and one responsible trainer (`TrainingSession.TrainingId`, `TrainingSession.TrainerId`). | Implemented | ADR 0120 | `TrainingSessionDraftTests.CreateDraft_ATrainingAndATrainer_StartsEmpty` |
| SES-03 | A session holds explicit occurrences (`TrainingOccurrence`, an entity that changes only through its root). A draft may hold none; a published session holds at least one, and its last occurrence cannot be removed. | Implemented | — | `TrainingSessionDraftTests.RemoveOccurrence_TheLastOneOfADraft_IsAccepted`, `TrainingSessionApplicationServiceTests.RemoveOccurrence_FreesItsHours_ButNotTheLastOfAPublishedSession` |
| SES-05 | An occurrence stays identifiable across its reschedules: its identifier is stable, and it keeps their history in `Reschedules`. | Implemented | — | `TrainingSessionRescheduleTests.TwoReschedules_AreKeptOldestFirst`, `TrainingSessionRepositoryTests.ARescheduledOccurrence_ComesBackWithItsHistory` |
| SES-21 | An occurrence is planned under an identifier of its own: a second occurrence with the identifier of one the session already holds is refused (`TrainingSession.DuplicateOccurrence`). | Implemented | ADR 0117 | `TrainingSessionDraftTests.PlanOccurrence_AnIdentifierAlreadyUsed_IsRefused` |

## Brussels dates and times

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SES-04 | An occurrence has a start and an end, and the end comes after the start (`OccurrenceSchedule`, `TrainingSession.OccurrenceEndsBeforeItStarts`). | Implemented | — | `OccurrenceScheduleTests.Create_AnEndAtOrBeforeTheStart_IsRefused` |
| SES-06 | The business calendar is expressed in `Europe/Brussels` time: the `CreateInBrusselsTime` factories resolve each day's offset, daylight saving time included. | Implemented | — | `OccurrenceScheduleTests.CreateInBrusselsTime_AWinterDayAndASummerDay_AppliesTheOffsetOfThatDay` |
| SES-07 | A local time that does not exist, or that happens twice, on a day the clocks change is refused (`TrainingSession.LocalTimeDoesNotExist`, `TrainingSession.LocalTimeIsAmbiguous`). | Implemented | — | `OccurrenceScheduleTests.CreateInBrusselsTime_TheHourTheClocksSkipInSpring_IsRefused`, `OccurrenceScheduleTests.CreateInBrusselsTime_TheHourTheClocksRepeatInAutumn_IsRefused` |
| SES-22 | An occurrence has one Brussels date and two local times. It ends later that day or exactly at the following midnight (SES-25). Moving an occurrence onto a slot overlapping its own former one is accepted. | Implemented | — | `OccurrenceScheduleTests.CreateInBrusselsTime_AnEndBeforeTheStart_IsRefusedRatherThanReadAsPastMidnight`, `TrainingSessionDraftTests.ChangeOccurrenceSchedule_ASlotOverlappingItsOwnPreviousOne_IsAccepted`, `TrainingSessionTest.AnOccurrence_MissingItsDayOrATime_IsRefusedByTheContract` |
| SES-25 | For a start after 00:00, an end of 00:00 means the next local midnight. Equal times remain invalid, including 00:00 to 00:00. An earlier end other than 00:00 remains invalid. A valid interval has one occurrence ID, including when it ends at midnight. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.OnlyAnEndAtMidnightMayCrossTheDateBoundary`, `OccurrenceRepetitionTests.TheCalendarLimit_IsARefusal`, `OccurrenceRepetitionTests.Consecutive_CountsOnlyEligibleDays` |
| SES-26 | An occurrence may start Monday through Saturday, except on Belgian statutory public holidays, in Brussels time. This applies to single, repeated, moved and rescheduled occurrences. A Saturday may end exactly at the start of Sunday. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Weekly_SkipsAHolidayAtTheStart`, `OccurrenceSelectionTests.SundaysAndHolidays_RefuseSingleAndMovedOccurrences` |

## Planning and calendar commitments

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SES-09 | Two occurrences of the same session cannot overlap. | Implemented | — | `TrainingSessionDraftTests.PlanOccurrence_ASlotOverlappingAnotherOccurrence_IsRefused`, `TrainingSessionDraftTests.PlanOccurrence_ASlotStartingAsAnotherEnds_IsAccepted` |
| SES-10 | An occurrence that is added must start in the future (`TrainingSession.OccurrenceInThePast`). | Implemented | — | `TrainingSessionDraftTests.PlanOccurrence_AStartThatIsNotInTheFuture_IsRefused` |
| SES-11 | The slots of a draft session are already reserved in the trainer's calendar (`TrainerCalendar`). | Implemented | ADR 0117 | `TrainingSessionApplicationServiceTests.PlanOccurrence_AddsTheOccurrence_AndCommitsTheTrainer` |
| SES-12 | A session whose every occurrence is over can no longer be canceled (`TrainingSession.AlreadyOver`), and an occurrence that is over is never rescheduled after the fact (`TrainingSession.OccurrenceAlreadyOver`). | Implemented | — | `TrainingSessionCancellationTests.Cancel_RecordedOnceTheSessionIsOver_IsRefused`, `TrainingSessionRescheduleTests.AReschedule_OnceTheOccurrenceWasDueToEnd_IsRefusedWhateverItsReason` |

## Planning repeated occurrences

Choose a first date, start and end times, a pattern and a total count. Planning asks
Scheduling for an editable preview. The API accepts up to 1,000 occurrences per request.
A weekly pattern starting on a Sunday cannot yield an eligible date and is refused.
An occupied slot stays visible so the trainer can correct it. Confirming rechecks all
dates against the current calendar. An error for an individual date carries its position
in the submitted list, starting at zero.

Each saved occurrence has its own identity, calendar
commitment and attendance sheet under the usual rules (SES-03, SES-05, CAL-03, ATT-01).
[ADR 0175](../../adr/0175-plan-repeated-occurrences-in-one-operation.md) covers atomic
confirmation. [ADR 0177](../../adr/0177-generate-the-planning-preview-in-scheduling.md)
keeps the Belgian calendar and the preview on the server.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SES-08 | The trainer can plan individual occurrences or repeat them on consecutive eligible dates or the same weekday each week. The session keeps only the confirmed occurrences. | Implemented | ADR 0175 | `RepeatedOccurrencesTests.APreviewSkippingSundayAndEasterMondaySavesOneExplicitSelection` |
| SES-23 | The trainer supplies a total count, including the first occurrence, with no end date. Consecutive repetition advances to the next eligible date. Weekly repetition keeps the chosen weekday and skips ineligible weeks. Skipped dates never consume the count. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Consecutive_CountsOnlyEligibleDays`, `OccurrenceRepetitionTests.Weekly_PreservesTheWeekdayAcrossAHoliday` |
| SES-24 | Repeat both wall-clock times in Europe/Brussels. Resolve each start and end separately for its date (SES-06–07). A missing or ambiguous time is invalid. The trainer must be able to identify the affected date. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Weekly_KeepsBothBrusselsTimes`, `RepeatedOccurrencesTests.ThePreviewAndConfirmationCarryTheSameBrusselsHoursOnTheWire` |
| SES-27 | Before saving, the trainer can review the dates and correct conflicts. An occupied date stays visible for correction. Confirmation rechecks every date. A refusal saves no occurrences or commitments. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceSelectionTests.AConflictOnTheLastDate_LeavesBothAggregatesUntouched`, `OccurrenceSelectionTests.TheFirstSeat_PreventsConfirmation`, `RepeatedOccurrencesTests.AnOccupiedDateCanBeCorrectedBeforeSaving` |

[All Scheduling rules](../05-business-rules.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
