# Minimum enrollment and confirmation — Scheduling scenarios

## Settlement at closing

[Setting the minimum](../business-rules/minimum-enrollment-and-confirmation.md#setting-the-minimum) · [Decision at closing](../business-rules/minimum-enrollment-and-confirmation.md#decision-at-closing)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-MIN-01 | **Given** a published session whose enrollment period has closed, **when** the settlement runs, **then** the domain compares `Occupancy.Total` with `MinimumParticipants.Count`; before the close, the settlement leaves the session as it is. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_WhileTheEnrollmentIsOpen_LeavesTheSessionAsItIs`, `EnrollmentSettlementTests.NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled` |
| AC-MIN-02 | **Given** a session whose occupancy is below the minimum when enrollment closes, **when** it is settled before its first occurrence starts, **then** it becomes Canceled and its calendar commitments are freed. | Implemented | ADR 0121, ADR 0123 | `TrainingSessionSettlementTests.SettleEnrollment_BelowTheMinimumOnceClosed_CancelsTheSessionAndFreesTheCalendar`, `EnrollmentSettlementTests.OnceClosed_CancelsBelowTheMinimum_ConfirmsAtIt_AndLeavesDraftsAlone`, `TrainingSessionTest.ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled` |
| AC-MIN-03 | **Given** a session whose occupancy reaches the minimum, **when** it is settled, **then** it stays Published and `EnrollmentSettled` becomes true. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_AtTheMinimumOnceClosed_ConfirmsTheSession` |
| AC-MIN-05 | **Given** a session `KeptForItsParticipants`, **when** its enrollment period closes, **then** the same minimum applies. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionKeptForItsParticipants_HoldsItToTheSameMinimum` |

## Departures and repeat checks

[Decision at closing](../business-rules/minimum-enrollment-and-confirmation.md#decision-at-closing)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-MIN-04 | **Given** a session already settled as having reached its minimum, **when** a seat is released after the close, **then** no second settlement takes place. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.AConfirmedSession_IsNotCanceled_WhenAParticipantLeavesAfterTheClose` |
| AC-MIN-10 | **Given** two seats at the close and a minimum of two, **when** a member withdraws at the close or later, before the worker runs, **then** the session stays published with one seat and keeps its calendar. | Implemented | ADR 0161 | `EnrollmentDomainServiceTests.Withdraw_AroundTheClose_UsesTheCountAtTheClose` |

## Settlement after the first start

[Delayed settlement](../business-rules/minimum-enrollment-and-confirmation.md#delayed-settlement) · [Decision at closing](../business-rules/minimum-enrollment-and-confirmation.md#decision-at-closing)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-MIN-06 | **Given** a worker that did not run before every occurrence was over, **when** it resumes, **then** the session is marked as settled but is not canceled after the fact. | Implemented | ADR 0121, ADR 0123 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionAlreadyOver_SettlesItWithoutCanceling` |
| AC-MIN-08 | **Given** a session below its minimum whose first occurrence has started and whose last one is not over, **when** the worker finally reaches it, **then** it stays Published, `EnrollmentSettled` becomes true, no cancellation cause is recorded and its commitments stay in the calendar. | Implemented | ADR 0123, #175 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionUnderWayBelowItsMinimum_SettlesItWithoutCanceling`, `EnrollmentSettlementRules.NoSessionUnderWay_IsCanceledForItsMinimum` |
| AC-MIN-11 | **Given** an empty session settled at its first start, **when** its trainer asks to return it to draft, **then** it stays published and cannot carry that verdict into a new period. | Implemented | ADR 0161 | `EnrollmentSettlementRules.NoSessionSettledAtItsStart_ReturnsToDraft`, `TrainingSessionPublicationTests.ChangeEnrollmentPeriod_AfterSettlementAndAReschedule_IsRefused` |
| AC-MIN-12 | **Given** an empty session whose class has begun, **when** its trainer moves that class to a later date, **then** an ordinary move is refused, a reschedule keeps the first start, and the session still cannot return to draft. | Implemented | ADR 0161, ADR 0162, #381 | `TrainingSessionPublicationTests.Unpublish_AfterTheClassOfABegunSessionIsMoved_IsRefused`, `TrainingSessionTest.TheClassOfAnEmptySessionUnderWay_IsNeitherMovedNorRemoved` |

## Cancellation and the Trainer view

The refund is due. Processing the payment remains [open under OPEN-13](../../functional/scheduling-rules.md#open-questions).

[Notices and the recorded verdict](../business-rules/minimum-enrollment-and-confirmation.md#notices-and-the-recorded-verdict)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-MIN-07 | **Given** a session the system cancels because its minimum was not reached, **when** the cancellation is committed, **then** its confirmed participants are told with the decided sentence ("The minimum number of participants required to hold this session was not reached.") and its trainer is told that the platform canceled their session (AC-NOT-02); the full amount is due under FIN-11 and payment processing remains open. | Open (OPEN-13) | ADR 0132, #190, #193 | `TrainingSessionEventTests.SettleEnrollment_BelowTheMinimum_IsAnnouncedWithTheSystemsCause`, `NotificationComposerTests.EveryCancellationCause_HasItsDecidedSentence`, `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount` |
| AC-MIN-09 | **Given** a session canceled by the settlement, **when** its trainer reads it, **then** `enrollmentSettled` is true and the cancellation cause is `BelowMinimum`. | Implemented | #171, #172 | `TrainingSessionTest.ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled`, `SessionCancellationStorageTests.TheSystemsCancellation_IsReadBackAsTheSystems` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
