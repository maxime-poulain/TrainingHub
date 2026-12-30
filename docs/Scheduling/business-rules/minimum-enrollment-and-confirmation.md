# Minimum enrollment and confirmation — Scheduling rules

Scheduling checks the minimum once when enrollment closes. A later departure cannot reverse the verdict. If the worker arrives late, the outcome depends on whether teaching has started. See also [the enrollment period](session-lifecycle-publication-and-freeze.md#enrollment-period-and-minimum).

See the [acceptance scenarios](../acceptance-criteria/minimum-enrollment-and-confirmation.md).

## Setting the minimum

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| MIN-01 | A session needs a `MinimumParticipants` to be published (`TrainingSession.NoMinimumParticipants`). | Implemented | ADR 0121 | `TrainingSessionPublicationTests.Publish_ADraftWithoutAMinimumOfParticipants_IsRefused` |
| MIN-02 | The minimum is at least 1 (`TrainingSession.InvalidMinimumParticipants`) and, in a session held in a room alone, never exceeds the room's capacity (`TrainingSession.MinimumAboveCapacity`), nor is it set above that of an occurrence held elsewhere (DEL-09). Until enrollment is settled, guests must leave it within reach on every date (ENR-101). | Implemented | ADR 0121, ADR 0141, ADR 0211, #382, #389 | `CountTests.MinimumParticipants_ZeroOrFewer_IsRefused`, `TrainingSessionDraftTests.ChangeMinimumParticipants_MoreThanTheRoomSeats_IsRefused`, `TrainingSessionDraftTests.ChangeDelivery_FewerSeatsThanTheMinimum_IsRefused`, `OccurrenceVenueChangeTests.ChangeMinimumParticipants_AboveAReplacementRoom_IsRefusedWithoutAnyChange`, `MakeUpTests.HostSession_KeepsItsMinimumReachable_WhileAGuestHoldsAPlace` |

## Decision at closing

The minimum is never checked 48 hours before the first occurrence, and the system never asks the training's owner to decide whether a session below its minimum goes ahead. Neither may come back into the code, the tests or the documentation without a new formal decision.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| MIN-03 | The minimum is checked when the `EnrollmentPeriod` closes, not 48 hours before the first occurrence starts. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_WhileTheEnrollmentIsOpen_LeavesTheSessionAsItIs`, `EnrollmentSettlementTests.NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled` |
| MIN-04 | The minimum is checked once. | Implemented | ADR 0121 | `EnrollmentSettlementTests.NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled` |
| MIN-05 | If fewer participants than the minimum have enrolled, the published session is canceled automatically, even though some people enrolled. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_BelowTheMinimumOnceClosed_CancelsTheSessionAndFreesTheCalendar`, `TrainingSessionTest.ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled` |
| MIN-06 | If the number of participants reaches or exceeds the minimum, the session is confirmed: its `Status` stays published and `EnrollmentSettled` becomes true. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_AtTheMinimumOnceClosed_ConfirmsTheSession` |
| MIN-07 | A departure at or after the close preserves the verdict. If the minimum was reached and the worker has yet to run, the session confirms it before releasing the seat, including on account erasure. A first late invitation can also record a minimum already reached (ENR-61). Below the minimum the worker still decides cancellation. | Implemented | ADR 0121, ADR 0161, ADR 0192 | `WaitingListTests.InviteAfterClose_BelowMinimumRefusesBeforeAndAfterSettlement`, `WaitingListTests.InviteAfterClose_OnlyTheOfferedSeatIsTakenBeforeTheFirstStart`, `TrainingSessionSettlementTests.AConfirmedSession_IsNotCanceled_WhenAParticipantLeavesAfterTheClose`, `EnrollmentDomainServiceTests.Withdraw_AroundTheClose_UsesTheCountAtTheClose`, `EnrollmentDomainServiceTests.Withdraw_BelowTheMinimumAtTheClose_LeavesCancellationToTheWorker` |
| MIN-08 | A session `KeptForItsParticipants` is held to the same minimum. | Implemented | ADR 0118, ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionKeptForItsParticipants_HoldsItToTheSameMinimum` |

## Delayed settlement

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| MIN-09 | If every occurrence is already over when the worker gets to the session, it is marked settled and not canceled after the fact (a particular case of MIN-12). | Implemented | ADR 0123 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionAlreadyOver_SettlesItWithoutCanceling` |
| MIN-10 | The worker settles sessions still awaiting a decision. By default it polls every minute in batches of 50. `SessionDecisions.ApplyAsync` updates existing trainer calendars and saves the batch once. A version conflict rolls back the batch. | Implemented | ADR 0121, ADR 0161 | `EnrollmentSettlementTests.ABatch_SettlesNoMoreThanItIsAskedTo`, `EnrollmentSettlementTests.AWithdrawalAfterTheClose_PersistsConfirmationBeforeTheNextPoll`, `SchedulingPersistenceTests.SettleEnrollment_AWithdrawalCommitsFirst_TheStaleWorkerLosesTheRace`, `EnrollmentSettlementWorkerTests.APollThatTimesOut_WhileTheHostRuns_IsLoggedAndRetried`, `EnrollmentSettlementWorkerTests.StoppingTheHost_DuringAPoll_EndsTheWorker_WithoutAnError` |
| MIN-12 | A session that has started when the worker reaches it stays published and keeps its hours. This can happen on a normal poll, including when enrollment closes exactly at the start. | Implemented | ADR 0123, #175, ADR 0161 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionUnderWayBelowItsMinimum_SettlesItWithoutCanceling`, `EnrollmentSettlementRules.NoSessionUnderWay_IsCanceledForItsMinimum`, `EnrollmentSettlementRules.NoSessionSettledAtItsStart_ReturnsToDraft` |

## Notices and the recorded verdict

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| MIN-11 | The automatic cancellation below the minimum tells its confirmed participants and its trainer (section 13). The full refund is due under FIN-11. Transferring money remains open (OPEN-13). | Implemented | ADR 0132, #190 | `TrainingSessionEventTests.SettleEnrollment_BelowTheMinimum_IsAnnouncedWithTheSystemsCause`, `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount` |
| MIN-13 | The trainer reads the verdict (`EnrollmentSettled`); a cancellation below the minimum carries the cause `BelowMinimum`. | Implemented | #171, #172 | `TrainingSessionProjectionTests.ASessionSettledAtItsMinimum_ReadsItsSeatsAndItsVerdict`, `TrainingSessionCancellationTests.AMinimumNotReached_RecordsItsCause` |

[All Scheduling rules](../05-business-rules.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
