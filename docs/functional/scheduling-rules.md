# Scheduling — business rules and acceptance scenarios

This page holds what the business asked of Scheduling, rule by rule, and says for each one whether
master does it and what proves it. The records under [`docs/adr/`](../adr/README.md) say how the
system is built; this page says what it is for. When the two meet, a rule cites the record that
decided it.

A rule keeps its identifier for life, so a rule met in a pull request, a test or a conversation can
always be found here. A rule the business abandons keeps its row, struck through.

**Statuses.** Each says what master does, not what was hoped:

- **Implemented**: the code does it, and a use case reaches it.
- **Domain only**: the aggregate does it, but no use case or endpoint triggers it yet.
- **Decided**: the business agreed on it; nothing builds it yet.
- **Observed**: what the code does, with no business decision behind it.
- **Known gap**: the product differs from a decided rule, on purpose, for now.
- **Open (OPEN-nn)**: it waits for a decision, listed under [Open questions](#open-questions).
- **Withdrawn**: abandoned by a decision; the row says what replaced it.

**Evidence.** *Source* names the records (`ADR 0127`) and the pull requests (`#179`) that decided or
built a rule. *Tests* names the tests that prove it, as `ClassName.MethodName`; a test of the
TestKit runs against both hosts. Two architecture rules hold this page to the code: every cited test
exists, and every cited record exists ([ADR 0134](../adr/0134-hold-the-functional-rules-to-the-code.md)).
Whether a status is true, and whether a test proves what its row says, is a reviewer's call: a
change that alters a business rule changes its row in the same commit.

## Overview

Scheduling turns a training the Catalog describes into sessions people can join. A session sets the
dates (its occurrences) and how it is delivered: on site, remotely or both. It also has the trainer
who owns the training, a price, a capacity per kind of seat, an enrollment period and a minimum of
participants. Scheduling records who holds each seat and freezes what was promised once somebody
enrolls. When enrollment closes, it holds the session to its minimum. When a session somebody joined
is canceled, or one of its days moves, it tells the participants. This page lists the business rules
one by one, with their status and their proof. It does not describe the model again. The aggregates,
the invariants and the boundary with the Catalog are in [Bounded
contexts](../strategic-design/bounded-contexts.md#context--scheduling) and the [Context
map](../strategic-design/context-map.md). What each domain type holds is in the [README of the
Scheduling domain](../../src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/README.md).

Who acts:

- **Visitor**: anybody, signed in or not. Reads the sessions a training is offered in, on the
  training's public page ([ADR
  0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)).
- **Member**: the account that registering opens ([ADR
  0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md)). A member who has proven
  their email address enrolls in a published session that is not their own. They can withdraw until
  the session begins, and they read "My enrollments". Another member's enrollment is not found.
- **Trainer**: a member who chose, once, to offer trainings (`POST /Auth/become-trainer`). A trainer
  creates, describes, prices, publishes, unpublishes, discards, reschedules and cancels the sessions
  of their own trainings, and reads who holds a seat. Somebody else's session answers "not found",
  never "forbidden" ([ADR
  0122](../adr/0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md)).
  A trainer is still a member and may enroll in another trainer's session.
- **Administrator**: never reaches a session. When an administrator withholds a training or suspends
  a trainer in the Catalog, the fact reaches Scheduling, which cancels or keeps the sessions
  concerned ([ADR
  0118](../adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
- **The system**: the consumers that respond to the Catalog's facts and to an erased account; the
  settlement that holds each session to its minimum ([ADR
  0121](../adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)); the notices
  sent from Scheduling's own outbox ([ADR
  0132](../adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)).

### A session's life

A session's `TrainingSessionStatus` is `Draft`, `Published`, `Canceled` or `Discarded`. Every other
stage a reader may expect (enrollment open, frozen, confirmed, kept) is a fact the session holds
beside its status. It is never a status of its own.

| Stage | How the code says it | What moves the session there |
|---|---|---|
| Draft | `TrainingSessionStatus.Draft` | Creation by the training's owner (`TrainingSession.CreateDraft`), with the price the training suggests, if any. Its occurrences already hold the trainer's calendar. Only its trainer sees it. |
| Published | `TrainingSessionStatus.Published` | `PublishAsync`, once the session has an occurrence (none started yet), a delivery, an enrollment period that has not closed and closes no later than the first occurrence, a minimum, a price, and a training on offer in the Catalog. |
| Enrollment open | `EnrollmentPeriod` with `OpensAt <= now < ClosesAt` | Time alone. A published session can be enrolled in only inside its period. |
| Frozen | `EnrollmentHasBegun` | The first seat taken. From then on the schedule, the delivery mode and place, the enrollment period, the minimum and the price no longer change, and a day moves only by a reschedule. The flag stays set when the seat is given back. |
| Kept for its participants | `KeptForItsParticipants` | Its training was withdrawn while somebody held a seat. The session is still delivered, takes nobody new and is never unpublished. |
| Settled | `EnrollmentSettled` | The settlement, once enrollment has closed. If the session is at or above its minimum, it stays `Published` and is confirmed. If it is below and has not begun, it is canceled for `BelowMinimum`. If it is below and has already begun, it is only marked settled ([ADR 0123](../adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md)). |
| Back to draft | `Unpublish` | The trainer, while no seat is taken, the session is not kept for its participants, and it is not over. A session frozen earlier stays frozen. |
| Canceled | `TrainingSessionStatus.Canceled`, with its `SessionCancellation` | A published session that is not over, canceled by its trainer for a cause they choose, or by the system: training withdrawn, trainer withdrawn, minimum not reached. The trainer's calendar is freed and the session is kept. |
| Discarded | `TrainingSessionStatus.Discarded` | A draft thrown away by its trainer, or by its training being deleted or transferred, or its trainer deleted. Never stored: it is removed in the same commit. |

### An enrollment's life

An `Enrollment` is one member's episode in one session, made and ended only through
`EnrollmentDomainService` ([ADR
0127](../adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)).

- **Confirmed** (`EnrollmentStatus.Confirmed`): the member enrolled in a published session that
  takes new participants, while its enrollment was open. The member chose a seat the session offers
  (`DeliveryChoice`) and one was left. No approval or payment is asked. The enrollment keeps the
  session's price at that moment (`AgreedPrice`).
- **Withdrawn** (`EnrollmentStatus.Withdrawn`): the member gave the seat back before the first
  occurrence started, or their account was erased before the session began. This status is final.
  The enrollment is kept as history, and enrolling again starts a new `Enrollment`.
- **Canceled** (`EnrollmentStatus.Canceled`): the session was canceled while the member held a
  seat, so the enrollment ended with it, at the session's own instant (`CanceledAt`), in the same
  save ([ADR 0135](../adr/0135-cancel-the-enrollments-with-their-session.md)). This status is final.
  The seat stays counted, as a record of who held one. The member is told by email, and "My
  enrollments" shows the session as canceled, with its cause.

### What Scheduling does not do yet

- No payment, no refund, and no split of the price between occurrences. An enrollment is confirmed
  without paying, and the `AgreedPrice` waits for a refund that nothing computes.
- No attendance, and no proof that an occurrence was delivered, so there is no `Completed` session.
- No change of seat in a hybrid session. A participant who wants the other kind of seat withdraws
  and enrolls again, while seats and the period allow it.
- No waiting list.
- No recurrence: each occurrence is planned one by one.
- A change to the remote room triggers no notice (OPEN-09): a participant reads the new address
  in "My enrollments", but nobody tells them it changed.
- No replacement of a trainer: a session keeps the trainer it was created for.

### Glossary

| Term | Meaning |
|---|---|
| Training | What is taught, described by the Catalog. Scheduling names it by its own `TrainingId` and copies nothing of it. |
| Session | One planned delivery of a training, for one trainer: `TrainingSession`. |
| Occurrence | One dated sitting of a session, from a start to an end in Brussels time: `TrainingOccurrence`, with its `OccurrenceSchedule`. |
| Trainer's calendar | Everything one trainer is committed to deliver, across all their sessions; it refuses an overlap: `TrainerCalendar`. |
| Delivery | How a session is delivered (`DeliveryMode`: `Onsite`, `Remote`, `Hybrid`), with its place (`TrainingLocation`), remote room (`RemoteAccess`) and a `Capacity` per kind of seat: `DeliveryConfiguration`. |
| Seat | The kind of place a participant takes, `Onsite` or `Remote`: `DeliveryChoice`. Seats taken are counted in `SeatOccupancy`. |
| Price | What a seat costs, in euros, excluding VAT, with a Belgian VAT rate: `Price`. The training may suggest one (`IndicativePrice`, in the Catalog). |
| Enrollment period | When a session can be enrolled in: `EnrollmentPeriod`. |
| Offered session | A published session that takes new participants and whose enrollment has not closed, as anybody reads it: `OfferedSessionDto`. |
| Enrollment | One member's seat in one session, and what became of it: `Enrollment`, `EnrollmentStatus`. |
| Participant | The member who holds an enrollment: `Enrollment.Participant`, a `UserId`. |
| Freeze | What the first enrollment does to a session: `EnrollmentHasBegun`. A change it forbids is refused with a `*Frozen` error code, such as `TrainingSession.PriceFrozen`. |
| Minimum | The fewest participants a session needs to take place: `MinimumParticipants`. |
| Settlement | The one-time judgment of a session against its minimum when its enrollment closes: `TrainingSession.SettleEnrollment`, run by `EnrollmentSettlement`; its trace is `EnrollmentSettled`. |
| Kept for its participants | A session whose training was withdrawn after somebody joined: `KeptForItsParticipants`. |
| Withdrawal (of a training, of a trainer) | How a training or a trainer was taken away from a session: `TrainingWithdrawal`, `TrainerWithdrawal`, each `Final` or `Reversible`. |
| Reschedule | One recorded move of an occurrence after the freeze: `OccurrenceReschedule`, with a `RescheduleReason` (`Planned` or `Unforeseen`) and an optional confidential `RescheduleNote`. |
| Cancellation | Why, when and by whom a session was canceled: `SessionCancellation`. |
| Cause | The closed category a cancellation gives: `CancellationCause`. |
| Note | What the trainer wrote when canceling or rescheduling: `CancellationNote`, `RescheduleNote`. Only the trainer reads it again, and no notice or published fact carries it. |
| Fact | What Scheduling publishes after a commit: `TrainingSessionCanceledIntegrationEvent`, `TrainingOccurrenceRescheduledIntegrationEvent`. |
| Notice | An email sent from a fact, in the recipient's language, with Brussels times: `NotificationComposer.SessionCanceled`, `SessionCanceledForItsTrainer`, `OccurrenceRescheduled`. |

## Rules

### 1. Identity, members and trainers

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| USR-01 | An existing account is identified by the kernel's `UserId`. | Implemented | ADR 0112 | `AccountIdentifierRules.TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse` |
| USR-02 | `UserId` names the account that acts, never the trainer as a business party. | Implemented | ADR 0120 | `AccountIdentifierRules.NoSchedulingType_NamesATrainerByAnAccount` |
| USR-03 | A participant is identified by the `UserId` of their member account; there is no `MemberId`. `Enrollment.Participant` is a `UserId`. | Implemented | ADR 0126, ADR 0127, #178, #179 | `AccountIdentifierRules.TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse` |
| USR-04 | One user can be both a member (a participant) and a trainer: a trainer remains a member. | Implemented | ADR 0126, #178, #179 | `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| USR-05 | A trainer is a natural person who manages their own trainings. The Catalog owns the concept of trainer. | Implemented | — | — |
| USR-06 | A session is delivered by a trainer, not by an Identity account: it names its trainer with Scheduling's own `TrainerId`, whose value is the Catalog's. | Implemented | ADR 0120 | `AccountIdentifierRules.NoSchedulingType_NamesATrainerByAnAccount` |
| USR-07 | The trainer of a session never changes; no replacement by another trainer is planned. A session whose trainer can no longer deliver it is rescheduled or canceled, never reassigned. | Implemented | ADR 0118 | — |
| USR-08 | Registering opens a **member** account, and nothing else. A member becomes a trainer by choice, once, through `POST /Auth/become-trainer`; a second request answers `409`. Nobody goes back to being a plain member: only erasing the account ends it. | Implemented | ADR 0126, #178 | `MemberTest.Register_AsAMember_AnswersTheAccount_AndReadsItBack`, `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| USR-09 | A trainer can take part in another trainer's session as a member. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| USR-10 | A session is private to its trainer: only they read all of it and change it. Exceptions: anybody reads the public subset of an offered session (ENR-22), and a member reads the session of their own enrollments (ENR-23). | Implemented | ADR 0122, ADR 0128 | `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard`, `TrainingSessionTest.TheSessionsOfATraining_AreReadByItsTrainerAlone`, `EnrollmentTest.AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn` |
| USR-11 | Another trainer's session is "not found" (404) for every operation, never "forbidden" (403): a 403 would reveal that the session exists. | Implemented | ADR 0122 | `TrainingSessionTest.SomebodyElsesSession_IsNotFound_WhateverIsAskedOfIt`, `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard` |
| USR-12 | A suspended trainer keeps reading their sessions and loses every write (403). | Implemented | ADR 0053 | `AuthorizationRules.EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer`, `AuthorizationRules.NoReadOrAdministrativeAction_IsBehindTheStandingPolicy` |
| USR-13 | A member follows trainings; a trainer offers them. What a member does with their own account (language, address verification, reading `GET /Auth/me`, erasure, enrolling in a session) is guarded by `MemberPolicy`, not `TrainerPolicy`; the enrollment controllers derive from `MemberControllerBase`. | Implemented | ADR 0126, ADR 0127, #178, #179 | `MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors` |
| USR-14 | A person's first and last name belong to the account (`AccountName`), not to the trainer. The name is read where it is stored, when it is needed, and never copied onto an enrollment: the participant list and the notices read the current name. | Implemented | ADR 0126, ADR 0127, #178, #179 | `EnrollmentApplicationServiceTests.Roster_ListsWhoHoldsASeat_ByName`, `ParticipantAccountQueryTests.TheAccountsHoldingASeat_AnswerWithTheirAddressNameAndLanguage` |
| USR-15 | A trainer does not enroll in their own session (`Enrollment.OwnSession`); see ENR-17. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheSessionsOwnTrainer_IsRefused` |

**Identifiers are never swapped.** `TrainingSession.TrainerId` and the identity of a `TrainerCalendar` use Scheduling's own `TrainerId`. `OccurrenceReschedule.RescheduledBy` is a `UserId`, because it names the account that recorded the reschedule; `Enrollment.Participant` is a `UserId` too, because it names the account of the enrolled member. One is never used in place of the other.

### 2. Sessions and occurrences

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SES-01 | A training can have several sessions. | Implemented | ADR 0118 | `TrainingSessionRepositoryTests.TheSessionsOfATraining_AreEveryTrainersAndNoOtherTrainings` |
| SES-02 | A session refers to exactly one training and one responsible trainer (`TrainingSession.TrainingId`, `TrainingSession.TrainerId`). | Implemented | ADR 0120 | `TrainingSessionDraftTests.CreateDraft_ATrainingAndATrainer_StartsEmpty` |
| SES-03 | A session holds explicit occurrences (`TrainingOccurrence`, an entity that changes only through its root). A draft may hold none; a published session holds at least one, and its last occurrence cannot be removed. | Implemented | — | `TrainingSessionDraftTests.RemoveOccurrence_TheLastOneOfADraft_IsAccepted`, `TrainingSessionApplicationServiceTests.RemoveOccurrence_FreesItsHours_ButNotTheLastOfAPublishedSession` |
| SES-04 | An occurrence has a start and an end, and the end comes after the start (`OccurrenceSchedule`). | Implemented | — | `OccurrenceScheduleTests.Create_AnEndAtOrBeforeTheStart_IsRefused` |
| SES-05 | An occurrence stays identifiable across its reschedules: its identifier is stable, and it keeps their history in `Reschedules`. | Implemented | — | `TrainingSessionRescheduleTests.TwoReschedules_AreKeptOldestFirst`, `TrainingSessionRepositoryTests.ARescheduledOccurrence_ComesBackWithItsHistory` |
| SES-06 | The business calendar is expressed in `Europe/Brussels` time: the `CreateInBrusselsTime` factories resolve each day's offset, daylight saving time included. | Implemented | — | `OccurrenceScheduleTests.CreateInBrusselsTime_AWinterDayAndASummerDay_AppliesTheOffsetOfThatDay` |
| SES-07 | A local time that does not exist, or that happens twice, on a day the clocks change is refused (`TrainingSession.LocalTimeDoesNotExist`, `TrainingSession.LocalTimeIsAmbiguous`). | Implemented | — | `OccurrenceScheduleTests.CreateInBrusselsTime_TheHourTheClocksSkipInSpring_IsRefused`, `OccurrenceScheduleTests.CreateInBrusselsTime_TheHourTheClocksRepeatInAutumn_IsRefused` |
| SES-08 | A recurrence mechanism may help generate occurrences, but the final calendar is explicit. No recurrence exists in Scheduling's code. | Decided | — | — |
| SES-09 | Two occurrences of the same session cannot overlap. | Implemented | — | `TrainingSessionDraftTests.ScheduleOccurrence_ASlotOverlappingAnotherOccurrence_IsRefused`, `TrainingSessionDraftTests.ScheduleOccurrence_ASlotStartingAsAnotherEnds_IsAccepted` |
| SES-10 | An occurrence that is added must start in the future. | Implemented | — | `TrainingSessionDraftTests.ScheduleOccurrence_AStartThatIsNotInTheFuture_IsRefused` |
| SES-11 | The slots of a draft session are already reserved in the trainer's calendar (`TrainerCalendar`). | Implemented | ADR 0117 | `TrainingSessionApplicationServiceTests.PlanOccurrence_AddsTheOccurrence_AndCommitsTheTrainer` |
| SES-12 | A session whose every occurrence is over can no longer be canceled (`TrainingSession.AlreadyOver`), and an occurrence that is over is never rescheduled after the fact (`TrainingSession.OccurrenceAlreadyOver`). | Implemented | — | `TrainingSessionCancellationTests.Cancel_RecordedOnceTheSessionIsOver_IsRefused`, `TrainingSessionRescheduleTests.AReschedule_OnceTheOccurrenceWasDueToEnd_IsRefusedWhateverItsReason` |

#### Freeze details

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SES-13 | A draft's schedule and configuration can be changed, within each property's own validation. | Implemented | — | `TrainingSessionDraftTests.ChangeOccurrenceSchedule_OnADraft_ReplacesTheScheduleAndKeepsNoTrace`, `TrainingSessionDraftTests.ChangeDelivery_OnADraft_MayChangeTheModeAndThePlace` |
| SES-14 | A published session that nobody has yet taken a seat in can still be changed, within each property's own rules. | Implemented | — | `TrainingSessionPublicationTests.APublishedSessionNobodyEnrolledIn_StillChangesByAnOrdinaryEdit` |
| SES-15 | The first seat taken sets `EnrollmentHasBegun`, which stays true even if the seat is later given back. | Implemented | ADR 0127 | `TrainingSessionSeatTests.ReserveSeat_AFreeSeatDuringEnrollment_TakesItAndMarksThatEnrollmentHasBegun`, `TrainingSessionSeatTests.ReleaseSeat_ATakenSeat_FreesItAndLeavesTheScheduleFrozen` |
| SES-16 | Once a seat has been taken, the schedule is no longer rewritten freely (`TrainingSession.ScheduleFrozen`): an occurrence moves only through a recorded reschedule. | Implemented | — | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheSchedule` |
| SES-17 | Once a seat has been taken, the delivery mode and the physical place are frozen (`TrainingSession.DeliveryFrozen`). | Implemented | — | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheDeliveryModeAndThePlace` |
| SES-18 | Once a seat has been taken, the enrollment period and the minimum number of participants are frozen (`TrainingSession.EnrollmentPeriodFrozen`, `TrainingSession.MinimumParticipantsFrozen`). | Implemented | — | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheEnrollmentPeriodAndTheMinimum` |
| SES-19 | Once a seat has been taken, a capacity can grow but cannot fall below the seats already taken in its compartment (`TrainingSession.CapacityBelowOccupancy`). | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken` |
| SES-20 | The address and configuration of the remote room (`RemoteAccess`) can still change after the first seat is taken, as `TrainingSession.ChangeDelivery` allows today. Whether such a change is announced is open (DEL-12, OPEN-09). | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_TheAddressOfTheRemoteRoomMayStillChange` |

The freeze is triggered by the first seat taken, not by publication: a published session nobody has enrolled in still changes by an ordinary edit. The price freezes at the same moment (`TrainingSession.PriceFrozen`, ADR 0124).

### 3. Lifecycle of a training session

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| LIF-01 | A session is created as a `Draft`. | Implemented | — | `TrainingSessionDraftTests.CreateDraft_ATrainingAndATrainer_StartsEmpty`, `TrainingSessionTest.ASession_IsCreatedAsADraft_AndReadBackWithItsOccurrencesInOrder` |
| LIF-02 | A session is published only from `Draft`. | Implemented | — | `TrainingSessionPublicationTests.Publish_ASessionAlreadyPublished_IsRefused` |
| LIF-03 | A draft is published only if it has at least one occurrence, none of which has started, a delivery configuration, an enrollment period, a minimum number of participants, a price (`TrainingSession.NoPrice`) and a training that is on offer. Every missing piece is reported at once. | Implemented | ADR 0119, ADR 0124, #176 | `TrainingSessionPublicationTests.Publish_AnEmptyDraftOfATrainingNotOnOffer_ReportsEverythingThatIsMissingAtOnce`, `TrainingSessionPriceTests.Publish_ADraftWithoutAPrice_IsRefused`, `TrainingSessionTest.AnEmptySession_IsRefused_WithEverythingItLacks` |
| LIF-04 | A `Published` session accepts enrollments only during its enrollment period and within its capacity; see section 8. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt`, `TrainingSessionSeatTests.ReserveSeat_AFullCompartment_IsRefusedWhileTheOtherOneStillSeats`, `TrainingSessionSeatTests.ReserveSeat_ADraft_IsRefused` |
| LIF-05 | Unpublishing takes a published session back to `Draft` only if no seat is **currently** taken, the session is not kept for its participants, and it is not over. A session whose seats were all given back can return to `Draft`, and it stays frozen (`EnrollmentHasBegun`). | Implemented | ADR 0118 | `TrainingSessionPublicationTests.Unpublish_ASessionSomebodyIsEnrolledIn_IsRefused`, `TrainingSessionPublicationTests.Unpublish_OnceTheLastParticipantLeft_KeepsTheScheduleFrozen`, `TrainingSessionPublicationTests.Unpublish_ASessionKeptForItsParticipants_IsRefused` |
| LIF-06 | `Cancel` applies only to a published session that is not already canceled and whose occurrences are not all over; a session with participants can be canceled, and so can a session under way. | Implemented | #172 | `TrainingSessionPublicationTests.Cancel_APublishedSession_CancelsItAndKeepsItsSeats`, `TrainingSessionPlanningDomainServiceTests.Cancel_ASessionWhoseEveryOccurrenceIsOver_IsRefused`, `TrainingSessionPlanningDomainServiceTests.Cancel_ASessionStillUnderWay_IsAccepted` |
| LIF-07 | `Discard` applies only to a draft; the repository deletes the draft in the same commit, and its hours return to the trainer's calendar. | Implemented | ADR 0117, #172 | `TrainingSessionPlanningDomainServiceTests.Discard_APublishedOrACanceledSession_IsRefusedAndKeepsTheTrainerCommitted`, `CancelAndDiscardTrainingSessionCommandHandlerTests.Discard_DeletesTheDraft_AndFreesTheCalendar` |
| LIF-08 | The statuses are `Draft`, `Published`, `Canceled` and `Discarded`. | Implemented | — | `ClosedSetNameTests.EveryStatus_IsResolvedFromItsName` |
| LIF-09 | `Discarded` is a transient status, never kept as a lasting record. | Implemented | — | `TrainingSessionApplicationServiceTests.Discard_ADraft_DeletesIt_AndGivesItsHoursBack` |
| LIF-10 | There is no `Completed` status in the current model. | Implemented | — | — |
| LIF-11 | There is no persistent `Confirmed` status; the outcome of the minimum is carried by `EnrollmentSettled`. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_AtTheMinimumOnceClosed_ConfirmsTheSession` |
| LIF-12 | A canceled session is kept. | Implemented | #172 | `SessionCancellationStorageTests.ATrainersCancellation_IsReadBackWhole`, `TrainingSessionPublicationTests.ACanceledSession_RefusesEveryChange` |

**Use cases**, the same in both stacks: create a session, plan an occurrence, describe the delivery, describe the enrollment period, set the minimum, set the price (#176), publish, unpublish, cancel, discard a draft, move, remove and reschedule an occurrence, read a session or the sessions of a training, read its participants (#179). The read exposes the price, the seats taken per compartment, `EnrollmentHasBegun`, `EnrollmentSettled`, `KeptForItsParticipants`, the cancellation cause and the history of reschedules. For members and visitors: read the offered sessions of a training (anonymous, #180), enroll, withdraw, read an enrollment and "My enrollments" (#179, #180); see section 8.

**Screens** (#181, #189): from the training's page, the trainer plans, describes and publishes a session; from the session's page, they reschedule a day (reason `Planned` or `Unforeseen`, optional note), cancel the session (cause, optional note), read the paged list of participants and the reschedule history of a day.

#### 3.1 Cancellation and its cause

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CAN-01 | Every cancellation records its cause, its instant and, when a person decided it, their account (`SessionCancellation`). | Implemented | #172 | `TrainingSessionCancellationTests.Cancel_ByTheTrainer_KeepsWhyWhenAndWho`, `SessionCancellationStorageTests.TheSystemsCancellation_IsReadBackAsTheSystems` |
| CAN-02 | The trainer cancels for a required cause: `TrainerUnavailable`, `VenueUnavailable`, `InsufficientDemand` or `Other`. | Implemented | #172 | `TrainingSessionCancellationTests.ChosenByTheTrainer_OneOfTheFourCauses_IsAccepted` |
| CAN-03 | The system records causes of its own: `TrainingWithdrawn` and `TrainerWithdrawn` (the consumers), `BelowMinimum` (the settlement). The trainer cannot name them (`TrainingSession.UnknownCancellationCause`). | Implemented | ADR 0118, ADR 0121, #172 | `TrainingSessionCancellationTests.ChosenByTheTrainer_ASystemCauseOrAnUnknownOne_IsRefused`, `CancelAndDiscardTrainingSessionCommandHandlerTests.Cancel_ForACauseOnlyTheSystemRecords_IsRefused`, `TrainingSessionCancellationTests.AWithdrawnTrainer_RecordsItsCause` |
| CAN-04 | The cancellation note is optional, from 1 to 500 characters, and confidential: read back by the trainer alone, never told to the participants. The published cancellation fact does not carry it (NOT-03). | Implemented | ADR 0132, #172 | `TrainingSessionCancellationTests.CancellationNote_IsTrimmed_AndRefusedBlankOrTooLong`, `IntegrationEventRules.NoFact_CarriesAConfidentialNote` |
| CAN-05 | An unknown cause and an invalid note are reported together, and nothing is written. | Implemented | #172 | `TrainingSessionApplicationServiceTests.Cancel_AnUnknownCauseAndABlankNote_ReportsBoth_AndWritesNothing` |
| CAN-06 | A session canceled before causes were recorded has no cause. | Observed | #172 | — |

Do not conclude that a session is completed merely because its last occurrence has ended: the model does not yet prove that the occurrences were actually delivered. What "really over" means for the business is to be settled with Attendance.

### 4. Publication and the Catalog

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| PUB-01 | A session can only be created for a training owned by the current trainer (`ICurrentUserService.TrainerId`); the session's trainer is the training's owner, asked through `ITrainingOwnerQuery`. | Implemented | ADR 0116, ADR 0120 | `TrainingSessionApplicationServiceTests.Create_ForOnesOwnTraining_StoresADraftOfThatTrainer` |
| PUB-02 | In that use case, an unknown training and a training owned by another trainer both answer "not found". | Implemented | ADR 0122 | `TrainingSessionApplicationServiceTests.Create_ForAnUnknownTraining_IsNotFound`, `TrainingSessionApplicationServiceTests.Create_ForSomebodyElsesTraining_IsNotFound`, `TrainingSessionTest.ASession_ForSomebodyElsesTraining_OrForNone_IsRefused` |
| PUB-03 | When it is published, the session asks the Catalog whether its own training is on offer, through a port declared beside it (`ITrainingOffer`). | Implemented | ADR 0119 | `TrainingSessionPublicationTests.Publish_AsksAboutTheSessionsOwnTraining`, `CrossContextQuestionRules.TheOfferOfATraining_ReachesTheSessionThroughAPortOfItsOwn`, `TrainingSessionTest.ASession_WhoseTrainingIsNotOnOffer_IsRefused` |
| PUB-04 | "On offer" means that the training exists, is published (neither unpublished nor withheld), and its trainer is not suspended. | Implemented | ADR 0119 | `TrainingOfferQueryTests.AWithheldTraining_IsNotOnOffer`, `TrainingOfferQueryTests.APublishedTrainingOfASuspendedTrainer_IsNotOnOffer`, `TrainingOfferQueryTests.AnIdentifierNoTrainingAnswersTo_IsNotOnOffer` |
| PUB-05 | The decision reads the Catalog's write model, not a search index that may lag behind it. | Implemented | ADR 0119 | — |
| PUB-06 | Enrollment closes strictly after it opens, and no later than the start of the first occurrence. | Implemented | — | `EnrollmentPeriodTests.Create_ACloseAtOrBeforeTheOpening_IsRefused`, `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodStillOpenWhenTheFirstOccurrenceStarts_IsRefused`, `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodClosingAsTheFirstOccurrenceStarts_IsAccepted` |
| PUB-07 | Publishing fails without a `MinimumParticipants`. | Implemented | ADR 0121 | `TrainingSessionPublicationTests.Publish_ADraftWithoutAMinimumOfParticipants_IsRefused` |
| PUB-08 | A session whose enrollment period has already opened can be published; enrollment is then open from the moment of publication. | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatOpenedInThePast_OpensEnrollmentAtOnce` |
| PUB-09 | A session whose enrollment period has already closed is not published (`TrainingSession.EnrollmentAlreadyClosed`); a period closing at the very instant of publication counts as closed. | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatHasAlreadyClosed_IsRefused`, `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodClosingAtTheInstantOfPublication_IsRefused`, `TrainingSessionTest.ASessionWhoseEnrollmentHasAlreadyClosed_IsNotPublished` |
| PUB-10 | The enrollment period of a published session cannot be changed to one that has already closed; a draft accepts any period, which is checked at publication. | Implemented | #170 | `TrainingSessionPublicationTests.ChangeEnrollmentPeriod_APeriodThatHasAlreadyClosed_IsRefusedOnlyOnceTheSessionIsPublished`, `TrainingSessionApplicationServiceTests.ChangeEnrollmentPeriod_OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing` |
| PUB-11 | No minimum time is required between publication and the close of enrollment: the trainer chooses the close, and the minimum is judged there. | Implemented | ADR 0121 | — |

### 5. Withdrawal of a training or a trainer: the Scheduling consumers

#### 5.1 Withdrawal rules

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| INT-01 | `TrainingDeletedIntegrationEvent`, answered as `TrainingWithdrawal.Final`: a draft is deleted; a published session with no seat taken is canceled; a published session with seats taken is kept for its participants and closed to new ones. A session already over is left as it is. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTraining_DiscardsDraftsCancelsEmptySessionsAndKeepsTheOthers`, `TrainingSessionWithdrawalTests.WithdrawTraining_EitherWay_KeepsASessionWithAParticipant`, `TrainingSessionWithdrawalTests.WithdrawTraining_APublishedSessionThatIsOver_LeavesItAsItWas` |
| INT-02 | `TrainingTransferredIntegrationEvent`, answered as `TrainingWithdrawal.Final` for the sessions of the former owner: the same outcome as a final withdrawal. The current owner is asked again when the fact is delivered. | Implemented | ADR 0118, ADR 0120 | `SessionWithdrawalConsumerTests.ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne` |
| INT-03 | `TrainingUnpublishedIntegrationEvent`, answered as `TrainingWithdrawal.Reversible`: a draft is kept; a published session with no seat taken is canceled; a published session with seats taken is kept for its participants and closed to new ones. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.AnUnpublishedTraining_KeepsDraftsAndCancelsEmptySessions`, `TrainingSessionWithdrawalTests.WithdrawTraining_Reversible_LeavesADraftAsItWas` |
| INT-04 | `TrainingWithheldIntegrationEvent`, answered as `TrainingWithdrawal.Reversible`: the same rule as an unpublished training. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne` |
| INT-05 | `TrainerDeletedIntegrationEvent`, answered as `TrainerWithdrawal.Final`: a draft is deleted; a published session is canceled even when participants hold seats; sessions already over are left unchanged. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTrainer_HasEverySessionCanceled`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_APublishedSessionThatIsOver_LeavesItAsItWas` |
| INT-06 | `TrainerSuspendedIntegrationEvent`, answered as `TrainerWithdrawal.Reversible`: a draft is kept with its hours; a published session is canceled even when participants hold seats, a session kept for its participants included; sessions already over are left unchanged. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ASuspendedTrainer_HasEveryPublishedSessionCanceled_AndKeepsTheirDrafts`, `TrainingSessionWithdrawalTests.ASuspension_CancelsASessionKeptForItsParticipants`, `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts` |
| INT-07 | `TrainerReinstatedIntegrationEvent` has no Scheduling consumer: a session canceled earlier does not come back by itself. | Implemented | ADR 0118 | — |

#### 5.2 Invariants and integration

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| INT-08 | Scheduling handles these facts in consumers of its own and changes only its own aggregates. | Implemented | ADR 0118 | `IntegrationEventRules.EveryConsumerThatCommits_CommitsItsOwnContextsReaction` |
| INT-09 | The changes are committed through `ISchedulingUnitOfWork`. | Implemented | ADR 0114, ADR 0118 | `BoundedContextPersistenceRules.NoSchedulingType_AsksForTheBareUnitOfWork` |
| INT-10 | A session with participants whose training is withdrawn becomes `KeptForItsParticipants`: no new participant can join it (`TrainingSession.TrainingWithdrawn`), and one already in it can still leave. | Implemented | ADR 0118 | `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_RefusesANewOne`, `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_StillLetsOneOfThemGo` |
| INT-11 | `KeptForItsParticipants` is permanent: such a session is never taken back to a draft or published again. | Implemented | ADR 0118 | `TrainingSessionPublicationTests.Unpublish_ASessionKeptForItsParticipants_IsRefused`, `TrainingSessionRepositoryTests.ASessionKeptForItsParticipants_ComesBackKept` |
| INT-12 | Withdrawing a trainer cancels published sessions even when seats are taken, unlike withdrawing only the training. | Implemented | ADR 0118 | `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant`, `TrainingSessionWithdrawalTests.ASuspension_CancelsAPublishedSessionEvenWithAParticipant` |
| INT-13 | A transfer asks `ITrainingOwnerQuery` for the current owner, rather than trusting the fact's payload alone. | Implemented | ADR 0116, ADR 0120 | `SessionWithdrawalConsumerTests.ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne` |
| INT-14 | The Catalog's facts are delivered after the commit, through the outbox; the contexts converge eventually. | Implemented | ADR 0024, ADR 0025, ADR 0118 | — |
| INT-15 | When a seat is reserved at the same time as a consumer decides, the version check must keep the consumer from overwriting the reservation. | Implemented | ADR 0118 | `SchedulingPersistenceTests.TwoWritersOfOneSession_TheSecondLosesTheRace`, `TrainingSessionRepositoryTests.AChangeToAnOccurrenceAlone_StillWritesTheSessionsRow` |

A consumer therefore marks a session as changed even when none of its visible business properties changed, only to have its concurrency version checked, so that a decision taken on a stale state is never applied.

#### 5.3 Effects not covered

Every session these consumers cancel goes through `TrainingSession.Cancel` and publishes `TrainingSessionCanceledIntegrationEvent` (ADR 0132, #190): its confirmed participants and its trainer are told by email (NOT-01, NOT-06). The code still makes **no refund**, because no payment exists, and a canceled session ends the enrollments that still held a seat in it (ENR-21, ADR 0135). The financial rules have yet to be settled for a suspended or deleted trainer, and for a training withheld after its session has started. A session kept for its participants (`KeptForItsParticipants`) is not canceled, and nobody is told anything.

### 6. TrainerCalendar and availability

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CAL-01 | There is one calendar per trainer, identified by Scheduling's `TrainerId`. | Implemented | ADR 0117, ADR 0120 | `TrainerCalendarTests.OpenFor_ATrainer_IsIdentifiedByTheTrainerAndStartsEmpty`, `SchedulingPersistenceTests.ASecondCalendarForOneTrainer_IsRefusedAsAUniquenessViolation` |
| CAL-02 | Two occurrences of the same trainer cannot overlap, even in different sessions (`TrainerCalendar.Overlap`). | Implemented | ADR 0117 | `TrainerCalendarTests.PlanningAnOccurrence_ASlotOverlappingAnOccurrenceOfAnotherSession_IsRefused`, `TrainingSessionTest.AnOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsAConflict` |
| CAL-03 | An occurrence planned in a draft already reserves its slot. | Implemented | ADR 0117 | `TrainerCalendarTests.PlanningAnOccurrence_AFreeSlot_CommitsTheTrainer`, `TrainingSessionApplicationServiceTests.PlanOccurrence_AddsTheOccurrence_AndCommitsTheTrainer` |
| CAL-04 | Planning, moving, removing or rescheduling an occurrence changes the session and the calendar together, through `TrainingSessionPlanningDomainService`; canceling or discarding a session frees its hours the same way. | Implemented | ADR 0117 | `SessionAndCalendarRules.TheTrainersCalendar_ChangesOnlyThroughThePlanningService`, `SessionAndCalendarRules.EveryChangeThePlanningServiceMakes_IsMadeByNothingElse`, `TrainingSessionPlanningDomainServiceTests.RescheduleOccurrence_Accepted_MovesTheTrainersCommitmentWithTheOccurrence` |
| CAL-05 | Commitments that have ended may be dropped when the calendar is written; the history stays in the sessions. | Implemented | ADR 0117 | `TrainerCalendarTests.AWrite_DropsTheCommitmentsThatHaveEndedAndKeepsTheOneUnderWay` |
| CAL-06 | Two concurrent writers of the same calendar cannot both commit the same slot while ignoring the other's version change. | Implemented | ADR 0114 | `SchedulingPersistenceTests.TwoReservationsOfOneCalendar_TheSecondLosesTheRace`, `TrainerCalendarRepositoryTests.ACalendarChangedUnderTheUnitOfWork_IsAConcurrencyConflict`, `TrainingSessionTest.TwoOccurrences_TakingTheSameSlotAtOnce_LetExactlyOneThrough` |

### 7. Delivery, capacity and access

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| DEL-01 | The delivery modes are `Onsite`, `Remote` and `Hybrid`. | Implemented | — | `ClosedSetNameTests.EveryDeliveryMode_IsCreatedFromItsName` |
| DEL-02 | `Onsite` requires a `TrainingLocation` and an onsite capacity. | Implemented | — | `DeliveryConfigurationTests.Onsite_CarriesAPlaceAndItsCapacity_AndOffersNoRemoteSeat`, `DeliveryConfigurationTests.Create_APartTheModeNeedsAndDoesNotGet_IsRefusedOncePerMissingPart` |
| DEL-03 | `Remote` requires an HTTPS `RemoteAccess` and a remote capacity. | Implemented | — | `DeliveryConfigurationTests.Remote_CarriesARemoteRoomAndItsCapacity_AndOffersNoSeatInARoom` |
| DEL-04 | `Hybrid` requires both configurations and both capacities. | Implemented | — | `DeliveryConfigurationTests.Hybrid_KeepsTwoCapacities_AndAddsThemOnlyToSayHowManyTheSessionSeats` |
| DEL-05 | The onsite and remote capacities are independent; they do not form one interchangeable pool. | Implemented | — | `TrainingSessionSeatTests.ReserveSeat_AFullCompartment_IsRefusedWhileTheOtherOneStillSeats` |
| DEL-06 | Each seat taken is counted in its own compartment (`SeatOccupancy`). | Implemented | ADR 0127 | `TrainingSessionSeatTests.ReserveSeat_AFreeSeatDuringEnrollment_TakesItAndMarksThatEnrollmentHasBegun` |
| DEL-07 | A reservation is refused when the chosen compartment is full or not offered (`TrainingSession.SeatsExhausted`, `TrainingSession.SeatNotOffered`); only `EnrollmentDomainService` takes a seat. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_AKindOfSeatTheSessionDoesNotOffer_IsRefused`, `EnrollmentDomainServiceTests.EnrollAsync_TheLastSeat_GoesToOneMember`, `EnrollmentRules.NoCode_MovesASeatExceptTheEnrollmentsDomainService` |
| DEL-08 | A capacity cannot be reduced below its current occupancy. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken` |
| DEL-09 | The minimum number of participants cannot exceed the total capacity (`TrainingSession.MinimumAboveCapacity`). | Implemented | — | `TrainingSessionDraftTests.ChangeMinimumParticipants_MoreThanTheSessionSeats_IsRefused`, `TrainingSessionDraftTests.ChangeDelivery_FewerSeatsThanTheMinimum_IsRefused` |
| DEL-10 | Remote access is an absolute HTTPS URL (`TrainingSession.InvalidRemoteAccessUrl`). | Implemented | — | `PlaceTests.RemoteAccess_AnAbsoluteHttpsAddress_ReturnsSuccess`, `PlaceTests.RemoteAccess_AnythingButAnAbsoluteHttpsAddress_IsRefused` |
| DEL-11 | The holder of a confirmed enrollment reads how to get in from their own seat, in their enrollment: a seat in the room reads the place (name, street, postal code, city, instructions), a seat in the remote room reads the remote room (address, instructions), and neither reads the other half. The public read never exposes any of it. | Implemented | ADR 0128, ADR 0138 | `SessionOfferRules.AParticipant_ReadsTheAccessOfTheirOwnSeatAlone`, `SessionOfferRules.NoOpenSessionContract_CarriesWhatOnlyAParticipantReads`, `SessionAccessTests.TheJoin_NarrowsTheSessionToTheEnrollmentsSeat` |
| DEL-13 | A withdrawn enrollment, or one canceled with its session, reads no access at all. | Implemented | ADR 0138 | `SessionAccessTests.AnEnrollmentThatNoLongerTakesPart_ReadsNothing`, `EnrollmentAccessQueryTests.EachEnrollment_ReadsTheAccessOfItsOwnSeat` |
| DEL-14 | The member's confirmation of enrollment carries how to get in from their seat, read when the notice is sent. | Implemented | ADR 0136, ADR 0138 | `NotificationComposerTests.EnrollmentConfirmed_OnSite_SaysWhereToGo`, `EnrollmentNoticeConsumerTests.AnEnrollment_IsConfirmedToItsMember` |
| DEL-12 | A change to the `RemoteAccess` may need to be announced, depending on how much it changes. | Open (OPEN-09) | — | — |

`SeatOccupancy` holds only the `Onsite` and `Remote` counters. It cannot tell who holds a seat: the `Enrollment` aggregate names the participant and their seat (ADR 0127), and a session's occupancy is always the number of its confirmed enrollments (ENR-16).

### 8. Enrollment and withdrawal

Enrollment is built. `Enrollment` is an aggregate of its own, and the session keeps the count of its seats (ADR 0127). Both stacks reach it through the same use cases (`EnrollmentChange`). The member's screens come with ADR 0128 (#180), and the trainer's list of participants with #189.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ENR-01 | A member enrolls in a whole session, never in a single occurrence: an enrollment names its `TrainingSessionId` and nothing narrower. | Implemented | ADR 0127, #179 | — |
| ENR-02 | The participant is the `UserId` of their member account (`Enrollment.Participant`); nothing from the account is copied onto the enrollment, and the name is read from the account when it is needed. | Implemented | ADR 0126, ADR 0127, #179 | `EnrollmentApplicationServiceTests.Roster_ListsWhoHoldsASeat_ByName` |
| ENR-03 | A member holds at most one confirmed enrollment per session. The use case checks it (`Enrollment.AlreadyEnrolled`), a unique index filtered on the confirmed rows (`IX_Enrollment_OneActivePerParticipant`) guarantees it, and a request that loses the race against the index gets the same answer (`409`). | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_Twice_IsRefusedAndTakesOneSeat`, `EnrollmentApplicationServiceTests.Enroll_LosingTheRaceToTheIndex_AnswersAlreadyEnrolled`, `EnrollmentRules.TheDatabase_HoldsOneSeatPerMemberAndSession` |
| ENR-03a | A member may enroll in several sessions of the same training: uniqueness holds per session, not per training. | Implemented | ADR 0127, #179 | — |
| ENR-04 | Enrolling needs a published session that still takes new participants (not `KeptForItsParticipants`) and an open enrollment period, from `OpensAt` included to `ClosesAt` excluded. A draft or a canceled session is "not found" for enrollment, because the use case reads it through `GetPublishedAsync`. | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_InADraft_IsNotFound`, `TrainingSessionSeatTests.ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt`, `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_RefusesANewOne` |
| ENR-05 | An enrollment takes one seat in the compartment chosen, `Onsite` or `Remote`. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_AFreeSeatDuringEnrollment_TakesItAndMarksThatEnrollmentHasBegun` |
| ENR-06 | An enrollment is refused when the compartment is full (`TrainingSession.SeatsExhausted`) or when the session offers no such seat (`TrainingSession.SeatNotOffered`). When two members race for the last seat, the session's version settles it and the loser gets a conflict (`409`) to read again. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_AFullCompartment_IsRefusedWhileTheOtherOneStillSeats`, `TrainingSessionSeatTests.ReserveSeat_AKindOfSeatTheSessionDoesNotOffer_IsRefused`, `EnrollmentHandlerTests.Enroll_LosingTheRaceForTheSeat_AnswersAConflict` |
| ENR-07 | An accepted withdrawal gives the seat back; the enrollment becomes `Withdrawn`, records when (`WithdrawnAt`), and is kept. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_BeforeTheSessionBegins_GivesTheSeatBack`, `EnrollmentHandlerTests.Withdraw_GivesTheSeatBack_AndTheListKeepsIt` |
| ENR-08 | Once anybody has enrolled, the schedule stays frozen (`EnrollmentHasBegun`), even if that enrollment is later withdrawn. | Implemented | ADR 0127 | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheSchedule`, `TrainingSessionSeatTests.ReleaseSeat_ATakenSeat_FreesItAndLeavesTheScheduleFrozen` |
| ENR-09 | A trainer may enroll as a participant in another trainer's session. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| ENR-10 | A participant may withdraw of their own accord until the first occurrence starts, and the withdrawal gives the seat back. No refund is owed in the initial scope, and no payment exists. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_BeforeTheSessionBegins_GivesTheSeatBack`, `EnrollmentApplicationServiceTests.Withdraw_BeforeTheSessionBegins_GivesTheSeatBack` |
| ENR-11 | Once the first occurrence has started, the participant can no longer withdraw (`Enrollment.SessionStarted`). | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_OnceTheSessionHasBegun_IsRefused`, `EnrollmentApplicationServiceTests.Withdraw_OnceTheSessionHasBegun_IsRefused` |
| ENR-12 | There is no waiting list. A seat given back after enrollment closed is free again, but enrollment does not reopen for it. | Implemented | ADR 0127 | — |
| ENR-13 | In a hybrid session, a participant may switch between `Onsite` and `Remote` before the first occurrence starts, if the destination compartment has a seat left; after it starts, the switch is refused. ADR 0127 leaves this to a decision of its own, which will bring its own state. | Decided | ADR 0127 | — |
| ENR-14 | Enrolling again after a withdrawal opens a new episode; the earlier one is kept with its price and its history. A withdrawn enrollment is never reactivated. | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_AfterWithdrawing_StartsANewEnrollment` |
| ENR-15 | An enrollment is one episode of one member in one session: its session, participant, seat, agreed price and enrollment instant never change. Its status goes one way, from `Confirmed` to `Withdrawn`, and there is no other state. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_TwiceOver_IsRefused_AndGivesNoSecondSeatBack`, `EnrollmentRepositoryTests.AnEnrollment_ComesBackAsItWasWritten` |
| ENR-16 | Only `EnrollmentDomainService` takes or gives back a seat, so a session's occupancy is always the number of its confirmed enrollments. The session and the enrollment are saved in the same commit. | Implemented | ADR 0127 | `EnrollmentRules.NoCode_MovesASeatExceptTheEnrollmentsDomainService` |
| ENR-17 | A session's own trainer cannot enroll in it (`Enrollment.OwnSession`). | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheSessionsOwnTrainer_IsRefused`, `EnrollmentHandlerTests.Enroll_AsTheSessionsTrainer_IsRefused` |
| ENR-18 | A member who has not proved their email address cannot enroll (`Enrollment.UnverifiedParticipant`): every notice about the enrollment goes to that address. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AnUnverifiedMember_IsRefused`, `EnrollmentApplicationServiceTests.Enroll_WithAnUnverifiedAddress_IsRefused` |
| ENR-19 | A withdrawal after enrollment closed does not trigger a second check of the minimum (see MIN-07). | Implemented | ADR 0121, ADR 0127 | `TrainingSessionSettlementTests.AConfirmedSession_IsNotCanceled_WhenAParticipantLeavesAfterTheClose` |
| ENR-20 | An erased account gives back its seats in published sessions that have not started; its enrollments are kept, withdrawn. A seat in a session that has started, or in a session that is no longer published, stays as it is. The consumer (`WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler`) is idempotent when the fact is delivered again. | Implemented | ADR 0127, #179 | `EnrollmentErasureConsumerTests.AnErasedAccount_GivesBackTheSeatsOfSessionsToCome`, `EnrollmentErasureConsumerTests.AnErasedAccount_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft` |
| ENR-21 | A canceled session ends the enrollments that still held a seat in it: each becomes `Canceled`, with the session's cancellation instant as `CanceledAt`, in the save that canceled the session, whoever canceled it. A withdrawn enrollment stays withdrawn. The seat stays counted, and the enrollment still appears among the session's participants. A participant of a canceled session cannot withdraw, because nothing is left to give back. | Implemented | ADR 0135 | `EnrollmentDomainServiceTests.CancelWithItsSession_ACanceledSession_EndsTheEnrollmentAndKeepsTheSeatCounted`, `EnrollmentCancellationTests.CancelingASession_EndsItsConfirmedEnrollmentsInTheSameSave`, `EnrollmentCancellationTests.ACanceledSession_StillListsTheParticipantsItEnded` |
| ENR-22 | Anybody, even anonymous, reads the sessions offered for a training (`GET /OfferedSession/trainings/{trainingId}`): occurrences, delivery mode, venue name and city, price, enrollment opening and closing, seats left on site and remote. Never the street, the access instructions, the address of the remote room, the minimum or the reschedule history. The sessions offered are the published ones that take new participants and whose enrollment has not closed, the soonest closing first; a session whose enrollment has not opened yet is offered with its opening date; an unknown training answers an empty page. | Implemented | ADR 0128, #180 | `OfferedSessionsTests.TheOffer_IsTheOpenPublishedSessions_ClosingSoonestFirst`, `SessionOfferRules.NoOpenSessionContract_CarriesWhatOnlyAParticipantReads`, `EnrollmentTest.AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn` |
| ENR-23 | A member enrolls from the catalog (choosing the seat when the session offers both, with the agreed price shown) and reads their enrollments (`GET /Enrollment/mine`): training and its current title, days, seat, price, the session's status and, if it was canceled, its cause (never the note). They withdraw there from a session to come, after confirming. Another member's enrollment is "not found". | Implemented | ADR 0128, #180 | `EnrollmentTest.AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn`, `EnrollmentTest.AMember_Withdraws_AndNobodyElseReachesTheirEnrollment`, `EnrollmentsTests.Withdrawing_AsksFirst_ThenGivesTheSeatBack` |
| ENR-24 | The trainer reads the paged list of their session's confirmed participants (`GET /TrainingSession/{trainingSessionId}/enrollments`), newest first, each named by the current name of their account; another trainer's session is "not found". The screen is on the session's page. | Implemented | ADR 0127, #179, #189 | `EnrollmentTest.AMember_Enrolls_AndTheTrainerReadsThemOnTheRoster`, `EnrollmentApplicationServiceTests.Roster_OfSomebodyElsesSession_IsNotFound`, `SessionParticipantsTests.ALongRoster_OffersTheNextPage_AndReadsItWhenAsked` |
| ENR-25 | An enrollment raises `ParticipantEnrolledDomainEvent`, and a participant's own withdrawal raises `ParticipantWithdrewDomainEvent`; each becomes a fact staged in Scheduling's outbox, with the seats of that kind as the change left them. A seat given back because the account was erased raises nothing, and a refused enrollment or withdrawal raises nothing. | Implemented | ADR 0136 | `EnrollmentDomainServiceTests.EnrollAsync_AnnouncesTheParticipantAndTheirSeat`, `EnrollmentDomainServiceTests.WithdrawTheErasedAccount_GivesTheSeatBackAndAnnouncesNothing`, `EnrollmentFactTranslationTests.AnEnrollment_IsPublishedWithTheSeatsAsTheChangeLeftThem` |

The existence of `Enrollment` does not mean that an enrollment can wait for a payment, be canceled with its session, or change compartment: ADR 0127 keeps each of those states for a later decision.

### 9. Price and refunds

The price belongs to the session (ADR 0124); the training can only suggest one (ADR 0125). No payment and no refund exist in the code.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| FIN-01 | The currency is the euro, and one price covers the whole session, on site and remote alike (Scheduling's `Price` value object). | Implemented | ADR 0124, #176 | — |
| FIN-02 | The price is entered excluding VAT, to the cent, from 0 to 100,000 EUR, with one of the Belgian VAT rates (0, 6, 12 or 21 %). The VAT and the amount including VAT are computed, rounded to the cent (half away from zero), and never stored. Zero is a free session. | Implemented | ADR 0124, #176 | `TrainingSessionPriceTests.Price_AnAmountOutOfBoundsOrFinerThanTheCent_IsRefused`, `TrainingSessionPriceTests.Price_AcceptsTheBelgianRatesAlone`, `TrainingSessionPriceTests.Price_ComputesItsVat_ToTheCent` |
| FIN-03 | No payment is required before enrolling in the initial scope: an enrollment is confirmed at once. This needs confirming again: ADR 0124 speaks of participants who pay when they enroll, and ADR 0127 lists a payment awaited before confirmation among the decisions to come. | Implemented | ADR 0124, ADR 0127 | — |
| ~~FIN-04~~ | The current price could change for new enrollments after earlier ones. Rejected by the business: a session costs all its participants the same. Replaced by FIN-18. | Withdrawn | ADR 0124 | — |
| FIN-05 | Each enrollment keeps for good the price agreed when it was made (`Enrollment.AgreedPrice`). | Implemented | ADR 0124, ADR 0127, #179 | `EnrollmentDomainServiceTests.TheAgreedPrice_IsFrozenInTheEnrollment` |
| FIN-06 | A change of the current price alters no agreed price already recorded. This holds by construction: the price is frozen by the first enrollment (FIN-18), and an agreed price never changes (ENR-15). | Implemented | ADR 0124, ADR 0127 | `TrainingSessionPriceTests.ChangePrice_ChangesUntilTheFirstEnrollment_ThenIsFrozen`, `EnrollmentDomainServiceTests.TheAgreedPrice_IsFrozenInTheEnrollment` |
| FIN-07 | A refund is computed from the agreed price of the enrollment concerned. No refund calculator exists. | Decided | ADR 0124 | — |
| FIN-08 | The price covers the whole session; it is to be split across occurrences in proportion to their duration. | Decided | — | — |
| FIN-09 | The share of the price allotted to each occurrence stays the same when an occurrence is rescheduled. | Decided | — | — |
| FIN-10 | The domain computes an entitlement and an amount; it does not move the money. | Decided | — | — |
| FIN-11 | If no occurrence was delivered before a whole session is canceled, the refund owed is the full amount. The cancellation notice does not announce it until the product does it (NOT-10). | Decided | — | — |
| FIN-12 | If some occurrences were delivered, the refund covers the part not delivered. How it is computed is not decided. | Open (OPEN-04, OPEN-12) | — | — |
| FIN-13 | A personal absence gives no automatic right to a refund. | Decided | — | — |
| FIN-14 | A voluntary withdrawal before the first occurrence gives no refund in the initial scope. The withdrawal is built and moves no money. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_BeforeTheSessionBegins_GivesTheSeatBack` |
| ~~FIN-15~~ | Where the current price lives was not decided. Resolved (OPEN-02): the current price is on the session. | Withdrawn | ADR 0124, ADR 0125 | — |
| FIN-16 | How cents are rounded when the price is split across occurrences is not decided. | Open (OPEN-04) | — | — |
| FIN-17 | A session is not published without a price (`TrainingSession.NoPrice`). | Implemented | ADR 0124, #176 | `TrainingSessionPriceTests.Publish_ADraftWithoutAPrice_IsRefused` |
| FIN-18 | The trainer sets or changes their session's price (`ChangePrice`, under `If-Match`) until the first enrollment; from then on the price is frozen (`TrainingSession.PriceFrozen`), like the enrollment period and the minimum. A canceled session refuses any price change. | Implemented | ADR 0124, #176 | `TrainingSessionPriceTests.ChangePrice_ChangesUntilTheFirstEnrollment_ThenIsFrozen` |
| FIN-19 | A training may suggest an indicative price (`IndicativePrice`, in the Catalog, optional). A new session starts from that price, read once, when it is created (`ITrainingIndicativePriceQuery`); from then on it keeps its own, and a change of the suggestion reprices no session. A suggestion that the rules of `Price` refuse is no suggestion: the draft is created without a price. | Implemented | ADR 0125, #177 | `TrainingSessionDraftTests.CreateDraft_APriceItsTrainingSuggests_StartsFromItThenKeepsItsOwn`, `CreateTrainingSessionCommandHandlerTests.ASuggestionTheSessionRefuses_StartsNoPrice_AndStillCreatesTheDraft`, `IndicativePriceRules.TheSuggestedPrice_IsAskedOnlyWhenASessionIsCreated` |
| FIN-20 | The public catalog shows the indicative price on the training's page (including VAT first, then excluding VAT); the sessions offered show their own price (ENR-22). | Implemented | ADR 0125, ADR 0128, #177, #180 | `CatalogTrainingTests.Renders_TheSuggestedPrice_VatIncludedFirst_OrNoLineAtAll` |
| FIN-21 | The Catalog holds no price a participant pays: what an enrollment costs is read on the session and nowhere else. | Implemented | ADR 0124 | `PriceRules.TheSeatPrice_LivesOnTheSession_AndNowhereInTheCatalog` |

The session's price does not follow the training's indicative price, and the price does not change after the first enrollment: ADR 0124 and ADR 0125 rejected both options.

### 10. Rescheduling an occurrence

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| RES-01 | A reschedule moves one occurrence; the others stay as they are. | Implemented | #173 | `TrainingSessionRescheduleTests.APlannedReschedule_FortyEightHoursAheadToTheMinute_MovesTheOccurrenceAndKeepsTheTrace` |
| RES-02 | A `Planned` reschedule is recorded at least 48 hours before the occurrence was due to start (`TrainingSession.RescheduleNoticeTooShort`). | Implemented | #173 | `TrainingSessionRescheduleTests.APlannedReschedule_LessThanFortyEightHoursAhead_IsRefused`, `TrainingSessionRescheduleTests.APlannedReschedule_FortyEightHoursAheadToTheMinute_MovesTheOccurrenceAndKeepsTheTrace` |
| RES-03 | An `Unforeseen` reschedule owes no notice. | Implemented | #173 | `TrainingSessionRescheduleTests.AnUnforeseenReschedule_TheMorningOfTheOccurrence_OwesNoNotice` |
| RES-04 | No reschedule is accepted once the occurrence was due to end (`TrainingSession.OccurrenceAlreadyOver`). | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_OnceTheOccurrenceWasDueToEnd_IsRefusedWhateverItsReason`, `TrainingSessionRescheduleTests.AnUnforeseenReschedule_WhileTheOccurrenceIsUnderWay_IsStillAccepted` |
| RES-05 | The new schedule starts in the future. | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_ANewScheduleThatIsNotInTheFuture_IsRefused` |
| RES-06 | The occurrence keeps its duration (`TrainingSession.RescheduleChangesDuration`). | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_ANewScheduleOfAnotherDuration_IsRefused` |
| RES-07 | The new slot overlaps no other occurrence of the session and no other commitment of the trainer. | Implemented | ADR 0117, #173 | `TrainingSessionRescheduleTests.AReschedule_ANewScheduleOverlappingAnotherOccurrence_IsRefused`, `TrainingSessionPlanningDomainServiceTests.RescheduleOccurrence_RefusedByTheCalendar_LeavesNoTraceAndTheOccurrenceWhereItWas` |
| RES-08 | The history keeps the previous schedule, the new schedule, the reason, who recorded it, when, and an optional note. | Implemented | #173 | `TrainingSessionRescheduleTests.TwoReschedules_AreKeptOldestFirst`, `TrainingSessionRepositoryTests.ARescheduledOccurrence_ComesBackWithItsHistory` |
| RES-09 | The reschedule note is confidential; the reason is a closed set and stores no health data. | Implemented | ADR 0132, #173 | `IntegrationEventRules.NoFact_CarriesAConfidentialNote`, `RescheduleNoteTests.Create_BlankOrTooLong_IsRefused` |
| RES-10 | A session and its trainer's calendar are changed together only through `TrainingSessionPlanningDomainService`. | Implemented | ADR 0117 | `SessionAndCalendarRules.TheTrainersCalendar_ChangesOnlyThroughThePlanningService`, `SessionAndCalendarRules.EveryChangeThePlanningServiceMakes_IsMadeByNothingElse`, `TrainingSessionPlanningDomainServiceTests.RescheduleOccurrence_Accepted_MovesTheTrainersCommitmentWithTheOccurrence` |
| RES-11 | Only an occurrence of a published session is rescheduled, and the history records the account that recorded the reschedule. | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_ADraftOrAnUnknownOccurrence_IsRefused`, `TrainingSessionApplicationServiceTests.RescheduleOccurrence_MovesIt_AndKeepsTheTrace` |
| RES-12 | An ordinary move, which leaves no trace, is possible only while nobody has enrolled (`TrainingSession.ScheduleFrozen`); it applies to the version the trainer read. | Implemented | #173 | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheSchedule`, `TrainingOccurrenceChangeCommandHandlerTests.ChangeOccurrenceSchedule_MovesItOnTheVersionRead`, `TrainingSessionTest.AnOccurrence_IsMovedThenRemoved_OnTheVersionRead` |
| RES-13 | An occurrence can be removed only while nobody has enrolled, and never the last occurrence of a published session; its hours go back to the trainer's calendar. | Implemented | #173 | `TrainingSessionApplicationServiceTests.RemoveOccurrence_FreesItsHours_ButNotTheLastOfAPublishedSession`, `TrainingOccurrenceChangeCommandHandlerTests.RemoveOccurrence_OfADraft_FreesItsHours` |
| RES-14 | The trainer reads the reschedule history of each occurrence, note included. | Implemented | #173, #189 | `TrainingSessionProjectionTests.ARescheduledOccurrence_ReadsItsHistory`, `TrainingSessionTest.APublishedOccurrence_IsRescheduled_AndReadsItsHistory` |
| RES-15 | A reason other than `Planned` or `Unforeseen` is refused (`TrainingSession.UnknownRescheduleReason`); an occurrence that does not belong to the session is "not found". | Implemented | #173 | `TrainingSessionApplicationServiceTests.RescheduleOccurrence_AnUnknownReasonAndABlankNote_ReportsBoth`, `TrainingSessionRescheduleTests.RescheduleReason_IsReadByItsExactName`, `TrainingSessionRescheduleTests.AReschedule_ADraftOrAnUnknownOccurrence_IsRefused` |
| RES-16 | A reschedule may not place an occurrence before its session's enrollment closes: enrollment always closes no later than the first occurrence starts (`TrainingSession.EnrollmentClosesAfterFirstOccurrence`). | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_ANewScheduleBeforeEnrollmentCloses_IsRefused` |
| RES-17 | A reschedule to the schedule the occurrence already has is refused and leaves no trace in its history (`TrainingSession.RescheduleMovesNothing`). | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_ToTheScheduleTheOccurrenceAlreadyHas_IsRefusedAndLeavesNoTrace` |

### 11. Minimum of participants and settlement

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| MIN-01 | A session needs a `MinimumParticipants` to be published (`TrainingSession.NoMinimumParticipants`). | Implemented | ADR 0121 | `TrainingSessionPublicationTests.Publish_ADraftWithoutAMinimumOfParticipants_IsRefused` |
| MIN-02 | The minimum is at least 1 and never exceeds the session's total capacity (`TrainingSession.MinimumAboveCapacity`). | Implemented | ADR 0121 | `CountTests.MinimumParticipants_ZeroOrFewer_IsRefused`, `TrainingSessionDraftTests.ChangeMinimumParticipants_MoreThanTheSessionSeats_IsRefused`, `TrainingSessionDraftTests.ChangeDelivery_FewerSeatsThanTheMinimum_IsRefused` |
| MIN-03 | The minimum is checked when the `EnrollmentPeriod` closes, not 48 hours before the first occurrence starts. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_WhileTheEnrollmentIsOpen_LeavesTheSessionAsItIs`, `EnrollmentSettlementTests.NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled` |
| MIN-04 | The minimum is checked once. | Implemented | ADR 0121 | `EnrollmentSettlementTests.NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled` |
| MIN-05 | If fewer participants than the minimum have enrolled, the published session is canceled automatically, even though some people enrolled. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_BelowTheMinimumOnceClosed_CancelsTheSessionAndFreesTheCalendar`, `TrainingSessionTest.ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled` |
| MIN-06 | If the number of participants reaches or exceeds the minimum, the session is confirmed: its `Status` stays published and `EnrollmentSettled` becomes true. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_AtTheMinimumOnceClosed_ConfirmsTheSession` |
| MIN-07 | A seat given back after the close triggers no new check and does not reopen the verdict. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.AConfirmedSession_IsNotCanceled_WhenAParticipantLeavesAfterTheClose` |
| MIN-08 | A session `KeptForItsParticipants` is held to the same minimum. | Implemented | ADR 0118, ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionKeptForItsParticipants_HoldsItToTheSameMinimum` |
| MIN-09 | If every occurrence is already over when the worker gets to the session, it is marked settled and not canceled after the fact (a particular case of MIN-12). | Implemented | ADR 0123 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionAlreadyOver_SettlesItWithoutCanceling` |
| MIN-10 | The settlement runs in a periodic worker; by default it polls every minute and settles batches of 50. | Implemented | ADR 0121 | `EnrollmentSettlementTests.ABatch_SettlesNoMoreThanItIsAskedTo` |
| MIN-11 | The automatic cancellation below the minimum tells its confirmed participants and its trainer (section 13). The refunds it entails are left to a later workflow and are not built (OPEN-13). | Implemented | ADR 0132, #190 | `TrainingSessionEventTests.SettleEnrollment_BelowTheMinimum_IsAnnouncedWithTheSystemsCause`, `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount` |
| MIN-12 | A session whose first occurrence has started is never canceled for its minimum: it is settled, stays published and keeps its hours. Only an interruption of the worker can lead to this case. | Implemented | ADR 0123, #175 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionUnderWayBelowItsMinimum_SettlesItWithoutCanceling`, `EnrollmentSettlementRules.NoSessionUnderWay_IsCanceledForItsMinimum` |
| MIN-13 | The trainer reads the verdict (`EnrollmentSettled`); a cancellation below the minimum carries the cause `BelowMinimum`. | Implemented | #171, #172 | `TrainingSessionProjectionTests.ASessionSettledAtItsMinimum_ReadsItsSeatsAndItsVerdict`, `TrainingSessionCancellationTests.AMinimumNotReached_RecordsItsCause` |

The minimum is never checked 48 hours before the first occurrence, and the system never asks the training's owner to decide whether a session below its minimum goes ahead. Neither may come back into the code, the tests or the documentation without a new formal decision.

### 12. Attendance

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ATT-01 | Attendance is recorded for each participant and each occurrence. | Decided | — | — |
| ATT-02 | The proposed states are Not recorded, Present, Late and Absent, to be confirmed during design. | Decided | — | — |
| ATT-03 | Late counts as present. | Decided | — | — |
| ATT-04 | The responsible trainer can record and correct attendance. Exactly who else may do so is OPEN-07. | Decided | — | — |
| ATT-05 | A correction keeps the previous value, the new value, its author and when it was made. Which corrections are allowed, and until when, is OPEN-08. | Decided | — | — |
| ATT-06 | An absence frees no capacity and triggers no automatic refund. | Decided | — | — |
| ATT-07 | A session becomes completed only on business proof that its occurrences were delivered; that proof is still to be defined. | Open (OPEN-12) | — | — |

### 13. Notices to participants and the trainer

Scheduling publishes its facts from an outbox of its own (ADR 0132): `TrainingSessionCanceledIntegrationEvent` for every cancellation and `TrainingOccurrenceRescheduledIntegrationEvent` for a moved day. Notices by email follow from them, to the participants and, for a cancellation the system decided, to the trainer.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NOT-01 | Every cancellation of a session produces a notice to each of its confirmed participants, in their language (English, French or Russian; the default language when they declared none), with Brussels times. Every cancellation goes through `TrainingSession.Cancel`: by the trainer, below the minimum at the close, training withdrawn, trainer withdrawn. A session with no confirmed participant produces no notice to participants. | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellation_IsWrittenToEveryParticipant_InTheirOwnLanguage`, `SessionNoticeConsumerTests.ACancellation_NobodyJoined_WritesToNobody`, `LocalizationRules.EveryNotice_ReadsItsLanguageWhereItReadsItsAddress` |
| NOT-02 | The notice follows the decided text (OPEN-20): a subject with the title and the date ("Session of “{title}” on {date} canceled"), a greeting, an opening sentence, one sentence per cause, "Other sessions of this training may be available: {link}", linking to the training's public page, or to the catalog when the training is withdrawn or gone (NOT-18), an apology and a signature. For `Other`: "This cancellation is due to circumstances beyond our control."; `InsufficientDemand` and `BelowMinimum` share one sentence. Known gaps: NOT-10 (what is left out) and NOT-13 (form). | Implemented | ADR 0132, ADR 0137, #193 | `NotificationComposerTests.SessionCanceled_FollowsTheDecidedText`, `NotificationComposerTests.EveryCancellationCause_HasItsDecidedSentence` |
| NOT-03 | No notice ever contains the trainer's note, of a cancellation or of a reschedule: the facts published carry the cause or the reason, never the note. | Implemented | ADR 0132, #190 | `IntegrationEventRules.NoFact_CarriesAConfidentialNote`, `SchedulingFactTranslationTests.ACancellation_IsPublishedWithItsCauseAndWhoDecidedIt` |
| NOT-04 | No notice ever reveals a sanction: `TrainerWithdrawn` reads "The trainer is no longer able to deliver this session." The trainer's notice (NOT-06) uses the same sentences per cause. | Implemented | ADR 0132, #193 | `NotificationComposerTests.EveryCancellationCause_HasItsDecidedSentence`, `NotificationComposerTests.SessionCanceledForItsTrainer_SaysThePlatformDecidedIt` |
| NOT-05 | A rescheduled day (`RescheduleOccurrence`) produces a notice to each confirmed participant: the previous and the new schedule (date, start and end times, Brussels time); the reason in one sentence, "The trainer planned this change." (`Planned`) or "Something unforeseen forced this change." (`Unforeseen`); then "Your enrollment is unchanged." An ordinary move, possible only while nobody has enrolled (RES-12), publishes no fact. | Implemented | ADR 0132, #190 | `NotificationComposerTests.OccurrenceRescheduled_WritesBothSchedulesAndTheReason`, `SessionNoticeConsumerTests.AMovedDay_IsWrittenToEveryParticipant_WithBothSchedules`, `TrainingSessionEventTests.RescheduleOccurrence_IsAnnouncedWithBothSchedulesAndItsReason` |
| NOT-06 | The trainer is told of a cancellation only when the system decided it (`BelowMinimum`, `TrainingWithdrawn`, `TrainerWithdrawn`), never of one they decided themselves. The notice goes to their account's address (`ITrainerAccountQuery`): it says that the platform canceled the session and why, and that the days are free again in their calendar. A trainer with no account left is not told, and the absence is logged: a suspended trainer receives the notice, a deleted trainer does not, since their Catalog row no longer exists. | Implemented | ADR 0118, ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount`, `SessionNoticeConsumerTests.ACancellationTheTrainerDecided_IsNotWrittenBackToThem`, `SessionNoticeConsumerTests.ATrainerWithNoAccountLeft_IsNotWrittenTo` |
| NOT-07 | Delivery is at least once: a send that fails halfway runs the whole consumer again, and the people already told may receive the notice a second time. The delivery ledger is kept per consumer, not per recipient. This behavior is accepted. | Implemented | ADR 0034, ADR 0132 | `OutboxTest.AFailingNeighbor_DoesNotReplayADeliveredConsumer` |
| NOT-08 | Recipients are read when the notice is sent, never carried by the fact: the participants are the session's confirmed enrollments at that moment, with the address, name and language of their account (`IParticipantAccountQuery`); the trainer is read through `ITrainerAccountQuery`. An account with no address is not told. | Implemented | ADR 0132, #190 | `ParticipantAccountQueryTests.TheAccountsHoldingASeat_AnswerWithTheirAddressNameAndLanguage`, `ParticipantAccountQueryTests.AWithdrawnSeat_AnotherSessionAndAnAccountWithNoAddress_AreLeftOut`, `IntegrationEventRules.NoIntegrationEventConsumer_ReadsThroughARepository` |
| NOT-09 | The training's title is read when the notice is sent. If the training is gone, the notice is sent anyway, without a title ("your session" to a participant, "One of your sessions" to the trainer), rather than failing. | Implemented | ADR 0132, #190, #193 | `SessionNoticeConsumerTests.ACancellation_OfAVanishedTraining_IsWrittenWithoutATitle`, `NotificationComposerTests.SessionCanceled_WithoutATitle_SaysYourSessionRatherThanATitle` |
| NOT-10 | Parts of the decided text are left out of the cancellation notice on purpose, because the product does not do them yet: the refund sentence (no payment exists, FIN-11); "({venue} / online)" (the fact does not carry the delivery mode). Each comes back into the notice when the product does it, as "Your enrollment is canceled automatically: there is nothing you need to do." did with ENR-21, and the link to the training with NOT-18. | Known gap | ADR 0132, ADR 0135, #193 | `NotificationComposerTests.SessionCanceled_SaysTheEnrollmentIsCanceled_AndPromisesNoRefund` |
| NOT-11 | A notice is sent only once the decision is committed: never for a cancellation or a reschedule undone by a rollback. Scheduling stages its facts in an outbox of its own, the `OutboxMessage` table of the `scheduling` schema. | Implemented | ADR 0132 | `SchedulingOutboxTests.AFactStagedThroughSchedulingsUnitOfWork_IsWrittenToItsSchema_AndClaimedFromIt`, `BoundedContextPersistenceRules.EveryBoundedContext_MapsAnOutboxOfItsOwn` |
| NOT-12 | No notice is sent for a change of delivery or of `RemoteAccess`, or for an unpublication. Which `RemoteAccess` changes deserve one is OPEN-09. | Observed | — | — |
| NOT-13 | The notice differs in form from the decided text, beyond what NOT-10 leaves out: the greeting names the participant by first **and** last name, or by their email address when the account states no name (`ParticipantAccountDto.Addressee`), rather than by first name alone; and the opening sentence adds the start time of the first day ("at {time}, Brussels time"). To be accepted or corrected. | Known gap | #190, #193 | `NotificationComposerTests.SessionCanceled_FollowsTheDecidedText` |
| NOT-14 | The trainer's notice says that the participants are told only when there were some (`hadParticipants`); otherwise it says that nobody had enrolled. Either way, it says that the days are free again in the trainer's calendar. | Implemented | ADR 0132, #193 | `NotificationComposerTests.SessionCanceledForItsTrainer_SaysThePlatformDecidedIt`, `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount` |
| NOT-15 | A member's enrollment is told to the session's trainer, in the trainer's language: the participant's name (their address when the account states none), the session, and how many seats of that kind are now taken out of how many. One email per enrollment. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AnEnrollment_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats`, `NotificationComposerTests.ParticipantEnrolledForTheTrainer_NamesTheParticipantAndTheSeats` |
| NOT-16 | A participant's own withdrawal is told to the trainer the same way; a seat given back because the account was erased is told to nobody. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AWithdrawal_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats`, `EnrollmentRules.AnErasedAccountsSeat_IsAnnouncedToNobody` |
| NOT-17 | The member is sent a confirmation in their language: of their seat, how to get in from it (DEL-14), and how to withdraw until the session begins when they enroll, and that their seat is given back when they withdraw. A member is not told how full the session is. An account gone by the time the notice is sent is not written to. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AnEnrollment_IsConfirmedToItsMember`, `NotificationComposerTests.EnrollmentConfirmed_SaysTheSeatAndHowToWithdraw`, `NotificationComposerTests.WithdrawalConfirmed_WithoutATitle_SaysTheSession` |
| NOT-18 | The participants' cancellation notice links to the training's public page, `/catalog/{trainingId}`, on the site's one public address; when the training is withdrawn, or the catalog no longer holds it, it links to the catalog instead and says other trainings may be waiting there. | Implemented | ADR 0137 | `NotificationComposerTests.SessionCanceled_LinksToTheTrainingsPage`, `NotificationComposerTests.SessionCanceled_OfATrainingNoLongerOffered_LinksToTheCatalog` |

## Acceptance scenarios

Each scenario is written as the business would check it. Its status says whether master realizes it.

### 1. Identity and responsibility

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-01 | **Given** an authenticated account linked to a trainer, **when** Scheduling creates a session, **then** the session's owner is the Catalog's `TrainerId`, not the account's `UserId`. | Implemented | ADR 0120 | `TrainingSessionApplicationServiceTests.Create_ForOnesOwnTraining_StoresADraftOfThatTrainer`, `CreateTrainingSessionCommandHandlerTests.ForOnesOwnTraining_StoresADraftOfThatTrainer` |
| AC-USR-02 | **Given** a training that belongs to another trainer, **when** a trainer tries to create a session of it, **then** the request is refused with the code `NotFound`, exactly as for a training that does not exist, so the training's existence is not revealed. | Implemented | ADR 0120, ADR 0122 | `TrainingSessionApplicationServiceTests.Create_ForSomebodyElsesTraining_IsNotFound`, `CreateTrainingSessionCommandHandlerTests.ForSomebodyElsesTraining_IsNotFound_AndStoresNothing`, `TrainingSessionTest.ASession_ForSomebodyElsesTraining_OrForNone_IsRefused` |
| AC-USR-03 | **Given** a session its trainer is responsible for, **when** that trainer becomes unavailable, **then** the system does not hand the session to another trainer; the session is rescheduled or canceled, depending on what happened. | Decided | — | — |

### 2. Creation, occurrences and calendar

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-01 | **Given** a training that belongs to the current trainer, **when** the trainer creates a session, **then** it is created as a draft that carries the training's and the trainer's identifiers. | Implemented | ADR 0120 | `TrainingSessionDraftTests.CreateDraft_ATrainingAndATrainer_StartsEmpty`, `TrainingSessionApplicationServiceTests.Create_ForOnesOwnTraining_StoresADraftOfThatTrainer`, `TrainingSessionTest.ASession_IsCreatedAsADraft_AndReadBackWithItsOccurrencesInOrder` |
| AC-SES-02 | **Given** two occurrences of the same session that overlap, **when** the second one is planned, **then** it is refused with `TrainingSession.OccurrencesOverlap` and the session is left unchanged. | Implemented | — | `TrainingSessionDraftTests.ScheduleOccurrence_ASlotOverlappingAnotherOccurrence_IsRefused`, `TrainingSessionApplicationServiceTests.PlanOccurrence_OverlappingAnotherOfTheSameSession_IsRefusedByTheSession` |
| AC-SES-03 | **Given** two sessions of the same trainer, **when** a new occurrence overlaps a commitment already in the trainer's calendar, **then** the planning is refused with `TrainerCalendar.Overlap`, the session is not changed and no active commitment of the calendar is modified. Commitments that have already ended may be dropped in memory; nothing is committed. | Implemented | ADR 0117 | `TrainingSessionPlanningDomainServiceTests.ScheduleOccurrence_RefusedByTheCalendar_LeavesTheSessionAsItWas`, `TrainerCalendarTests.PlanningAnOccurrence_ASlotOverlappingAnOccurrenceOfAnotherSession_IsRefused`, `TrainingSessionTest.AnOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsAConflict` |
| AC-SES-04 | **Given** a draft that already holds an occurrence, **when** another session of the same trainer reserves the same slot, **then** the calendar refuses the second reservation: a draft already holds its trainer's hours. | Implemented | ADR 0117 | `TrainingSessionApplicationServiceTests.PlanOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing`, `PlanTrainingOccurrenceCommandHandlerTests.WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing` |
| AC-SES-05 | **Given** a session and its trainer's calendar, **when** a coordinated change is refused by the calendar, **then** the session does not keep a changed occurrence without the matching commitment. | Implemented | ADR 0117 | `TrainingSessionPlanningDomainServiceTests.ChangeOccurrenceSchedule_RefusedByTheCalendar_LeavesTheOccurrenceWhereItWas`, `TrainingSessionPlanningDomainServiceTests.RescheduleOccurrence_RefusedByTheCalendar_LeavesNoTraceAndTheOccurrenceWhereItWas`, `SessionAndCalendarRules.TheTrainersCalendar_ChangesOnlyThroughThePlanningService` |

### 3. Publication and freeze

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-PUB-01 | **Given** a draft with a future occurrence, a valid delivery, a valid enrollment period, a minimum number of participants, a price and a training on offer, **when** it is published, **then** its status becomes Published. | Implemented | ADR 0119 | `TrainingSessionPublicationTests.Publish_ACompleteDraft_PublishesTheSession`, `TrainingSessionApplicationServiceTests.Publish_AReadyDraft_PublishesIt`, `TrainingSessionTest.AReadySession_IsPublished_ThenTakenBackToADraft` |
| AC-PUB-02 | **Given** a draft without a minimum number of participants, **when** it is published, **then** publication is refused with `TrainingSession.NoMinimumParticipants`. | Implemented | — | `TrainingSessionPublicationTests.Publish_ADraftWithoutAMinimumOfParticipants_IsRefused` |
| AC-PUB-03 | **Given** a draft that is otherwise complete but whose training is not published, or whose trainer is suspended, **when** it is published, **then** it is refused with `TrainingSession.TrainingNotOnOffer`. | Implemented | ADR 0119 | `TrainingSessionPublicationTests.Publish_ACompleteDraftOfATrainingNotOnOffer_IsRefused`, `TrainingSessionApplicationServiceTests.Publish_WhenTheTrainingIsNotOnOffer_IsRefusedAndWritesNothing`, `TrainingSessionTest.ASession_WhoseTrainingIsNotOnOffer_IsRefused` |
| AC-PUB-04 | **Given** a published session nobody has enrolled in yet, **when** a first member enrolls, **then** `EnrollmentHasBegun` becomes true, and stays true even if that member withdraws later. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_AFreeSeatDuringEnrollment_TakesItAndMarksThatEnrollmentHasBegun`, `TrainingSessionSeatTests.ReleaseSeat_ATakenSeat_FreesItAndLeavesTheScheduleFrozen` |
| AC-PUB-05 | **Given** a session in which a seat has already been taken, **when** the trainer changes its enrollment period, **then** the change is refused with `TrainingSession.EnrollmentPeriodFrozen`. | Implemented | — | `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheEnrollmentPeriodAndTheMinimum` |
| AC-PUB-06 | **Given** a published session in which no seat is currently taken, that is not kept for its participants and is not over, **when** the trainer unpublishes it, **then** it goes back to Draft and keeps its calendar commitments. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_APublishedSessionNobodyEnrolledIn_TakesItBackToADraftThatKeepsItsSlot`, `TrainingSessionApplicationServiceTests.Unpublish_APublishedSession_TakesItBackToADraftThatKeepsItsSlot`, `TrainingSessionPublicationTests.Unpublish_ASessionKeptForItsParticipants_IsRefused` |
| AC-PUB-07 | **Given** a published session whose only taken seat has been released, **when** the trainer unpublishes it, **then** it goes back to Draft, and its occurrences, enrollment period, minimum, delivery mode and place stay frozen. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_OnceTheLastParticipantLeft_KeepsTheScheduleFrozen` |
| AC-PUB-08 | **Given** a published session in which at least one seat is taken, **when** the trainer unpublishes it, **then** it is refused with `TrainingSession.HasParticipants`. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_ASessionSomebodyIsEnrolledIn_IsRefused` |
| AC-PUB-09 | **Given** a complete draft whose enrollment period closed the day before, **when** it is published, **then** publication is refused with `TrainingSession.EnrollmentAlreadyClosed` and the session stays a draft. | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatHasAlreadyClosed_IsRefused`, `TrainingSessionTest.ASessionWhoseEnrollmentHasAlreadyClosed_IsNotPublished` |
| AC-PUB-10 | **Given** a complete draft whose enrollment period opened a week ago and closes later, **when** it is published, **then** it is published and a seat can be taken at once. | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatOpenedInThePast_OpensEnrollmentAtOnce` |
| AC-PUB-11 | **Given** a published session, **when** the trainer moves the close of its enrollment period to an instant already past, **then** the change is refused with `TrainingSession.EnrollmentAlreadyClosed` and the period does not change. | Implemented | #170 | `TrainingSessionPublicationTests.ChangeEnrollmentPeriod_APeriodThatHasAlreadyClosed_IsRefusedOnlyOnceTheSessionIsPublished`, `TrainingSessionApplicationServiceTests.ChangeEnrollmentPeriod_OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing`, `ChangeTrainingSessionEnrollmentPeriodCommandHandlerTests.OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing` |

### 4. Cancellation, discarding and access

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAN-01 | **Given** a published session, **when** its trainer cancels it for `TrainerUnavailable` with a note, **then** it becomes Canceled, its hours are freed, and reading it shows the cause, the instant, that the system did not decide it, and the note. | Implemented | #172 | `TrainingSessionCancellationTests.Cancel_ByTheTrainer_KeepsWhyWhenAndWho`, `TrainingSessionApplicationServiceTests.Cancel_APublishedSession_RecordsWhy_AndGivesItsHoursBack`, `TrainingSessionTest.APublishedSession_IsCanceledForACause_AndReadsWhy` |
| AC-CAN-02 | **Given** a published session, **when** its trainer cancels it for `BelowMinimum`, **then** the cancellation is refused with `TrainingSession.UnknownCancellationCause`: only the system records that cause. | Implemented | #172 | `TrainingSessionCancellationTests.ChosenByTheTrainer_ASystemCauseOrAnUnknownOne_IsRefused`, `CancelAndDiscardTrainingSessionCommandHandlerTests.Cancel_ForACauseOnlyTheSystemRecords_IsRefused`, `TrainingSessionTest.APublishedSession_IsCanceledForACause_AndReadsWhy` |
| AC-CAN-03 | **Given** a session already canceled, **when** its trainer cancels it again, **then** the request is refused as a conflict (409). | Implemented | #172 | `CancelAndDiscardTrainingSessionCommandHandlerTests.Cancel_KeepsTheCause_FreesTheCalendar_AndIsRefusedTwice`, `TrainingSessionTest.APublishedSession_IsCanceledForACause_AndReadsWhy` |
| AC-CAN-04 | **Given** a draft, **when** its trainer discards it, **then** it disappears and its hours are freed; a published session cannot be discarded (409, `TrainingSession.NotDraft`). | Implemented | #172 | `TrainingSessionApplicationServiceTests.Discard_ADraft_DeletesIt_AndGivesItsHoursBack`, `TrainingSessionApplicationServiceTests.Discard_APublishedSession_IsRefused_AndSomebodyElsesIsNotFound`, `TrainingSessionTest.ADraft_IsDiscarded_AndAPublishedSessionIsNot` |
| AC-ACC-01 | **Given** another trainer's session whose identifier is known, **when** a trainer reads it, plans in it, describes, publishes, unpublishes, cancels or discards it, or moves, removes or reschedules one of its occurrences, **then** every request answers not found (404), even with the owner's current version, and the session does not change. | Implemented | ADR 0122, #174 | `TrainingSessionTest.SomebodyElsesSession_IsNotFound_WhateverIsAskedOfIt`, `SessionOwnershipRules.NoUseCase_LoadsASessionPastTheOwnershipGuard` |

### 5. Delivery and capacity

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-DEL-01 | **Given** the Hybrid mode, **when** the configuration lacks the place, the onsite capacity, the remote room or the remote capacity, **then** the configuration is refused. | Implemented | — | `DeliveryConfigurationTests.Create_APartTheModeNeedsAndDoesNotGet_IsRefusedOncePerMissingPart` |
| AC-DEL-02 | **Given** the Hybrid mode, **when** every onsite seat is taken but a remote seat is still free, **then** a remote enrollment takes that seat and is not refused as though the session were full. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_AFullCompartment_IsRefusedWhileTheOtherOneStillSeats` |
| AC-DEL-03 | **Given** a session whose onsite or remote occupancy is above a proposed capacity, **when** the trainer lowers that capacity, **then** the change is refused with `TrainingSession.CapacityBelowOccupancy`. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken` |

### 6. Enrollment and finance

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-01 | **Given** a member whose address is verified and a published session whose enrollment is open, **when** the member enrolls for an `Onsite` seat, **then** a `Confirmed` enrollment is created for the whole session (not for one occurrence), at the session's present price, and the onsite occupancy grows by one seat. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AVerifiedMember_TakesASeatAtThePresentPrice`, `EnrollmentApplicationServiceTests.Enroll_InAPublishedSession_ConfirmsAndTakesTheSeat` |
| AC-ENR-02 | **Given** a session whose enrollment has not opened yet or has already closed, **when** a member tries to enroll, **then** the enrollment is refused and no seat is taken. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt` |
| AC-ENR-03 | **Given** a compartment at full capacity, **when** a member asks for a seat in it, **then** the enrollment is refused and the count does not go past the capacity. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheLastSeat_GoesToOneMember`, `TrainingSessionSeatTests.ReserveSeat_AFullCompartment_IsRefusedWhileTheOtherOneStillSeats` |
| AC-ENR-04 | **Given** a participant enrolled in a session whose first occurrence has not started, **when** they withdraw, **then** their seat is freed, their enrollment becomes `Withdrawn` with the instant of the withdrawal and stays readable in "My enrollments"; no refund is granted in the initial scope. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_BeforeTheSessionBegins_GivesTheSeatBack`, `EnrollmentHandlerTests.Withdraw_GivesTheSeatBack_AndTheListKeepsIt` |
| AC-ENR-05 | **Given** a participant enrolled onsite in a Hybrid session, **when** they ask to move to a remote seat before the first occurrence and a remote seat is free, **then** the change is accepted and both compartments' counts are adjusted without exceeding either capacity (ENR-13). | Decided | ADR 0127 | — |
| AC-ENR-06 | **Given** a member who already holds a confirmed enrollment in a session, **when** they try to enroll a second time, including through two simultaneous requests, **then** the second enrollment is refused with `Enrollment.AlreadyEnrolled` and only one seat is taken. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AMemberAlreadyHoldingASeat_IsRefused`, `EnrollmentApplicationServiceTests.Enroll_LosingTheRaceToTheIndex_AnswersAlreadyEnrolled`, `EnrollmentRepositoryTests.ASecondSeatForTheSameMember_IsRefusedByTheDatabase` |
| AC-ENR-07 | **Given** a session whose first occurrence has started, **when** a participant tries to withdraw, **then** the withdrawal is refused with `Enrollment.SessionStarted` and their seat stays taken. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_OnceTheSessionHasBegun_IsRefused`, `EnrollmentApplicationServiceTests.Withdraw_OnceTheSessionHasBegun_IsRefused` |
| AC-ENR-08 | **Given** a member who withdrew from a session whose enrollment is still open, **when** they enroll in it again, **then** a **new** `Confirmed` enrollment is created, with its own identifier and its own agreed price; the earlier one stays `Withdrawn` and is kept. | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_AfterWithdrawing_StartsANewEnrollment`, `EnrollmentRepositoryTests.TheNamedQuestions_TellAHeldSeatFromAWithdrawnOne` |
| AC-ENR-09 | **Given** an enrollment already withdrawn, **when** the participant asks to withdraw again, **then** the request is refused with `Enrollment.NotActive` and no second seat is given back. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_TwiceOver_IsRefused_AndGivesNoSecondSeatBack`, `EnrollmentApplicationServiceTests.Withdraw_Twice_IsRefused` |
| AC-ENR-10 | **Given** a trainer and one of their published sessions, **when** they try to enroll in it as a member, **then** the enrollment is refused with `Enrollment.OwnSession`; another trainer's session accepts them. | Implemented | ADR 0126, ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheSessionsOwnTrainer_IsRefused`, `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| AC-ENR-11 | **Given** a member who has not proved their email address, **when** they try to enroll, **then** the enrollment is refused with `Enrollment.UnverifiedParticipant`. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AnUnverifiedMember_IsRefused`, `EnrollmentApplicationServiceTests.Enroll_WithAnUnverifiedAddress_IsRefused`, `EnrollmentHandlerTests.Enroll_WithAnUnverifiedAddress_IsRefused` |
| AC-ENR-12 | **Given** a draft, **when** a member tries to enroll in it, **then** the session is not found (404) and nothing is written. | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_InADraft_IsNotFound` |
| AC-ENR-13 | **Given** a session with one seat left, **when** two members enroll at the same time, **then** only one gets it; the other receives a conflict (409) and may read the session again. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheLastSeat_GoesToOneMember`, `EnrollmentHandlerTests.Enroll_LosingTheRaceForTheSeat_AnswersAConflict` |
| AC-ENR-14 | **Given** a member enrolled in a session that has not started and in a session under way, **when** their account is erased, **then** their seat in the session to come is given back and that enrollment becomes `Withdrawn`; the enrollment in the session under way is left as it is; a second delivery of the fact changes nothing more. | Implemented | ADR 0127, #179 | `EnrollmentErasureConsumerTests.AnErasedAccount_GivesBackTheSeatsOfSessionsToCome`, `EnrollmentErasureConsumerTests.AnErasedAccount_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft` |
| AC-ENR-15 | **Given** a canceled session that had participants, **when** one of them reads "My enrollments", **then** their enrollment is `Canceled`, the session reads as canceled with its cause, and no withdrawal is offered; **when** the session could not be read, **then** the enrollment still reads "Canceled with the session". | Implemented | ADR 0135 | `EnrollmentsTests.ACanceledSession_SaysWhy_AndOffersNoWithdrawal`, `EnrollmentsTests.AnEnrollmentCanceledWithItsSession_SaysSoEvenWithoutTheSession` |
| AC-ENR-16 | **Given** a training with an open published session, a draft and a session whose enrollment has closed, **when** a visitor who is not signed in reads its offered sessions, **then** they receive only the open session, with its occurrences, its mode, the place's name and city, its price and the seats left in each compartment, without the street, the access instructions or the remote room's address; a seat taken is one seat fewer left. | Implemented | ADR 0128, #180 | `OfferedSessionApplicationServiceTests.APublishedSession_IsOffered_WithTheSeatsLeft`, `OfferedSessionsTests.TheOffer_IsTheOpenPublishedSessions_ClosingSoonestFirst`, `SessionOfferRules.NoOpenSessionContract_CarriesWhatOnlyAParticipantReads` |
| AC-ENR-17 | **Given** a member enrolled in a session, **when** they read "My enrollments", **then** each enrollment shows the training and its present title, the days, the seat, the agreed price and the session's status; another member's enrollment is not found. | Implemented | ADR 0128, #180 | `EnrollmentApplicationServiceTests.MyEnrollments_ReadTheSessionAndItsTrainingsTitle`, `EnrollmentApplicationServiceTests.SomebodyElsesEnrollment_IsNotFound` |
| AC-ENR-18 | **Given** a session with confirmed participants and one withdrawn participant, **when** its trainer reads its participants, **then** they receive a page of the confirmed participants alone, each named by their account's present name; another trainer receives not found. | Implemented | ADR 0127, #179, #189 | `EnrollmentApplicationServiceTests.Roster_ListsWhoHoldsASeat_ByName`, `EnrollmentApplicationServiceTests.Roster_OfSomebodyElsesSession_IsNotFound`, `EnrollmentHandlerTests.Roster_NamesWhoHoldsASeat_AndOnlyForTheSessionsTrainer` |
| AC-FIN-01 | **Given** a session in which a member has enrolled, **when** the trainer tries to change the price, **then** the change is refused with `TrainingSession.PriceFrozen`, and the price agreed in the enrollment stays the same. | Implemented | ADR 0124, #176, #179 | `TrainingSessionPriceTests.ChangePrice_ChangesUntilTheFirstEnrollment_ThenIsFrozen`, `EnrollmentDomainServiceTests.TheAgreedPrice_IsFrozenInTheEnrollment` |
| AC-FIN-02 | **Given** a session of which some occurrences were delivered and others were not, **when** a refund is computed, **then** the amount is computed from the agreed price and the share not delivered. How the amount is split between occurrences is undecided (OPEN-04, OPEN-12). | Open (OPEN-04) | — | — |
| AC-FIN-03 | **Given** a published session with a price excluding VAT and a VAT rate, **when** a member enrolls, **then** the enrollment keeps that price (`AgreedPrice`), which no longer depends on the session. | Implemented | ADR 0124, ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AVerifiedMember_TakesASeatAtThePresentPrice`, `EnrollmentDomainServiceTests.TheAgreedPrice_IsFrozenInTheEnrollment` |
| AC-FIN-04 | **Given** a draft that is otherwise complete but has no price, **when** it is published, **then** publication is refused with `TrainingSession.NoPrice`. | Implemented | ADR 0124, #176 | `TrainingSessionPriceTests.Publish_ADraftWithoutAPrice_IsRefused` |
| AC-FIN-05 | **Given** a training that suggests a price, **when** its trainer creates a session, **then** the draft starts from that price; if the training suggests nothing, or a price the rules of `Price` refuse, the draft is created without a price; a later change of the suggestion does not change the session's price. | Implemented | ADR 0125, #177 | `TrainingSessionApplicationServiceTests.Create_ForATrainingThatSuggestsAPrice_StartsFromIt`, `TrainingSessionApplicationServiceTests.Create_ForATrainingThatSuggestsNoPrice_StartsWithout`, `IndicativePriceRules.TheSuggestedPrice_IsAskedOnlyWhenASessionIsCreated` |

### 7. Rescheduling

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-RES-01 | **Given** an occurrence, **when** a `Planned` reschedule is recorded less than 48 hours before its present start, **then** it is refused with `TrainingSession.RescheduleNoticeTooShort`. | Implemented | #173 | `TrainingSessionRescheduleTests.APlannedReschedule_LessThanFortyEightHoursAhead_IsRefused` |
| AC-RES-02 | **Given** an occurrence that is not over yet, **when** an `Unforeseen` reschedule is recorded with less than 48 hours' notice, **then** the short notice does not make it fail. | Implemented | #173 | `TrainingSessionRescheduleTests.AnUnforeseenReschedule_TheMorningOfTheOccurrence_OwesNoNotice` |
| AC-RES-03 | **Given** an occurrence, **when** the proposed new schedule changes its duration, **then** the reschedule is refused with `TrainingSession.RescheduleChangesDuration`. | Implemented | #173 | `TrainingSessionRescheduleTests.AReschedule_ANewScheduleOfAnotherDuration_IsRefused` |
| AC-RES-04 | **Given** an accepted reschedule, **when** the occurrence is read, **then** its history keeps the former schedule, the new schedule, the reason, who recorded it and when. | Implemented | #173 | `TrainingSessionRescheduleTests.TwoReschedules_AreKeptOldestFirst`, `TrainingSessionRepositoryTests.ARescheduledOccurrence_ComesBackWithItsHistory`, `TrainingSessionTest.APublishedOccurrence_IsRescheduled_AndReadsItsHistory` |

### 8. Settlement of the minimum

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-MIN-01 | **Given** a published session whose enrollment period has closed, **when** the settlement runs, **then** the domain compares `Occupancy.Total` with `MinimumParticipants.Count`; before the close, the settlement leaves the session as it is. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_WhileTheEnrollmentIsOpen_LeavesTheSessionAsItIs`, `EnrollmentSettlementTests.NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled` |
| AC-MIN-02 | **Given** a session whose occupancy is below the minimum when enrollment closes, **when** it is settled before its first occurrence starts, **then** it becomes Canceled and its calendar commitments are freed. | Implemented | ADR 0121, ADR 0123 | `TrainingSessionSettlementTests.SettleEnrollment_BelowTheMinimumOnceClosed_CancelsTheSessionAndFreesTheCalendar`, `EnrollmentSettlementTests.OnceClosed_CancelsBelowTheMinimum_ConfirmsAtIt_AndLeavesDraftsAlone`, `TrainingSessionTest.ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled` |
| AC-MIN-03 | **Given** a session whose occupancy reaches the minimum, **when** it is settled, **then** it stays Published and `EnrollmentSettled` becomes true. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_AtTheMinimumOnceClosed_ConfirmsTheSession` |
| AC-MIN-04 | **Given** a session already settled as having reached its minimum, **when** a seat is released after the close, **then** no second settlement takes place. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.AConfirmedSession_IsNotCanceled_WhenAParticipantLeavesAfterTheClose` |
| AC-MIN-05 | **Given** a session `KeptForItsParticipants`, **when** its enrollment period closes, **then** the same minimum applies. | Implemented | ADR 0121 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionKeptForItsParticipants_HoldsItToTheSameMinimum` |
| AC-MIN-06 | **Given** a worker that did not run before every occurrence was over, **when** it resumes, **then** the session is marked as settled but is not canceled after the fact. | Implemented | ADR 0121, ADR 0123 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionAlreadyOver_SettlesItWithoutCanceling` |
| AC-MIN-07 | **Given** a session the system cancels because its minimum was not reached, **when** the cancellation is committed, **then** its confirmed participants are told with the decided sentence ("The minimum number of participants required to hold this session was not reached.") and its trainer is told that the platform canceled their session (AC-NOT-02); refunds owed are to follow the financial policy, which is undecided and not built. | Open (OPEN-13) | ADR 0132, #190, #193 | `TrainingSessionEventTests.SettleEnrollment_BelowTheMinimum_IsAnnouncedWithTheSystemsCause`, `NotificationComposerTests.EveryCancellationCause_HasItsDecidedSentence`, `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount` |
| AC-MIN-08 | **Given** a session below its minimum whose first occurrence has started and whose last one is not over, **when** the worker finally reaches it, **then** it stays Published, `EnrollmentSettled` becomes true, no cancellation cause is recorded and its commitments stay in the calendar. | Implemented | ADR 0123, #175 | `TrainingSessionSettlementTests.SettleEnrollment_ASessionUnderWayBelowItsMinimum_SettlesItWithoutCanceling`, `EnrollmentSettlementRules.NoSessionUnderWay_IsCanceledForItsMinimum` |
| AC-MIN-09 | **Given** a session canceled by the settlement, **when** its trainer reads it, **then** `enrollmentSettled` is true and the cancellation cause is `BelowMinimum`. | Implemented | #171, #172 | `TrainingSessionTest.ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled`, `SessionCancellationStorageTests.TheSystemsCancellation_IsReadBackAsTheSystems` |

### 9. Facts from the Catalog

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-INT-01 | **Given** sessions of a training that is deleted, **when** `TrainingDeleted` is consumed, **then** a draft is deleted, an empty published session is canceled, and a session with seats taken is kept but closed to new participants. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTraining_DiscardsDraftsCancelsEmptySessionsAndKeepsTheOthers`, `TrainingSessionWithdrawalTests.ASessionKeptForItsParticipants_RefusesANewOne` |
| AC-INT-02 | **Given** a `TrainingTransferred` fact, **when** the consumer runs, **then** it asks who owns the training now and withdraws only the former owners' sessions. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne` |
| AC-INT-03 | **Given** a reversible withdrawal of a training (unpublished or withheld), **when** the consumer handles it, **then** a draft is kept, an empty session is canceled and a session with seats taken stays for its participants without new seats. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.AnUnpublishedTraining_KeepsDraftsAndCancelsEmptySessions`, `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne`, `TrainingSessionWithdrawalTests.WithdrawTraining_EitherWay_KeepsASessionWithAParticipant` |
| AC-INT-04 | **Given** `TrainerDeleted`, **when** the consumer runs, **then** the trainer's drafts are deleted and their published sessions are canceled, even with seats taken. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ADeletedTrainer_HasEverySessionCanceled`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant`, `TrainingSessionWithdrawalTests.WithdrawTrainerForGood_DiscardsADraftAndFreesTheCalendar` |
| AC-INT-05 | **Given** `TrainerSuspended`, **when** the consumer runs, **then** the trainer's drafts are kept but every published session is canceled, even with seats taken. | Implemented | ADR 0118 | `SessionWithdrawalConsumerTests.ASuspendedTrainer_HasEveryPublishedSessionCanceled_AndKeepsTheirDrafts`, `TrainingSessionWithdrawalTests.ASuspension_CancelsAPublishedSessionEvenWithAParticipant`, `TrainingSessionTest.ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts` |
| AC-INT-06 | **Given** a suspended trainer who is reinstated, **when** `TrainerReinstated` is published, **then** their sessions canceled earlier are not published again: Scheduling does not consume that fact, and a canceled session refuses every change. | Implemented | ADR 0118 | `TrainingSessionPublicationTests.ACanceledSession_RefusesEveryChange` |

### 10. Attendance and retention

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-01 | **Given** an enrollment in a session with several occurrences, **when** attendance is recorded, **then** it refers to one given occurrence. | Decided | — | — |
| AC-ATT-02 | **Given** an attendance record, **when** it is corrected, **then** the former value, the new value, the author and the date are kept. | Decided | — | — |
| AC-RET-01 | **Given** a session that was published and then canceled, **when** anything later happens to it, **then** the data of the session and of its occurrences is not physically deleted; only a draft can be discarded. | Implemented | — | `TrainingSessionPlanningDomainServiceTests.Discard_APublishedOrACanceledSession_IsRefusedAndKeepsTheTrainerCommitted`, `SessionCancellationStorageTests.ATrainersCancellation_IsReadBackWhole` |

### 11. Notices to participants and the trainer

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-01 | **Given** a published session with two confirmed participants, one writing in French and the other in English, **when** its trainer cancels it for `TrainerUnavailable` with a note, **then** each participant receives a notice in their own language: the subject names the training and the date; the body says that the session due to begin on its first day (Brussels time) has been canceled, then "Unfortunately, the trainer is unable to deliver this session.", the sentence about other sessions in the catalog, the apology and the signature. The note is not in it, and the trainer receives no notice. | Implemented | ADR 0132, #190, #193 | `TrainingSessionEventTests.Cancel_ByTheTrainer_IsAnnouncedWithItsCauseAndTheFirstDay`, `SessionNoticeConsumerTests.ACancellation_IsWrittenToEveryParticipant_InTheirOwnLanguage`, `NotificationComposerTests.SessionCanceled_FollowsTheDecidedText` |
| AC-NOT-02 | **Given** a session below its minimum when enrollment closes, or a session canceled because its training or its trainer was withdrawn, **when** the cancellation is committed, **then** the confirmed participants receive the cancellation notice with the cause's sentence, and the trainer receives, at their account's address, a notice saying that the platform canceled their session, why, and that those days are free again in their calendar. A suspended trainer receives it; a deleted trainer, who no longer has an account, receives nothing, and the delivery does not fail. | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount`, `SessionNoticeConsumerTests.ATrainerWithNoAccountLeft_IsNotWrittenTo`, `NotificationComposerTests.SessionCanceledForItsTrainer_SaysThePlatformDecidedIt` |
| AC-NOT-03 | **Given** a session canceled because its trainer was suspended (`TrainerWithdrawn`), **when** its participants receive the notice, **then** the cause's sentence is "The trainer is no longer able to deliver this session.", and nothing says that the trainer was suspended or withdrawn. | Implemented | ADR 0132, #193 | `NotificationComposerTests.EveryCancellationCause_HasItsDecidedSentence` |
| AC-NOT-04 | **Given** a published session with confirmed participants, **when** its trainer reschedules a day for `Unforeseen` with a note, **then** each participant receives, in their own language, the former and the new schedule (date, start and end times, Brussels time), the sentence "Something unforeseen forced this change." and "Your enrollment is unchanged."; with `Planned`, the sentence is "The trainer planned this change." The note is not in it. | Implemented | ADR 0132, #190 | `TrainingSessionEventTests.RescheduleOccurrence_IsAnnouncedWithBothSchedulesAndItsReason`, `SessionNoticeConsumerTests.AMovedDay_IsWrittenToEveryParticipant_WithBothSchedules`, `NotificationComposerTests.OccurrenceRescheduled_WritesBothSchedulesAndTheReason` |
| AC-NOT-05 | **Given** a cancellation or a reschedule recorded with a note from the trainer, **when** the fact is published and the notice sent, **then** neither the fact nor the notice carries the note; only the cause or the reason travels. | Implemented | ADR 0132, #190 | `IntegrationEventRules.NoFact_CarriesAConfidentialNote`, `SchedulingFactTranslationTests.ACancellation_IsPublishedWithItsCauseAndWhoDecidedIt` |
| AC-NOT-06 | **Given** a canceled session whose training was deleted from the Catalog, **when** the notice is sent, **then** it still goes out, without a title ("your session" instead of the training's title). | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellation_OfAVanishedTraining_IsWrittenWithoutATitle`, `NotificationComposerTests.SessionCanceled_WithoutATitle_SaysYourSessionRatherThanATitle` |
| AC-NOT-07 | **Given** a canceled session, or a session with a rescheduled day, that has no confirmed participant, **when** the fact is delivered, **then** no notice is sent to participants. | Implemented | ADR 0132, #190 | `SessionNoticeConsumerTests.ACancellation_NobodyJoined_WritesToNobody`, `SessionNoticeConsumerTests.AMovedDay_NobodyJoined_WritesToNobody` |
| AC-NOT-08 | **Given** a canceled session, **when** the notice to its participants is composed, **then** it says the enrollment is canceled automatically, announces no refund, mentions neither the place nor "online", and links to the training's public page (NOT-10, NOT-18). | Implemented | #193, ADR 0135, ADR 0137 | `NotificationComposerTests.SessionCanceled_SaysTheEnrollmentIsCanceled_AndPromisesNoRefund` |
| AC-NOT-09 | **Given** a cancellation notice to several participants whose sending fails after the first one, **when** the delivery is retried, **then** every participant is told, and the first may be told twice. | Implemented | ADR 0132 | `SessionNoticeConsumerTests.ACancellation_FailingPartway_ReachesEveryoneWhenDeliveredAgain` |
| AC-NOT-10 | **Given** a published session, **when** a member enrolls, **then** its trainer is emailed, in their language, the member's name, the session and how many seats of that kind are now taken out of how many, and the member is emailed a confirmation of their seat and of how to withdraw. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AnEnrollment_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats`, `EnrollmentNoticeConsumerTests.AnEnrollment_IsConfirmedToItsMember`, `NotificationComposerTests.ParticipantEnrolledForTheTrainer_NamesTheParticipantAndTheSeats` |
| AC-NOT-11 | **Given** a participant who withdraws by their own choice, **when** the withdrawal is recorded, **then** the trainer is told who gave back a seat and how many of that kind remain taken, and the participant is sent a confirmation. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AWithdrawal_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats`, `EnrollmentNoticeConsumerTests.AWithdrawal_IsConfirmedToItsMember_WhileTheyHaveAnAccount`, `NotificationComposerTests.ParticipantWithdrewForTheTrainer_CountsTheSeatsOfItsKind` |
| AC-NOT-12 | **Given** an account erased while it held a seat in a session not yet begun, **when** the seat is given back, **then** nobody is told of a withdrawal. | Implemented | ADR 0136 | `EnrollmentRules.AnErasedAccountsSeat_IsAnnouncedToNobody` |

### 12. Complementary scenarios

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-19 | **Given** a published session, **when** a seat is asked for at the exact instant the enrollment period opens, **then** it is taken; **when** it is asked for at the exact instant the period closes, **then** it is refused: the period runs from its opening, included, to its close, excluded. | Implemented | ADR 0127, #179 | `EnrollmentPeriodTests.ThePeriod_AtItsBounds_IncludesTheOpeningInstantAndExcludesTheClosingOne`, `TrainingSessionSeatTests.ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt` |
| AC-PUB-12 | **Given** a complete draft whose enrollment period opened in the past and closes before the first occurrence, **when** it is published, **then** publication is accepted (PUB-08). | Implemented | #170 | `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodThatOpenedInThePast_OpensEnrollmentAtOnce`, `TrainingSessionPublicationTests.Publish_AnEnrollmentPeriodClosingAsTheFirstOccurrenceStarts_IsAccepted` |
| AC-PUB-13 | **Given** a published session in which a seat is taken, **when** the trainer unpublishes it, **then** it is refused; **when** the session is canceled instead, **then** the cancellation is accepted. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_ASessionSomebodyIsEnrolledIn_IsRefused`, `TrainingSessionPublicationTests.Cancel_APublishedSession_CancelsItAndKeepsItsSeats` |
| AC-PUB-14 | **Given** a published session whose last taken seat has been released, **when** the trainer unpublishes it, **then** it is accepted and the freeze stays. | Implemented | — | `TrainingSessionPublicationTests.Unpublish_OnceTheLastParticipantLeft_KeepsTheScheduleFrozen` |
| AC-DEL-04 | **Given** a session in which a first seat has been taken, **when** the trainer changes the remote room's address, **then** the change is accepted as long as the mode and the place stay the same and no capacity falls below its occupancy. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_TheAddressOfTheRemoteRoomMayStillChange`, `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheDeliveryModeAndThePlace` |
| AC-DEL-05 | **Given** a session with seats taken, **when** the trainer lowers a capacity below its occupancy, **then** it is refused; **when** the trainer raises it, **then** it is accepted. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken` |
| AC-DEL-06 | **Given** a session, **when** its minimum number of participants would exceed its total capacity, whichever of the two is set first, **then** the change is refused with `TrainingSession.MinimumAboveCapacity`. | Implemented | — | `TrainingSessionDraftTests.ChangeMinimumParticipants_MoreThanTheSessionSeats_IsRefused`, `TrainingSessionDraftTests.ChangeDelivery_FewerSeatsThanTheMinimum_IsRefused`, `TrainingSessionApplicationServiceTests.ChangeMinimumParticipants_AboveTheSeatsOffered_IsRefused` |
| AC-DEL-07 | **Given** a session on site and a member enrolled in it, **when** they open "My enrollments", **then** they read the place's name, its full address and how to get in. | Implemented | ADR 0138 | `EnrollmentsTests.AnOnsiteSeat_ReadsThePlaceAndHowToGetIn`, `EnrollmentTest.AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn` |
| AC-DEL-08 | **Given** a hybrid session, **when** a participant in the remote room opens "My enrollments", **then** they are offered the remote room and its instructions, and not the address; a participant in the room reads the reverse. | Implemented | ADR 0138 | `EnrollmentsTests.ARemoteSeat_OffersTheRemoteRoom`, `SessionAccessTests.ARemoteSeat_ReadsTheRemoteRoomAlone`, `SessionAccessTests.AnOnsiteSeat_ReadsThePlaceAlone` |
| AC-DEL-09 | **Given** a member who withdrew, or whose session was canceled, **when** they open "My enrollments", **then** they read no access at all. | Implemented | ADR 0138 | `EnrollmentsTests.NoAccess_ShowsTheCityAlone`, `SessionAccessTests.AnEnrollmentThatNoLongerTakesPart_ReadsNothing` |
| AC-DEL-10 | **Given** a member who takes a seat in the remote room, **when** their confirmation is composed, **then** it carries the remote room's address and what to know before joining. | Implemented | ADR 0138 | `NotificationComposerTests.EnrollmentConfirmed_SaysTheSeatAndHowToWithdraw` |
| AC-RES-05 | **Given** an occurrence, **when** a `Planned` reschedule is recorded exactly 48 hours before its start, **then** it is accepted; **when** it is recorded slightly less than 48 hours before, **then** it is refused. | Implemented | #173 | `TrainingSessionRescheduleTests.APlannedReschedule_FortyEightHoursAheadToTheMinute_MovesTheOccurrenceAndKeepsTheTrace`, `TrainingSessionRescheduleTests.APlannedReschedule_LessThanFortyEightHoursAhead_IsRefused` |
| AC-RES-06 | **Given** an occurrence that has started but is not over, **when** an `Unforeseen` reschedule is recorded, **then** no notice is owed, the duration must be kept and the new schedule must be in the future; **when** the occurrence's present end has passed, **then** the reschedule is refused. | Implemented | #173 | `TrainingSessionRescheduleTests.AnUnforeseenReschedule_WhileTheOccurrenceIsUnderWay_IsStillAccepted`, `TrainingSessionRescheduleTests.AReschedule_OnceTheOccurrenceWasDueToEnd_IsRefusedWhateverItsReason`, `TrainingSessionRescheduleTests.AReschedule_ANewScheduleThatIsNotInTheFuture_IsRefused` |
| AC-SES-06 | **Given** two slots, **when** one ends exactly as the other starts, **then** both are accepted; **when** they strictly overlap, **then** the second is refused. | Implemented | — | `OccurrenceScheduleTests.Overlaps_OneScheduleEndingAsTheOtherStarts_IsFalse`, `TrainingSessionDraftTests.ScheduleOccurrence_ASlotStartingAsAnotherEnds_IsAccepted`, `TrainerCalendarTests.PlanningAnOccurrence_ASlotStartingAsAnotherSessionsEnds_IsAccepted` |
| AC-SES-07 | **Given** a trainer's calendar holding commitments that have already ended, **when** a reservation is refused after those commitments were dropped, **then** no active commitment is changed; dropping the ended ones is allowed, because it is not committed and decides nothing. | Implemented | ADR 0117 | `TrainerCalendarTests.AWrite_DropsTheCommitmentsThatHaveEndedAndKeepsTheOneUnderWay`, `TrainerCalendarTests.MovingAnOccurrence_ASlotTakenByAnotherSession_IsRefusedAndTheTrainerStaysCommittedWhereTheyWere` |
| AC-ENR-20 | **Given** a participant enrolled in a session, **when** they withdraw at the exact instant the first occurrence starts, **then** it is refused (a session has started once an occurrence's start is at or before the present instant); **when** they withdraw one second earlier, **then** it is accepted. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_AroundTheFirstOccurrencesStart_IsAcceptedOnlyBeforeIt` |
| AC-CAN-05 | **Given** a canceled session that had participants, **when** its enrollments are read, **then** the ones that held a seat are `Canceled` at the session's instant, the withdrawn ones stay `Withdrawn`, and the session still counts the seats (ENR-21); **when** the cancellation notice is sent, **then** it reaches those participants. | Implemented | ADR 0135 | `EnrollmentCancellationTests.CancelingASession_EndsItsConfirmedEnrollmentsInTheSameSave`, `ParticipantAccountQueryTests.ASeatEndedWithItsCanceledSession_IsStillWrittenTo` |
| AC-FIN-06 | **Given** a training whose suggested price is one that `Price.Create` refuses, **when** its trainer creates a session, **then** the draft is created without a price. | Implemented | ADR 0125, #177 | `CreateTrainingSessionCommandHandlerTests.ASuggestionTheSessionRefuses_StartsNoPrice_AndStillCreatesTheDraft` |

## Open questions

Each question waits for a business decision. Until one is taken, the rules it holds back keep the
status *Open*, and the code does what the last column says, which is not a decision.

| ID | Question | What master does today | Rules it holds back |
|---|---|---|---|
| OPEN-04 | How are the cents of a price split between occurrences, for an exact refund? | Nothing: no refund is computed anywhere. | FIN rules on refunds |
| OPEN-05 | What does a participant get back when a training is withheld after a session kept for its participants has started? | Scheduling's reaction is decided and built; the money is not, and no payment exists. | RES rules on withdrawal |
| OPEN-06 | Which fields of a session stay editable once it is published and before its first seat is taken? | The rules of section 3 hold for what the domain refuses today; the price is frozen by the first enrollment (FIN-18). | PUB and FIN rules on the freeze |
| OPEN-07 | Is the trainer in charge the only one who records attendance? | Nothing: attendance does not exist. | ATT rules |
| OPEN-08 | Which corrections to attendance are allowed, and until when? | Nothing: attendance does not exist. | ATT rules |
| OPEN-09 | Which changes to a session's remote access are announced to its participants? | No notice of that kind exists (NOT-12). | NOT-12 |
| OPEN-10 | Which data of a training stays readable in Scheduling's history? | A training's title is read when a session is read, never copied (ADR 0128); a deleted training has no title left (NOT-09). | NOT-09 |
| OPEN-11 | Which refund policy applies when a trainer is suspended or removed? | Nothing: no payment exists. | RES rules on the trainer |
| OPEN-12 | What proves that an occurrence was given, and that a session is finished? | Nothing records it; a session is never marked as completed. | LIF and ATT rules |
| OPEN-13 | How are the refunds of a session canceled for its minimum carried out? | The notices are sent, because the settlement cancels through `TrainingSession.Cancel` (MIN-11, ADR 0132); refunds are not. | MIN-11 |
| OPEN-14 | Should the interface offer a recurring schedule? | No model of recurrence exists; each occurrence is entered on its own. | — |
| OPEN-15 | Which retention or anonymization rule applies to a participant's data? | An erased account leaves its enrollments in place, with no readable name (ENR-20). | ENR-20 |

### Settled questions

Kept so that an identifier met elsewhere still leads somewhere.

| ID | Question | Settled by |
|---|---|---|
| ~~OPEN-01~~ | How does a member become a trainer? | ADR 0126: registration opens a member, who becomes a trainer by choice (USR-08). |
| ~~OPEN-02~~ | Where does the current price of a session live? | ADR 0124 and ADR 0125: on the session, started once from the training's suggested price; an enrollment keeps a copy (FIN-05, FIN-18, FIN-19). |
| ~~OPEN-03~~ | Does enrolling again revive an enrollment or open a new one? | ADR 0127: a new episode, the old one kept (ENR-14). |
| ~~OPEN-16~~ | May a session be published once its enrollment period has closed? | #170: an open period is accepted, a closed one refused (PUB-08 to PUB-10). |
| ~~OPEN-17~~ | Which of the domain's decisions about a session reach the trainer? | #171 to #173: all of them (sections 3 and 10). |
| ~~OPEN-18~~ | Is there a shortest enrollment period? | No; the minimum is judged when enrollment closes (PUB-11). |
| ~~OPEN-19~~ | May a session that has started be canceled for its minimum? | ADR 0123: never (MIN-12). |
| ~~OPEN-20~~ | What does the cancellation notice say? | The decided text, built in #190 and #193 (NOT-01 to NOT-04); four omissions are known gaps (NOT-10). |
| ~~OPEN-21~~ | Should canceling a session end its enrollments? | ADR 0135: yes, in the same save, as `Canceled`, the seats kept counted (ENR-21). |
| ~~OPEN-22~~ | Should the trainer be told when a participant enrolls or withdraws? | ADR 0136: yes, one email per change, naming the participant and the seats now taken; the member is sent a confirmation too; an erased account's seat is announced to nobody (ENR-25, NOT-15 to NOT-17). |
| ~~OPEN-23~~ | Should a notice link to the training, which needs a public address? | ADR 0137: one public address, `PublicSite:BaseAddress`, for every emailed link; the cancellation notice links to the training's page, or to the catalog when the training is withdrawn or gone (NOT-18). |

## Architectural context

These are decisions about how Scheduling is built, not business rules. They are listed so that a
rule above can be read against them; the records are the reference.

| Decision | Record |
|---|---|
| Two stacks, layered and CQRS, share one domain model; a stack's own `*.Domain` project stays empty. | ADR 0110, ADR 0111 |
| No Scheduling project references the Catalog; a question to the Catalog goes through a port no context owns. | ADR 0109, ADR 0116 |
| An account is the kernel's `UserId`; a trainer is Scheduling's own `TrainerId`, whose value is the Catalog's. | ADR 0112, ADR 0120 |
| Whether a training is on offer reaches the session through `ITrainingOffer`, a port beside the aggregate. | ADR 0119 |
| A change to a session and to its trainer's calendar goes through `TrainingSessionPlanningDomainService`. | ADR 0117 |
| Scheduling has its own `DbContext`, unit of work and `scheduling` schema, in the shared database. | ADR 0114 |
| The domain is handed the present instant and never reads a clock. | ADR 0113 |
| Every use case that targets a session by its identifier finds it through one guard, which answers somebody else's session as not found. | ADR 0122 |
| `EnrollmentSettlementWorker` settles each session once, at the close of its enrollment, in every host; it decides nothing itself. | ADR 0121, ADR 0123 |
| `Enrollment` is an aggregate of its own; the session keeps the count of seats, and only `EnrollmentDomainService` takes or gives one back. | ADR 0127 |
| The price is Scheduling's value object, held by the session; the Catalog holds only a suggested price, read once when a session is created. | ADR 0124, ADR 0125 |
| The offered sessions are read anonymously, through one definition both stacks share. | ADR 0128 |
| Scheduling stages its facts in an outbox of its own; a fact carries a cause, never a note, and the recipients are read when it is delivered. | ADR 0132 |
