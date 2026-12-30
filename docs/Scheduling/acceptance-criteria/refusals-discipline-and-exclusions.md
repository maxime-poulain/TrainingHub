# Refusals, discipline and exclusions — Scheduling scenarios

## Refusal and notice

[Refusal before the first start](../business-rules/refusals-discipline-and-exclusions.md#refusal-before-the-first-start)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-27 | **Given** a participant enrolled in a session whose first occurrence has not started, **when** its trainer refuses the enrollment for `DisturbsOthers`, **then** it is `Refused`, the seat is free again, the participant is told and cannot enroll again in that session; **given** the first occurrence has started, **then** the refusal is refused. | Implemented | ADR 0147, #244 | `EnrollmentTest.RefusalIsPrivateAndPreventsAnotherEnrollmentInTheSession`, `EnrollmentRefusalTests.Refuse_AtTheFirstStartOrAfterAnInterruption_ChangesNothing` |
| AC-ENR-88 | **Given** a trainer with nothing on offer who has refused an enrollment, **when** the participant reads the email or My enrollments, **then** they read the refusal and no link to that trainer. | Implemented | ADR 0208, #423, ENR-107 | `EmailTest.ARefusal_GivesTheWayToWriteToTheTrainer_OnlyWhileTheyHaveAPublicPage` |

## Access to prior decisions

[History and alerts](../business-rules/refusals-discipline-and-exclusions.md#history-and-alerts) · [Administrative correction](../business-rules/refusals-discipline-and-exclusions.md#administrative-correction)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-28 | **Given** a participant refused by one trainer and evaluated by another, **when** a third trainer, who has never had that participant in a session, finds them by name and reads their history, **then** they read both, with the motive, the grade and the comment, the first and last name of each author and its training; **given** the participant or an administrator, **then** they read neither; **given** an account that has never enrolled, **then** the search does not find it. | Implemented | ADR 0147, ADR 0148, ADR 0171, #246 | `EnrollmentTest.AnotherTrainerReadsTheRefusalMotiveAndExplanationInParticipantHistory`, `AttendanceTest.AnotherTrainerReadsOnlyTheParticipantsCurrentEvaluation`, `EnrollmentTest.ParticipantHistoryRequiresATrainerWithoutAdministrativeAccess`, `ParticipantHistoryHandlerTests.HistoryPagesRefusalsAndEvaluationsInOneStableOrder`, `ParticipantHistoryTests.HistoryShowsTheAuthorScoreAndMotivesThenPagesToARefusal` |
| AC-ENR-29 | **Given** a participant whose record holds a refusal, **when** they enroll in a session, **then** its trainer is sent the notice of the enrollment and an alert that names them, says their record is negative in other sessions, gives the number of entries and links their history, and the alert carries no motive; **given** a participant with no negative record, **then** the trainer is sent the notice alone. | Implemented | ADR 0147, #247 | `EnrollmentNoticeConsumerTests.ANegativeRecordWarnsOnlyTheTrainerInAdditionToTheUsualNotice`, `NotificationComposerTests.NegativeRecordAlert_LeavesTheDetailsInTheLinkedHistory`, `ParticipantHistoryTests.TheAlertLinkReadsCurrentHistoryWithoutANameSearch` |
| AC-ENR-36 | **Given** an exclusion and a grade for the same sitting, **when** another trainer receives the alert, **then** the incident counts once. Correction or expiry removes the exclusion. | Implemented | #294 AC-11 | `NegativeRecordQueryTests.ExclusionCountsOnceUntilCorrectionOrTheFirstAnniversary` |

## Reprimands and exclusion

[Authority and grounds for exclusion](../business-rules/refusals-discipline-and-exclusions.md#authority-and-grounds-for-exclusion)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-31 | **Given** a session underway, **when** a decision maker reviews a participant and cancels, **then** the enrollment stays active. On confirmation, the member sees the exclusion and amount due or pending in English, French and Russian. Session access ends. | Implemented | #294 AC-06, AC-10 | `SessionParticipantsTests.Exclusion_RequiresExplicitConfirmation`, `EnrollmentsTests.Exclusion_ShowsTheProratedRefundOrPending`, `EnrollmentHandlerTests.Exclusion_StopsAccessAndShowsTheAmountOnBothQueries` |
| AC-ENR-32 | **Given** an exclusion during teaching, **when** attendance is read or opened later, **then** earlier marks and evaluations survive and an unknown mark stays unknown. Later sheets and reminders omit the participant. | Implemented | #294 AC-08, AC-09 | `EnrollmentExclusionTests.MidOccurrenceExclusion_KeepsTheEarlierSheetAndOmitsTheNextOne`, `ExclusionRepositoryTests.Exclusion_PreservesTheRosterAndCorrectionAcrossContexts` |
| AC-ENR-33 | **Given** competing confirmations, **when** both try to save, **then** at most one decision survives with one derived amount. | Implemented | #294 AC-17 | `AttendancePersistenceTests.ConcurrentExclusions_OnlyOneDecisionAndAmountSurvive` |
| AC-ENR-34 | **Given** one valid reprimand of each severity, **when** a decision maker reviews the enrollment, **then** the order and change of trainer do not matter. After correction only valid entries count. | Implemented | #294 AC-03, AC-04 | `EnrollmentExclusionTests.MixedReprimands_AreEffectiveUntilAnAdministratorCorrectsOne` |

## Signature and decision dates

[Documents and signatures](../business-rules/refusals-discipline-and-exclusions.md#documents-and-signatures)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-35 | **Given** a refusal to sign, **when** the participant signs on day 31 after handover, **then** the signature qualifies. A day 32 signature cannot authorize payment. | Implemented | #294 AC-07 | `EnrollmentExclusionTests.Document_RefusalCanBeReversedWithoutExtendingTheDeadline` |
| AC-ENR-86 | **Given** a session of two occurrences, on Monday 15 and Friday 19 March, whose Friday is postponed without a new date, **when** a participant is excluded on Wednesday 17 March, **then** the document names Monday 15 as the start and Wednesday 17 as the decision, and names no end. | Implemented | #387, ENR-105 | `EnrollmentApplicationServiceTests.ExclusionFacts_WithAPostponedLastClass_NameTheStartAndTheDecision_AndNoEnd`, `EnrollmentHandlerTests.ExclusionFacts_WithAPostponedLastClass_NameTheStartAndTheDecision_AndNoEnd`, `DisciplineActionsTests.TheDocument_NamesTheStartAndTheDecision_AndNoEnd` |

## Restoring an omitted entry

[Administrative correction](../business-rules/refusals-discipline-and-exclusions.md#administrative-correction)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-37 | **Given** a participant omitted from a sheet, **when** administration corrects the exclusion after completion, **then** the missing entry returns with no invented mark. | Implemented | #294 AC-12 | `EnrollmentExclusionTests.CorrectionAfterCompletion_RestoresMissingRowsWithoutInventingAttendance` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
