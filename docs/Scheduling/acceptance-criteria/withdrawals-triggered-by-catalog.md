# Withdrawals triggered by Catalog — Scheduling scenarios

## Training deletion and transfer

[INT-01 and INT-02](../business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) describe final withdrawal. On transfer, [INT-13](../business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency) requires a fresh ownership check at delivery.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-INT-01 | **Given** sessions of a training that is deleted, **when** `TrainingDeleted` is consumed, **then** a draft without enrollment history is deleted, an empty published session is canceled unless already over, and a session with seats taken is kept but closed to new participants. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTraining_DiscardsDraftsCancelsEmptySessionsAndKeepsTheOthers`, `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_RefusesANewOne`, `TrainingSessionWithdrawalTests.WithdrawTraining_APublishedSessionThatIsOver_LeavesItAsItWas` |
| AC-INT-02 | **Given** a `TrainingTransferred` fact, **when** the consumer runs, **then** it asks who owns the training now and withdraws only the former owners' sessions. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne` |

## Unpublishing and withholding

[INT-03 and INT-04](../business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) cover reversible withdrawals. [INT-10 and INT-11](../business-rules/withdrawals-triggered-by-catalog.md#sessions-kept-for-participants) explain what remains available to existing Participants.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-INT-03 | **Given** a reversible withdrawal of a training (unpublished or withheld), **when** the consumer handles it, **then** a draft is kept, an empty published session is canceled unless already over and a session with seats taken stays for its participants without new seats. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.AnUnpublishedTraining_KeepsDraftsAndCancelsEmptySessions`, `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne`, `TrainingSessionWithdrawalTests.WithdrawTraining_EitherWay_KeepsASessionWithAParticipant` |

## Trainer deletion and suspension

[INT-05 and INT-06](../business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) distinguish the treatment of drafts. [INT-12](../business-rules/withdrawals-triggered-by-catalog.md#sessions-kept-for-participants) covers published Sessions with Participants.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-INT-04 | **Given** `TrainerDeleted`, **when** the consumer runs, **then** the trainer's drafts without enrollment history are deleted and their published sessions are canceled unless already over, even with seats taken. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTrainer_HasEverySessionCanceled`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_DiscardsADraftAndFreesTheCalendar`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_APublishedSessionThatIsOver_LeavesItAsItWas` |
| AC-INT-05 | **Given** `TrainerSuspended`, **when** the consumer runs, **then** the trainer's drafts are kept but every published session is canceled unless already over, even with seats taken. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ASuspendedTrainer_HasEveryPublishedSessionCanceled_AndKeepsTheirDrafts`, `TrainingSessionWithdrawalTests.ASuspension_CancelsAPublishedSessionEvenWithAParticipant`, `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts`, `TrainingSessionWithdrawalTests.ASuspension_LeavesASessionThatIsOverAsItWas` |

## Trainer reinstatement

[INT-07](../business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) records the absence of a Scheduling consumer. [LIF-12](../business-rules/session-lifecycle-publication-and-freeze.md#statuses-and-completion) protects canceled Sessions from further changes.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-INT-06 | **Given** a suspended trainer who is reinstated, **when** `TrainerReinstated` is published, **then** their sessions canceled earlier are not published again: Scheduling does not consume that fact, and a canceled session refuses every change. | Implemented | ADR 0118 | `TrainingSessionPublicationTests.ACanceledSession_RefusesEveryChange` |

## Notice of continued delivery

[NOT-12](../business-rules/withdrawals-triggered-by-catalog.md#notice-of-continued-delivery) specifies when to send or suppress the email. [INT-16](../business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency) covers repeat delivery of a Catalog fact.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-32 | **Given** a session with confirmed participants, **when** its trainer unpublishes the training and the session continues unchanged, **then** each confirmed participant receives an email confirming that their enrollment remains valid and no action is needed. No SMS is sent. Processing the same withdrawal again stages no further notice. If the session ends, is canceled or has even one occurrence postponed without a new date before delivery, skip the email. The postponement notice still goes out. | Implemented | #258, ADR 0132 | `SessionWithdrawalConsumerTests.UnpublishingTwice_StagesOneNoticeForTheMaintainedSession`, `ParticipantNoticeTests.Maintenance_EmailsConfirmedParticipants`, `ParticipantAccountQueryTests.Maintenance_UsesTheCurrentStartAndStopsAfterCancellation`, `ParticipantAccountQueryTests.Maintenance_AnUndatedPostponementTakesPriorityOverReassurance`, `NotificationComposerTests.SessionMaintained_ReassuresParticipantsWithoutLinkingToTheCatalog`, `ParticipantNoticeTests.Maintenance_NoLongerCurrent_SendsNothing` |
| AC-NOT-33 | **Given** a session with a confirmed participant, **when** an administrator withholds its training with the reason "Reported for misleading claims.", **then** the participant receives the email of AC-NOT-32: it names the training, says that the session remains on schedule and that the enrollment is still valid, and holds neither the reason nor the word "withheld". The fact Scheduling stages names the session alone. Processing the same withholding again stages no further notice. **Given** a training its trainer had unpublished, whose session is already kept, **when** it is withheld, **then** no second notice is staged. | Implemented | ADR 0187, #314 | `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne`, `SessionWithdrawalConsumerTests.WithholdingATrainingAlreadyUnpublished_StagesNoSecondNotice`, `AdministrativeNoticeTest.WithholdingATraining_TellsItsParticipantsThatTheirSessionContinues_AndNeverWhy` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
