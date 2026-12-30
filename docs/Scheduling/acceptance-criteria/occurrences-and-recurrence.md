# Occurrences and recurrence — Scheduling scenarios

## Creation and overlap

[SES-02 and SES-03](../business-rules/occurrences-and-recurrence.md#sessions-and-individual-occurrences) identify the Session and its initial state. [SES-09](../business-rules/occurrences-and-recurrence.md#planning-and-calendar-commitments) governs overlaps within that Session.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-01 | **Given** a training that belongs to the current trainer, **when** the trainer creates a session, **then** it is created as a draft that carries the training's and the trainer's identifiers. | Implemented | ADR 0120 | `TrainingSessionDraftTests.CreateDraft_ATrainingAndATrainer_StartsEmpty`, `TrainingSessionApplicationServiceTests.Create_ForOnesOwnTraining_StoresADraftOfThatTrainer`, `TrainingSessionTest.ASession_IsCreatedAsADraft_AndReadBackWithItsOccurrencesInOrder` |
| AC-SES-02 | **Given** two occurrences of the same session that overlap, **when** the second one is planned, **then** it is refused with `TrainingSession.OccurrencesOverlap` and the session is left unchanged. | Implemented | — | `TrainingSessionDraftTests.PlanOccurrence_ASlotOverlappingAnotherOccurrence_IsRefused`, `TrainingSessionApplicationServiceTests.PlanOccurrence_OverlappingAnotherOfTheSameSession_IsRefusedByTheSession` |

## Calendar conflicts

[SES-11](../business-rules/occurrences-and-recurrence.md#planning-and-calendar-commitments) covers draft commitments. [CAL-02 through CAL-04](../../functional/scheduling-rules.md#6-trainercalendar-and-availability) cover overlapping Sessions and coordinated changes to a Session and its calendar.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-03 | **Given** two sessions of the same trainer, **when** a new occurrence overlaps a commitment already in the trainer's calendar, **then** the planning is refused with `TrainerCalendar.Overlap`, the session is not changed and no active commitment of the calendar is modified. Commitments that have already ended may be dropped in memory; nothing is committed. | Implemented | ADR 0117 | `TrainingSessionPlanningDomainServiceTests.PlanOccurrence_RefusedByTheCalendar_LeavesTheSessionAsItWas`, `TrainerCalendarTests.PlanningAnOccurrence_ASlotOverlappingAnOccurrenceOfAnotherSession_IsRefused`, `TrainingSessionTest.AnOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsAConflict` |
| AC-SES-04 | **Given** a draft that already holds an occurrence, **when** another session of the same trainer reserves the same slot, **then** the calendar refuses the second reservation: a draft already holds its trainer's hours. | Implemented | ADR 0117 | `TrainingSessionApplicationServiceTests.PlanOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing`, `PlanTrainingOccurrenceCommandHandlerTests.WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing` |
| AC-SES-05 | **Given** a session and its trainer's calendar, **when** a coordinated change is refused by the calendar, **then** the session does not keep a changed occurrence without the matching commitment. | Implemented | ADR 0117 | `TrainingSessionPlanningDomainServiceTests.ChangeOccurrenceSchedule_RefusedByTheCalendar_LeavesTheOccurrenceWhereItWas`, `TrainingSessionPlanningDomainServiceTests.RescheduleOccurrence_RefusedByTheCalendar_LeavesNoTraceAndTheOccurrenceWhereItWas`, `SessionAndCalendarRules.TheTrainersCalendar_ChangesOnlyThroughThePlanningService` |

## Eligible dates

[SES-23](../business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences) defines the count. [SES-26](../business-rules/occurrences-and-recurrence.md#brussels-dates-and-times) determines which dates qualify.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-08 | **Given** a daily count of three starting Friday, February 5, 2027, **when** the trainer previews the dates, **then** the list contains February 5, 6 and 8. Sunday does not consume a place. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Consecutive_CountsOnlyEligibleDays` |
| AC-SES-11 | **Given** a weekly count of three starting Thursday, November 4, 2027, **when** the trainer previews the dates, **then** the list contains November 4, 18 and 25. Armistice Day on November 11 is skipped. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Weekly_PreservesTheWeekdayAcrossAHoliday`, `OccurrenceRepetitionTests.Weekly_SkipsAHolidayAtTheStart` |

## Local time and midnight

[SES-24](../business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences) keeps local times across offset changes. [SES-06, SES-22, SES-25 and SES-26](../business-rules/occurrences-and-recurrence.md#brussels-dates-and-times) govern Brussels time and the midnight boundary.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-09 | **Given** a weekly count of three starting Thursday, March 18, 2027, from 21:00 to midnight, **when** the trainer confirms, **then** March 18, March 25 and April 1 each start at 21:00 Brussels time and end at 00:00 the following Friday. Each occurrence lasts three hours despite the offset change between weeks. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Weekly_KeepsBothBrusselsTimes` |
| AC-SES-10 | **Given** a start at 21:00, **when** the trainer selects 00:15 as the end, **then** Scheduling refuses it. An end of 00:00 is allowed. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.OnlyAnEndAtMidnightMayCrossTheDateBoundary`, `OccurrenceRepetitionTests.Consecutive_CountsOnlyEligibleDays` |
| AC-SES-13 | **Given** a Saturday outside a holiday, **when** an occurrence runs from 21:00 to 00:00, **then** it ends at the Sunday boundary. An occurrence starting on Sunday or a Belgian statutory holiday is refused. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceRepetitionTests.Consecutive_CountsOnlyEligibleDays`, `OccurrenceSelectionTests.SundaysAndHolidays_RefuseSingleAndMovedOccurrences` |

## Confirmation after preview

[SES-27](../business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences) requires a fresh check of the selection at confirmation.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-12 | **Given** a third date taken by another session after preview, **when** the trainer confirms, **then** no date is saved. The trainer sees the conflict and can correct the selection before retrying. | Implemented | #255, ADR 0175, ADR 0177 | `OccurrenceSelectionTests.AConflictOnTheLastDate_LeavesBothAggregatesUntouched`, `RepeatedOccurrencesTests.ARefusalAfterPreviewKeepsEveryChoiceAndPointsToEachConflict` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
