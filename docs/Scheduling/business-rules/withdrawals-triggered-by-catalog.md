# Withdrawals triggered by Catalog — Scheduling rules

First identify what Catalog withdrew. When a Training is withdrawn, a published
Session with Participants can continue for them. If the responsible Trainer is
withdrawn, Scheduling cancels published Sessions that are still in progress or
have yet to start, even when Participants hold seats.

Follow [Catalog’s fact table](../../Catalog/11-integration-contracts.md#fct-02-scheduling-consumers)
to the receiving rules below and the [acceptance scenarios](../acceptance-criteria/withdrawals-triggered-by-catalog.md)
for each outcome.

## Catalog facts

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| INT-01 | `TrainingDeletedIntegrationEvent`, answered as `TrainingWithdrawal.Final`: a draft without enrollment history is deleted; a published session with no participant is canceled, even when a guest was to make up a class there (ENR-83); a published session with participants is kept for them and closed to new ones, over or not. A published session with no seat taken that is already over is left as it is. A legacy draft with enrollment history is canceled unless already over. Its calendar reservations are released in either case. | Implemented | ADR 0118, ADR 0165, #260 | `SessionWithdrawalConsumerTests.ADeletedTraining_DiscardsDraftsCancelsEmptySessionsAndKeepsTheOthers`, `TrainingSessionWithdrawalTests.WithdrawTraining_EitherWay_KeepsASessionWithAParticipant`, `TrainingSessionWithdrawalTests.WithdrawTraining_APublishedSessionThatIsOver_LeavesItAsItWas`, `TrainingSessionWithdrawalTests.FinalWithdrawal_CancelsALegacyDraftWithHistory`, `TrainingSessionWithdrawalTests.FinalWithdrawal_PreservesAnExpiredLegacyDraftWithoutCancelingIt` |
| INT-02 | `TrainingTransferredIntegrationEvent`, answered as `TrainingWithdrawal.Final` for the sessions of the former owner: the same outcome as a final withdrawal. The current owner is asked again when the fact is delivered. | Implemented | ADR 0118, ADR 0120, ADR 0165, #260 | `SessionWithdrawalConsumerTests.ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne` |
| INT-03 | `TrainingUnpublishedIntegrationEvent`, answered as `TrainingWithdrawal.Reversible`: a draft session is kept, although its training is a draft too. An empty published session is canceled unless already over, and a published session with seats taken is kept for its participants and closed to new ones. | Implemented | ADR 0118, ADR 0174, #262 | `TrainingSessionTest.UnpublishingATraining_KeepsTheOccupiedSessionAndCancelsTheEmptyOne`, `SessionWithdrawalConsumerTests.AnUnpublishedTraining_KeepsDraftsAndCancelsEmptySessions`, `TrainingSessionWithdrawalTests.WithdrawTraining_Reversible_LeavesADraftAsItWas` |
| INT-04 | `TrainingWithheldIntegrationEvent`, answered as `TrainingWithdrawal.Reversible`: the same rule as a training its trainer took back to a draft, through the same step, with the same notice to the participants of a session it first keeps (NOT-12). Scheduling reads the training's identifier off the fact and never its reason. | Implemented | ADR 0118, ADR 0187 | `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne`, `SessionWithdrawalConsumerTests.WithholdingATrainingAlreadyUnpublished_StagesNoSecondNotice`, `WithheldTrainingRules.AParticipant_IsToldThatTheirTrainingIsWithheld_AndNeverWhy` |
| INT-05 | `TrainerDeletedIntegrationEvent`, answered as `TrainerWithdrawal.Final`: a draft without enrollment history is deleted; a published session is canceled even when participants hold seats; sessions already over are left unchanged. A legacy draft with enrollment history is canceled unless already over. Its calendar reservations are released in either case. | Implemented | ADR 0118, ADR 0165, #260 | `SessionWithdrawalConsumerTests.ADeletedTrainer_HasEverySessionCanceled`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_APublishedSessionThatIsOver_LeavesItAsItWas`, `TrainingSessionWithdrawalTests.FinalWithdrawal_CancelsALegacyDraftWithHistory`, `TrainingSessionWithdrawalTests.FinalWithdrawal_PreservesAnExpiredLegacyDraftWithoutCancelingIt` |
| INT-06 | `TrainerSuspendedIntegrationEvent`, answered as `TrainerWithdrawal.Reversible`: a draft is kept with its hours; a published session is canceled even when participants hold seats, a session kept for its participants included; sessions already over are left unchanged. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ASuspendedTrainer_HasEveryPublishedSessionCanceled_AndKeepsTheirDrafts`, `TrainingSessionWithdrawalTests.ASuspension_CancelsASessionKeptForItsParticipants`, `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts` |
| INT-07 | `TrainerReinstatedIntegrationEvent` has no Scheduling consumer: a session canceled earlier does not come back by itself. | Implemented | ADR 0118 | — |

## Sessions kept for Participants

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| INT-10 | A session with participants whose training is withdrawn becomes `KeptForItsParticipants`: no new participant can join it (`TrainingSession.TrainingWithdrawn`), and one already in it can still leave. It can still be rescheduled and canceled by its trainer, and its participants still change seat. | Implemented | ADR 0118 | `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_RefusesANewOne`, `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_StillLetsOneOfThemGo`, `TrainingSessionWithdrawalTests.ASuspension_CancelsASessionKeptForItsParticipants` |
| INT-11 | `KeptForItsParticipants` is permanent: such a session is never taken back to a draft or published again. | Implemented | ADR 0118 | `TrainingSessionPublicationTests.Unpublish_ASessionKeptForItsParticipants_IsRefused`, `TrainingSessionRepositoryTests.ASessionKeptForItsParticipants_ComesBackKept` |
| INT-12 | Withdrawing the responsible trainer cancels published sessions even when seats are taken, unlike withdrawing only the training. | Implemented | ADR 0118 | `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant`, `TrainingSessionWithdrawalTests.ASuspension_CancelsAPublishedSessionEvenWithAParticipant` |

## Integration and concurrency

INT-17 records observed behavior when a Training is published again before the withdrawal reaches Scheduling.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| INT-08 | Scheduling handles these facts in consumers of its own and changes only its own aggregates. | Implemented | ADR 0118 | `IntegrationEventRules.EveryConsumerThatCommits_CommitsItsOwnContextsReaction` |
| INT-09 | The changes are committed through `ISchedulingUnitOfWork`. | Implemented | ADR 0114, ADR 0118 | `BoundedContextPersistenceRules.NoSchedulingType_AsksForTheBareUnitOfWork` |
| INT-13 | A transfer asks `ITrainingOwnerQuery` for the current owner, rather than trusting the fact's payload alone. | Implemented | ADR 0116, ADR 0120 | `SessionWithdrawalConsumerTests.ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne` |
| INT-14 | The Catalog's facts are delivered after the commit, through the outbox; the contexts converge eventually. | Implemented | ADR 0024, ADR 0025, ADR 0118 | — |
| INT-15 | When a seat is reserved at the same time as a consumer decides, the version check must keep the consumer from overwriting the reservation. | Implemented | ADR 0118 | `SchedulingPersistenceTests.TwoWritersOfOneSession_TheSecondLosesTheRace`, `TrainingSessionRepositoryTests.AChangeToAnOccurrenceAlone_StillWritesTheSessionsRow`, `SchedulingOutboxTests.AConsumerThatLosesARace_CostsItsMessageOneRecordedAttempt` |
| INT-16 | A Catalog fact delivered again changes nothing more, and a withdrawal leaves a canceled session as it was. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTraining_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft`, `TrainingSessionWithdrawalTests.WithdrawTraining_DeliveredTwice_AnswersTheSecondAsItAnsweredTheFirst`, `TrainingSessionWithdrawalTests.ASecondSuspension_LeavesACanceledSessionCanceled` |
| INT-17 | A training taken back to a draft then published again is still treated as withdrawn when the fact is delivered: its sessions nobody joined are canceled and not restored. | Observed | ADR 0118 | — |

A consumer therefore marks a session as changed even when none of its visible business properties changed, only to have its concurrency version checked, so that a decision taken on a stale state is never applied.

## Notice of continued delivery

For a canceled Session, see [cancellation recipients](cancellation-and-shared-notifications.md#recipients-and-confidentiality). The [remaining effects](../../functional/scheduling-rules.md#53-effects-not-covered) include open refund questions.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NOT-12 | When unpublishing or withholding a training first causes a session to be kept for its participants (INT-03, INT-04), email confirmed participants in their language. Reassure them that the session continues as planned and their enrollment remains valid. The words are the same for both causes and name neither the administration nor a reason. Give the first start in Brussels time. Send no SMS. At delivery, skip a session that is no longer published, has ended or has any occurrence postponed without a new date (NOT-27). A session an earlier withdrawal already kept is not announced again. Deleting, transferring or releasing a training does not trigger this email. Capacity alone stays silent (AC-NOT-15). See NOT-19 for remote access and NOT-30 for a change of venue. | Implemented | #258, ADR 0132, ADR 0187 | `SessionWithdrawalConsumerTests.UnpublishingTwice_StagesOneNoticeForTheMaintainedSession`, `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne`, `SessionWithdrawalConsumerTests.WithholdingATrainingAlreadyUnpublished_StagesNoSecondNotice`, `ParticipantNoticeTests.Maintenance_EmailsConfirmedParticipants`, `ParticipantAccountQueryTests.Maintenance_UsesTheCurrentStartAndStopsAfterCancellation`, `ParticipantAccountQueryTests.Maintenance_AnUndatedPostponementTakesPriorityOverReassurance`, `NotificationComposerTests.SessionMaintained_ReassuresParticipantsWithoutLinkingToTheCatalog`, `NotificationComposerTests.SessionMaintained_WhenTheTitleIsMissing_StillIdentifiesTheSession` |

[All Scheduling rules](../05-business-rules.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
