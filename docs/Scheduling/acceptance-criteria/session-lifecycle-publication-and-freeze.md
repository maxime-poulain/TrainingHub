# Session lifecycle, publication and freeze — Scheduling scenarios

## Publishing a draft

[LIF-02 and LIF-03](../business-rules/session-lifecycle-publication-and-freeze.md#session-transitions) define the draft prerequisites. [PUB-03 through PUB-05](../business-rules/session-lifecycle-publication-and-freeze.md#publication-and-the-catalog) cover the Catalog check and [PUB-07](../business-rules/session-lifecycle-publication-and-freeze.md#enrollment-period-and-minimum) requires a minimum.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-PUB-01 | **Given** a draft with a future occurrence, a valid delivery, a valid enrollment period, a minimum number of participants, a price and a training on offer, **when** it is published, **then** its status becomes Published. | Implemented | ADR 0119 | `TrainingSessionPublicationTests.Publish_ACompleteDraft_PublishesTheSession`, `TrainingSessionApplicationServiceTests.Publish_AReadyDraft_PublishesIt`, `TrainingSessionTest.AReadySession_IsPublished_ThenTakenBackToADraft` |
| AC-PUB-02 | **Given** a draft without a minimum number of participants, **when** it is published, **then** publication is refused with `TrainingSession.NoMinimumParticipants`. | Implemented | — | `TrainingSessionPublicationTests.Publish_ADraftWithoutAMinimumOfParticipants_IsRefused` |
| AC-PUB-03 | **Given** a draft that is otherwise complete but whose training is not published, or whose trainer is suspended, **when** it is published, **then** it is refused with `TrainingSession.TrainingNotOnOffer`. | Implemented | ADR 0119 | `TrainingSessionPublicationTests.Publish_ACompleteDraftOfATrainingNotOnOffer_IsRefused`, `TrainingSessionApplicationServiceTests.Publish_WhenTheTrainingIsNotOnOffer_IsRefusedAndWritesNothing`, `TrainingSessionTest.ASession_WhoseTrainingIsNotOnOffer_IsRefused` |

## Enrollment timing

[PUB-06 and PUB-08 through PUB-11](../business-rules/session-lifecycle-publication-and-freeze.md#enrollment-period-and-minimum) govern an enrollment period that has already opened or closed and changes to its closing time.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-PUB-09 | **Given** a complete draft whose enrollment period closed the day before, **when** it is published, **then** publication is refused with `TrainingSession.EnrollmentAlreadyClosed` and the session stays a draft. | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatHasAlreadyClosed_IsRefused`, `TrainingSessionTest.ASessionWhoseEnrollmentHasAlreadyClosed_IsNotPublished` |
| AC-PUB-10 | **Given** a complete draft whose enrollment period opened a week ago and closes later, **when** it is published, **then** it is published and a seat can be taken at once. | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatOpenedInThePast_OpensEnrollmentAtOnce` |
| AC-PUB-11 | **Given** a published session, **when** the trainer moves the close of its enrollment period to an instant already past, **then** the change is refused with `TrainingSession.EnrollmentAlreadyClosed` and the period does not change. | Implemented | #170 | `TrainingSessionPublicationTests.ChangeEnrollmentPeriod_APeriodThatHasAlreadyClosed_IsRefusedOnlyOnceTheSessionIsPublished`, `TrainingSessionApplicationServiceTests.ChangeEnrollmentPeriod_OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing`, `ChangeTrainingSessionEnrollmentPeriodCommandHandlerTests.OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing` |
| AC-PUB-12 | **Given** a complete draft whose enrollment period opened in the past and closes before the first occurrence, **when** it is published, **then** publication is accepted (PUB-08). | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatOpenedInThePast_OpensEnrollmentAtOnce`, `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodClosingAsTheFirstOccurrenceStarts_IsAccepted` |

## First enrollment and withdrawal

[SES-15 through SES-18](../business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment) explain why a withdrawal does not reset enrollment history. [LIF-05](../business-rules/session-lifecycle-publication-and-freeze.md#session-transitions) applies when the Trainer tries to return to draft.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-PUB-04 | **Given** a published session nobody has enrolled in yet, **when** a first member enrolls, **then** `HasEverHadAnEnrollment` becomes true, and stays true even if that member withdraws later. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_AFreeSeatDuringEnrollment_RecordsTheFirstEnrollment`, `TrainingSessionSeatTests.ReleaseSeat_ATakenSeat_FreesItAndLeavesTheScheduleFrozen` |
| AC-PUB-05 | **Given** a session in which a seat has already been taken, **when** the trainer changes its enrollment period, **then** the change is refused with `TrainingSession.EnrollmentPeriodFrozen`. | Implemented | — | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheEnrollmentPeriodAndTheMinimum` |
| AC-PUB-07 | **Given** the last participant withdrew, **when** the trainer tries to return the session to draft, **then** the session stays published and its schedule stays frozen. | Implemented | ADR 0165, #260 | `TrainingSessionPublicationTests.Unpublish_AfterTheLastWithdrawal_IsRefused` |

## Unpublishing and cancellation

[LIF-04 through LIF-07](../business-rules/session-lifecycle-publication-and-freeze.md#session-transitions) distinguish a return to draft from cancellation and discarding a draft. See also [SES-15](../business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment) for a Session whose last Participant withdrew.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-PUB-06 | **Given** a published session that nobody has ever enrolled in, that is not kept for its participants and has not begun, **when** the trainer unpublishes it, **then** it goes back to Draft and keeps its calendar commitments. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_APublishedSessionNobodyEnrolledIn_TakesItBackToADraftThatKeepsItsSlot`, `TrainingSessionApplicationServiceTests.Unpublish_APublishedSession_TakesItBackToADraftThatKeepsItsSlot`, `TrainingSessionPublicationTests.Unpublish_ASessionKeptForItsParticipants_IsRefused` |
| AC-PUB-08 | **Given** a published session in which at least one seat is taken, **when** the trainer unpublishes it, **then** it is refused with `TrainingSession.HasParticipants`. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_ASessionSomebodyIsEnrolledIn_IsRefused` |
| AC-PUB-13 | **Given** a published session in which a seat is taken, **when** the trainer unpublishes it, **then** it is refused; **when** the session is canceled instead, **then** the cancellation is accepted. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_ASessionSomebodyIsEnrolledIn_IsRefused`, `TrainingSessionPublicationTests.Cancel_APublishedSession_CancelsItAndKeepsItsSeats` |
| AC-PUB-14 | **Given** all participants withdrew before the first start, **when** the trainer tries to unpublish and discard the session, **then** both requests fail and My enrollments still shows the session. Another member can enroll while enrollment is open. | Implemented | ADR 0161, ADR 0165, #260 | `TrainingSessionPublicationTests.Unpublish_AfterTheLastWithdrawal_IsRefused`, `EnrollmentTest.AfterTheLastWithdrawal_TheSessionCannotBeUnpublishedOrDiscarded` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
