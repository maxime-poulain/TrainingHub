# Reminders and reconfirmation — Scheduling scenarios

## Recipients and timing

[Occurrence reminders](../business-rules/reminders-and-reconfirmation.md#occurrence-reminders)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-17 | **Given** a confirmed seat in a session of two occurrences, **when** each occurrence comes within twenty-four hours, **then** one reminder is sent per occurrence, and none is sent twice however often the hosts look. | Implemented | ADR 0140 | `OccurrenceRemindersTests.EachOccurrence_IsRemindedOnItsOwn`, `OccurrenceRemindersTests.AReminder_IsStagedADayBeforeItsOccurrence_AndNeverTwice`, `OccurrenceRemindersTests.TwoHostsReadingTheSameBatch_StageItOnce` |
| AC-NOT-18 | **Given** a participant who withdrew, or a session canceled, **when** the occurrence comes within twenty-four hours, **then** no reminder is sent. | Implemented | ADR 0140 | `OccurrenceRemindersTests.OnlyAConfirmedEnrollment_IsReminded`, `OccurrenceRemindersTests.ACanceledSession_IsRemindedOfNothing` |
| AC-NOT-19 | **Given** an occurrence moved after its reminder left, **when** its new start comes within twenty-four hours, **then** a reminder of the new start is sent. | Implemented | ADR 0140 | `OccurrenceRemindersTests.AnOccurrenceMovedAfterItsReminder_IsRemindedAgain` |
| AC-NOT-21 | **Given** a member who enrolls three hours before the first of two occurrences, **when** the hosts look, **then** no reminder of the first occurrence is sent and the second occurrence is reminded. | Implemented | ADR 0140 | `OccurrenceRemindersTests.ASeatTakenInsideTheLeadTime_IsWaived_AndRemindedOfTheNextDay` |

## Retry after failure

[Reminder delivery](../business-rules/reminders-and-reconfirmation.md#reminder-delivery) · [Occurrence reminders](../business-rules/reminders-and-reconfirmation.md#occurrence-reminders)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-20 | **Given** a reminder whose delivery fails, **when** the outbox retries it, **then** the participant receives it once. | Implemented | ADR 0140 | `OccurrenceReminderConsumerTests.AFailedDelivery_IsReportedToTheOutbox_AndItsRetrySendsOnce` |

## Invitation and replies

[Requesting and recording reconfirmation](../business-rules/reminders-and-reconfirmation.md#requesting-and-recording-reconfirmation)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-34 | **Given** the first class starts in exactly seven days, **when** the worker polls twice, **then** one invitation is staged. Moving the first class beyond the window suppresses the obsolete delivery. One new invitation falls due seven days before the new start. Cancellation suppresses it too. | Implemented | NOT-34 | `OccurrenceRemindersTests.Reconfirmation_InvitesOncePerRevisionAndSuppressesObsoleteDelivery` |
| AC-ENR-54 | **Given** twelve confirmed holders, **when** ten reconfirm, **then** the trainer sees ten replies and two pending. All twelve still hold seats. A foreign reply returns 404. A stale reply returns 409, in the reader’s language, and My enrollments refreshes without withdrawing. | Implemented | ENR-59 | `OccurrenceRemindersTests.Reconfirmation_TenRepliesKeepTwelveSeats`, `EnrollmentTest.Reconfirmation_ProtectsTheReplyAndTheCounts`, `EnrollmentsTests.Reconfirmation_ReloadsAfterSuccessOrRefusal`, `SchedulingRefusalsTests.ARefusalWithItsOwnCode_IsReadInEachLanguage` |

## Concurrent withdrawal

[Withdrawal during reconfirmation](../business-rules/reminders-and-reconfirmation.md#withdrawal-during-reconfirmation) · [Requesting and recording reconfirmation](../business-rules/reminders-and-reconfirmation.md#requesting-and-recording-reconfirmation)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-89 | **Given** a participant who withdraws at the instant the worker records that they were asked to confirm, **when** the worker saves first, **then** the withdrawal succeeds, their seat is given back once and one notice is sent. | Implemented | ADR 0209, #427, ENR-108 | `WithdrawalRaceTests.Withdrawal_PastTheInvitationOfTheWorker_IsSavedOnceMore` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
