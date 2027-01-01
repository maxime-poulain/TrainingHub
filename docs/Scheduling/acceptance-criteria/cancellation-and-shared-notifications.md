# Cancellation and shared notifications — Scheduling scenarios

## Canceling a Session or discarding a draft

[CAN-01 through CAN-05](../business-rules/cancellation-and-shared-notifications.md#session-cancellation) cover the cause and note. See [LIF-06 and LIF-07](../business-rules/session-lifecycle-publication-and-freeze.md#session-transitions) for eligibility and [LIF-16](../business-rules/session-lifecycle-publication-and-freeze.md#editing-and-reading-sessions) for conflicts.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAN-01 | **Given** a published session, **when** its trainer cancels it for `TrainerUnavailable` with a note, **then** it becomes Canceled, its hours are freed, and reading it shows the cause, the instant, that the system did not decide it, and the note. | Implemented | #172 | `TrainingSessionCancellationTests.Cancel_ByTheTrainer_KeepsWhyWhenAndWho`, `TrainingSessionApplicationServiceTests.Cancel_APublishedSession_RecordsWhy_AndGivesItsHoursBack`, `TrainingSessionTest.APublishedSession_IsCanceledForACause_AndReadsWhy` |
| AC-CAN-02 | **Given** a published session, **when** its trainer cancels it for `BelowMinimum`, **then** the cancellation is refused with `TrainingSession.UnknownCancellationCause`: only the system records that cause. | Implemented | #172 | `TrainingSessionCancellationTests.ChosenByTheTrainer_ASystemCauseOrAnUnknownOne_IsRefused`, `CancelAndDiscardTrainingSessionCommandHandlerTests.Cancel_ForACauseOnlyTheSystemRecords_IsRefused`, `TrainingSessionTest.APublishedSession_IsCanceledForACause_AndReadsWhy` |
| AC-CAN-03 | **Given** a session already canceled, **when** its trainer cancels it again, **then** the request is refused as a conflict (409). | Implemented | #172 | `CancelAndDiscardTrainingSessionCommandHandlerTests.Cancel_KeepsTheCause_FreesTheCalendar_AndIsRefusedTwice`, `TrainingSessionTest.APublishedSession_IsCanceledForACause_AndReadsWhy` |
| AC-CAN-04 | **Given** a draft without enrollment history, **when** its trainer discards it, **then** it disappears and its hours are freed; a published session cannot be discarded (409, `TrainingSession.NotDraft`). | Implemented | #172 | `TrainingSessionApplicationServiceTests.Discard_ADraft_DeletesIt_AndGivesItsHoursBack`, `TrainingSessionApplicationServiceTests.Discard_APublishedSession_IsRefused_AndSomebodyElsesIsNotFound`, `TrainingSessionTest.ADraft_IsDiscarded_AndAPublishedSessionIsNot` |

## Enrollment after cancellation

[ENR-21](../business-rules/enrollment-withdrawal-and-history.md#account-erasure-and-session-cancellation) distinguishes canceled and withdrawn Enrollments. [NOT-01 and NOT-08](../business-rules/cancellation-and-shared-notifications.md#recipients-and-confidentiality) identify the recipients.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAN-05 | **Given** a canceled session that had participants, **when** its enrollments are read, **then** the ones that held a seat are `Canceled` at the session's instant, the withdrawn ones stay `Withdrawn`, and the session still counts the seats (ENR-21); **when** the cancellation notice is sent, **then** it reaches those participants. | Implemented | ADR 0135 | `EnrollmentCancellationTests.CancelingASession_EndsItsConfirmedEnrollmentsInTheSameSave`, `ParticipantAccountQueryTests.ASeatEndedWithItsCanceledSession_IsStillWrittenTo` |

## Canceling one Occurrence

[CAN-07 through CAN-09 and NOT-36](../business-rules/cancellation-and-shared-notifications.md#canceling-one-occurrence) cover the canceled class, what Participants see and who receives a notice.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAN-06 | **Given** a participant enrolled for two days of equal duration, **when** the trainer cancels the second one, **then** the first goes on, the participant reads which class was canceled and why, and half the price is due once the first was given. **When** the trainer then tries to cancel the first, **then** they are told to cancel the whole session. | Implemented | ADR 0194, CAN-07, FIN-25 | `AttendanceTest.ACanceledDay_LeavesTheOthers_AndTellsTheMemberWhy`, `DeclinedOccurrenceReadTests.ACanceledClass_IsOwedToWhoeverHadItPromised`, `OccurrenceCancellationTests.CancelOccurrence_TheLastOne_IsRefused` |

## Recipients and confidentiality

[NOT-01, NOT-03, NOT-04, NOT-06 and NOT-08](../business-rules/cancellation-and-shared-notifications.md#recipients-and-confidentiality) govern recipient selection and protect notes and sanction details.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-01 | **Given** a published session with two confirmed participants, one writing in French and the other in English, **when** its trainer cancels it for `TrainerUnavailable` with a note, **then** each participant receives a notice in their own language: the subject names the training and the date; the body says that the session due to begin at its first scheduled start (Brussels time) has been canceled, then "Unfortunately, the trainer is unable to deliver this session.", the sentence that the enrollment is canceled automatically, the sentence linking to the training's page for its other sessions, the apology and the signature. The note is not in it, and the trainer receives no notice. | Implemented | ADR 0132, #190, #193 | `TrainingSessionEventTests.Cancel_ByTheTrainer_IsAnnouncedWithItsCauseAndTheFirstDay`, `SessionNoticeConsumerTests.ACancellation_IsWrittenToEveryParticipant_InTheirOwnLanguage`, `NotificationComposerTests.SessionCanceled_FollowsTheDecidedText` |
| AC-NOT-02 | **Given** a session below its minimum when enrollment closes, or a session canceled because its training or its trainer was withdrawn, **when** the cancellation is committed, **then** the confirmed participants receive the cancellation notice with the cause's sentence, and the trainer receives, at their account's address, a notice saying that the platform canceled their session, why, and that those occurrences are free again in their calendar. A suspended trainer receives it; a deleted trainer, who no longer has an account, receives nothing, and the delivery does not fail. | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount`, `SessionNoticeConsumerTests.ATrainerWithNoAccountLeft_IsNotWrittenTo`, `NotificationComposerTests.SessionCanceledForItsTrainer_SaysThePlatformDecidedIt` |
| AC-NOT-03 | **Given** a session canceled because its trainer was suspended (`TrainerWithdrawn`), **when** its participants receive the notice, **then** the cause's sentence is "The trainer is no longer able to deliver this session.", and nothing says that the trainer was suspended or withdrawn. | Implemented | ADR 0132, #193 | `NotificationComposerTests.EveryCancellationCause_HasItsDecidedSentence` |
| AC-NOT-05 | **Given** a cancellation or a reschedule recorded with a note from the trainer, **when** the fact is published and the notice sent, **then** neither the fact nor the notice carries the note; only the cause or the reason travels. | Implemented | ADR 0132, #190 | `IntegrationEventRules.NoFact_CarriesAConfidentialNote`, `SchedulingFactTranslationTests.ACancellation_IsPublishedWithItsCauseAndWhoDecidedIt` |
| AC-NOT-07 | **Given** a canceled session, or a session with a rescheduled occurrence, that has no confirmed participant, **when** the fact is delivered, **then** no notice is sent to participants. | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellation_NobodyJoined_WritesToNobody`, `SessionNoticeConsumerTests.AMovedDay_NobodyJoined_WritesToNobody` |

## Notice content

[NOT-02, NOT-09, NOT-10, NOT-13 and NOT-18](../business-rules/cancellation-and-shared-notifications.md#notice-content) cover greetings, missing titles, delivery details, refunds and links.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-06 | **Given** a canceled session whose training was deleted from the Catalog, **when** the notice is sent, **then** it still goes out, without a title ("your session" instead of the training's title). | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellation_OfAVanishedTraining_IsWrittenWithoutATitle`, `NotificationComposerTests.SessionCanceled_WithoutATitle_SaysYourSessionRatherThanATitle` |
| AC-NOT-08 | **Given** a canceled session, **when** the notice to its participants is composed, **then** it says the enrollment is canceled automatically, identifies delivery when known, states the full or partial refund due when known, and links to the training's public page, or to the catalog when the training is not on offer (NOT-10, NOT-18). | Implemented | #193, ADR 0135, ADR 0137, ADR 0173, ADR 0182, #253 | `NotificationComposerTests.SessionCanceled_StatesTheFullRefundDueInTheRecipientsLanguage`, `NotificationComposerTests.SessionCanceled_DescribesItsDeliveryWhenKnown`, `NotificationComposerTests.SessionCanceled_SaysTheEnrollmentIsCanceled_AndPromisesNoRefund`, `NotificationComposerTests.SessionCanceled_StatesThePartialRefundDueInTheRecipientsLanguage`, `NotificationComposerTests.SessionCanceled_OfATrainingNotOnOffer_LinksToTheCatalog` |
| AC-NOT-31 | **Given** two participants who read French, one named Grace Hopper and one with no first name, **when** their session is canceled, **then** the first greeting is `Bonjour Grace,` and the second is `Bonjour,`. Neither greeting includes a last name or email address. Both opening sentences give the date and time of the first occurrence in Brussels time. English and Russian follow the same rules in the recipient’s language. | Implemented | #251 | `SessionNoticeConsumerTests.ACancellation_IsWrittenToEveryParticipant_InTheirOwnLanguage`, `NotificationComposerTests.SessionCanceled_GreetsByFirstNameOrWithoutAName` |

## Retry after partial delivery

[NOT-11 and NOT-07](../business-rules/cancellation-and-shared-notifications.md#commit-and-retry) explain when delivery can start and why a retry can reach a recipient twice.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-09 | **Given** a cancellation notice to several participants whose sending fails after the first one, **when** the delivery is retried, **then** every participant is told, and the first may be told twice. | Implemented | ADR 0132 | `SessionNoticeConsumerTests.ACancellation_FailingPartway_ReachesEveryoneWhenDeliveredAgain` |

## Postponement and interruption

[NOT-27 and NOT-28](../business-rules/cancellation-and-shared-notifications.md#postponement-and-interruption) distinguish a class awaiting a date from one already in progress.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-24 | **Given** a Monday occurrence, **when** on Sunday the principal trainer or an administrator confirms it cannot take place on Monday and has no new date, even without a replacement proposal, **then** email confirmed participants and simulate a text on Sunday. Both messages tell them to skip that trip or connection and say that a new date is pending. **Given** a colleague can still accept the original time, **when** the scheduled start arrives without acceptance, **then** send the same warning at that point. | Implemented | #258, #256, ADR 0132 | `ParticipantNoticeTests.Postponement_AlertsConfirmedParticipantsEvenAtTheScheduledStart`, `ParticipantNoticeTests.Postponement_WithoutConfirmedAccounts_SendsNothing`, `ParticipantAccountQueryTests.Postponement_StopsReachingAccountsAfterAMoveOrCancellation`, `ParticipantAccountQueryTests.Postponement_RestoringTheOriginalTimeSuppressesAnOldWarning`, `NotificationComposerTests.Postponement_UsesTheOriginalBrusselsStartInBothChannels`, `SchedulingFactTranslationTests.Replacement_StagesOneParticipantNoticeOnlyForAMissedStart`, `TrainerReplacementChangeTests.PostponeWithoutDate_RestrictsTheOrganizerAndChecksTheOriginalTime`, `AttendanceTest.Postponement_CanPrecedeTheOriginalStartAndAReplacementDate`, `TrainerReplacementsTests.PostponeNow_RequiresConfirmationAndNoCandidate`, `UndatedPostponementTests.PostponeWithoutDate_AnnouncesOnceAndLetsThePrincipalSetANewDayAfterTheOriginalStart`, `AttendanceSettlementTests.EarlyPostponement_SurvivesTheOriginalDeadlineWithoutPresumingTeaching` |
| AC-NOT-25 | **Given** an occurrence in progress, **when** cancellation cuts it short, **then** the participants receive the cancellation notice and no additional interruption notice. | Decided | #258 | — |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
