# Enrollment, withdrawal and history — Scheduling scenarios

## Admission and enrollment deadlines

[Eligibility and uniqueness](../business-rules/enrollment-withdrawal-and-history.md#eligibility-and-uniqueness) · [Taking a seat](../business-rules/enrollment-withdrawal-and-history.md#taking-a-seat)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-01 | **Given** a member whose address is verified and a published session whose enrollment is open, **when** the member enrolls for an `Onsite` seat, **then** a `Confirmed` enrollment is created for the whole session (not for one occurrence), at the session's present price, and the onsite occupancy grows by one seat. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AVerifiedMember_TakesASeatAtThePresentPrice`, `EnrollmentApplicationServiceTests.Enroll_InAPublishedSession_ConfirmsAndTakesTheSeat` |
| AC-ENR-02 | **Given** a session whose enrollment has not opened yet or has already closed, **when** a member tries to enroll, **then** the enrollment is refused and no seat is taken. | Implemented | ADR 0127, #179 | `TrainingSessionSeatTests.ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt` |
| AC-ENR-06 | **Given** a member who already holds a confirmed enrollment in a session, **when** they try to enroll a second time, including through two simultaneous requests, **then** the second enrollment is refused with `Enrollment.AlreadyEnrolled` and only one seat is taken. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AMemberAlreadyHoldingASeat_IsRefused`, `EnrollmentApplicationServiceTests.Enroll_LosingTheRaceToTheIndex_AnswersAlreadyEnrolled`, `EnrollmentRepositoryTests.ASecondSeatForTheSameMember_IsRefusedByTheDatabase` |
| AC-ENR-10 | **Given** a trainer and one of their published sessions, **when** they try to enroll in it as a member, **then** the enrollment is refused with `Enrollment.OwnSession`; another trainer's session accepts them. | Implemented | ADR 0126, ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheSessionsOwnTrainer_IsRefused`, `EnrollmentDomainServiceTests.EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled` |
| AC-ENR-11 | **Given** a member who has not proved their email address, **when** they try to enroll, **then** the enrollment is refused with `Enrollment.UnverifiedParticipant`. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_AnUnverifiedMember_IsRefused`, `EnrollmentApplicationServiceTests.Enroll_WithAnUnverifiedAddress_IsRefused`, `EnrollmentHandlerTests.Enroll_WithAnUnverifiedAddress_IsRefused` |
| AC-ENR-12 | **Given** a draft, **when** a member tries to enroll in it, **then** the request is refused with the `NotFound` code, answered as 400 because the session is named in the body and not in the route, and nothing is written. | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_InADraft_IsNotFound` |
| AC-ENR-19 | **Given** a published session, **when** a seat is asked for at the exact instant the enrollment period opens, **then** it is taken; **when** it is asked for at the exact instant the period closes, **then** it is refused: the period runs from its opening, included, to its close, excluded. | Implemented | ADR 0127, #179 | `EnrollmentPeriodTests.ThePeriod_AtItsBounds_IncludesTheOpeningInstantAndExcludesTheClosingOne`, `TrainingSessionSeatTests.ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt` |

## Room capacity and concurrent requests

[Taking a seat](../business-rules/enrollment-withdrawal-and-history.md#taking-a-seat)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-03 | **Given** a room at full capacity, **when** a member asks for a seat in it, **then** the enrollment is refused and the count does not go past the capacity. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheLastSeat_GoesToOneMember`, `TrainingSessionSeatTests.ReserveSeat_AFullRoom_IsRefusedWhileTheRemoteRoomStillSeats` |
| AC-ENR-13 | **Given** a session with one seat left, **when** two members enroll at the same time, **then** only one gets it; the other receives a conflict (409) and may read the session again. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.EnrollAsync_TheLastSeat_GoesToOneMember`, `EnrollmentHandlerTests.Enroll_LosingTheRaceForTheSeat_AnswersAConflict` |

## Withdrawal and a new episode

[Withdrawal and enrollment history](../business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-04 | **Given** a participant enrolled in a session whose first occurrence has not started, **when** they withdraw, **then** their seat is freed, their enrollment becomes `Withdrawn` with the instant of the withdrawal and stays readable in "My enrollments", with the refund due when they withdrew in time (AC-FIN-10). | Implemented | ADR 0127, #179, ADR 0227, #502 | `EnrollmentDomainServiceTests.Withdraw_BeforeTheSessionBegins_GivesTheSeatBack`, `EnrollmentHandlerTests.Withdraw_GivesTheSeatBack_AndTheListKeepsIt` |
| AC-ENR-07 | **Given** a session whose first occurrence has started, **when** a participant tries to withdraw, **then** the withdrawal is refused with `Enrollment.SessionStarted` and their seat stays taken. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_OnceTheSessionHasBegun_IsRefused`, `EnrollmentApplicationServiceTests.Withdraw_OnceTheSessionHasBegun_IsRefused` |
| AC-ENR-08 | **Given** a member who withdrew from a session whose enrollment is still open, **when** they enroll in it again, **then** a **new** `Confirmed` enrollment is created, with its own identifier and its own agreed price; the earlier one stays `Withdrawn` and is kept. | Implemented | ADR 0127, #179 | `EnrollmentApplicationServiceTests.Enroll_AfterWithdrawing_StartsANewEnrollment`, `EnrollmentRepositoryTests.TheNamedQuestions_TellAHeldSeatFromAWithdrawnOne` |
| AC-ENR-09 | **Given** an enrollment already withdrawn, **when** the participant asks to withdraw again, **then** the request is refused with `Enrollment.NotActive` and no second seat is given back. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_TwiceOver_IsRefused_AndGivesNoSecondSeatBack`, `EnrollmentApplicationServiceTests.Withdraw_Twice_IsRefused` |
| AC-ENR-20 | **Given** a participant enrolled in a session, **when** they withdraw at the exact instant the first occurrence starts, **then** it is refused (a session has started once an occurrence's start is at or before the present instant); **when** they withdraw one second earlier, **then** it is accepted. | Implemented | ADR 0127, #179 | `EnrollmentDomainServiceTests.Withdraw_AroundTheFirstOccurrencesStart_IsAcceptedOnlyBeforeIt` |

## Account erasure and cancellation

[Account erasure and Session cancellation](../business-rules/enrollment-withdrawal-and-history.md#account-erasure-and-session-cancellation)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-14 | **Given** a member enrolled in a session that has not started and in a session under way, **when** their account is erased, **then** their seat in the session to come is given back and that enrollment becomes `Withdrawn`; the enrollment in the session under way is left as it is; a second delivery of the fact changes nothing more. | Implemented | ADR 0127, #179 | `EnrollmentErasureConsumerTests.AnErasedAccount_GivesBackTheSeatsOfSessionsToCome`, `EnrollmentErasureConsumerTests.AnErasedAccount_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft` |
| AC-ENR-15 | **Given** a canceled session that had participants, **when** one of them reads "My enrollments", **then** their enrollment is `Canceled`, the session reads as canceled with its cause, and no withdrawal is offered; **when** the session could not be read, **then** the enrollment still reads "Canceled with the session". | Implemented | ADR 0135 | `EnrollmentsTests.ACanceledSession_SaysWhy_AndOffersNoWithdrawal`, `EnrollmentsTests.AnEnrollmentCanceledWithItsSession_SaysSoEvenWithoutTheSession` |

## Public offers and private lists

[Offers and participant lists](../business-rules/enrollment-withdrawal-and-history.md#offers-and-participant-lists)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-16 | **Given** a training with an open published session, a draft and a session whose enrollment has closed, **when** a visitor who is not signed in reads its offered sessions, **then** they receive only the open session, with its occurrences, its mode, the place's name and city, its price and the seats left in the room, without the street, the access instructions or the remote room's address; a seat taken is one seat fewer left. | Implemented | ADR 0128, #180 | `OfferedSessionApplicationServiceTests.APublishedSession_IsOffered_WithTheSeatsLeft`, `OfferedSessionsTests.TheOffer_IsTheOpenPublishedSessions_ClosingSoonestFirst`, `SessionOfferRules.NoOpenSessionContract_CarriesWhatOnlyAParticipantReads` |
| AC-ENR-17 | **Given** a member enrolled in a session, **when** they read "My enrollments", **then** each enrollment shows the training under the title enrolled under, its present title when that differs (ENR-50), the occurrences, the seat, the agreed price and the session's status; another member's enrollment is not found. | Implemented | ADR 0128, ADR 0185, #180 | `EnrollmentApplicationServiceTests.MyEnrollments_ReadTheSessionAndItsTrainingsTitle`, `EnrollmentApplicationServiceTests.MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingIsRenamed`, `EnrollmentApplicationServiceTests.SomebodyElsesEnrollment_IsNotFound` |
| AC-ENR-18 | **Given** a session with confirmed participants and one withdrawn participant, **when** its trainer reads its participants, **then** they receive a page of the participants who hold a seat, the withdrawn one left out, each named by their account's present name; another trainer receives not found. | Implemented | ADR 0127, #179, #189 | `EnrollmentApplicationServiceTests.Roster_ListsWhoHoldsASeat_ByName`, `EnrollmentApplicationServiceTests.Roster_OfSomebodyElsesSession_IsNotFound`, `EnrollmentHandlerTests.Roster_NamesWhoHoldsASeat_AndOnlyForTheSessionsTrainer` |

## Reading a completed Session

[Activity and attendance](../business-rules/enrollment-withdrawal-and-history.md#activity-and-attendance)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-30 | **Given** a confirmed enrollment, **when** the last occurrence ends and the attendance worker later completes the session, **then** the enrollment remains confirmed and inactive on both reads, without joining details. | Implemented | ADR 0166, #261 | `AttendanceTest.ASessionWhoseEveryDayIsAttested_IsCompleted_AndRefusesAnyChange`, `SessionOfferRules.ConfirmationAloneCannotKeepAnEnrollmentActive` |

## Training title in My enrollments

[Agreed title](../business-rules/enrollment-withdrawal-and-history.md#agreed-title)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-41 | **Given** a member enrolled in a training titled "Practical DDD", **when** its trainer renames it "Advanced DDD" and the member reads My enrollments, **then** the enrollment still reads "Practical DDD", linked to the catalog, with "Now called “Advanced DDD”." under it. **When** another member enrolls after the rename, **then** their enrollment keeps "Advanced DDD" and their list holds nothing of the first member's. **Given** a title whose capitals alone changed, **then** nothing is said under it. | Implemented | ADR 0185, #314 | `EnrollmentApplicationServiceTests.MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingIsRenamed`, `EnrollmentHandlerTests.MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingIsRenamed`, `EnrollmentsTests.ATrainingRenamedSince_KeepsTheTitleEnrolledUnder_AndSaysItsPresentName`, `EnrollmentsTests.ATitleWhoseCapitalsAloneChanged_IsNotARename`, `EnrollmentTest.AnEnrollment_KeepsTheTitleItWasTakenUnder_WhateverBecomesOfTheTraining` |
| AC-ENR-42 | **Given** an enrollment taken under "Practical DDD", **when** the training leaves the public catalog, **then** My enrollments reads "Practical DDD" without a link and without a reason, renamed or not. **When** the training is deleted, **then** the title reads struck through with "Canceled" beside it in the member's language, the session's days still read, and the enrollment's own status is unchanged. **Given** two enrollments in deleted trainings, **then** each reads its own title. | Implemented | ADR 0185, #314 | `EnrollmentApplicationServiceTests.MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingLeavesTheCatalog`, `EnrollmentHandlerTests.MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingLeavesTheCatalog`, `EnrollmentsTests.ATrainingOffTheCatalog_KeepsItsTitle_WithoutALink`, `EnrollmentsTests.ATrainingDeletedSince_KeepsItsTitleStruckThrough_AndSaysSo`, `EnrollmentsTests.ATrainingDeletedSince_LeavesTheEnrollmentsOwnStatusAsItWas`, `EnrollmentsTests.TwoEnrollmentsOfDeletedTrainings_AreToldApartByTheirOwnTitles`, `EnrollmentTest.AnEnrollment_KeepsTheTitleItWasTakenUnder_WhateverBecomesOfTheTraining` |
| AC-ENR-43 | **Given** an enrollment that kept no title, **when** its participant reads My enrollments, **then** it reads the Catalog's present title, linked only while the training is on offer. Once the training is deleted, **then** it reads "A training no longer offered" beside its days, in the member's language, and never another training's title. **Given** a training the Catalog states no title for, or a title of 101 characters, **when** a member enrolls, **then** the seat is taken and no title is kept; at 100 characters the title is kept whole. **When** the trainer reads the roster, **then** it carries no agreed title. | Implemented | ADR 0185, #314 | `EnrollmentsTests.AnEnrollmentThatKeptNoTitle_ReadsTheCatalogsPresentOne`, `EnrollmentsTests.AnEnrollmentThatKeptNoTitle_OfADeletedTraining_FallsBackOnANeutralLabel`, `EnrollmentsTests.AnEnrollmentWithoutItsSession_SaysTheTitleItKept`, `EnrollmentApplicationServiceTests.Enroll_InATrainingTheCatalogDoesNotName_TakesTheSeat_AndKeepsNoTitle`, `EnrollmentHandlerTests.Enroll_InATrainingTheCatalogDoesNotName_TakesTheSeat_AndKeepsNoTitle`, `EnrollmentApplicationServiceTests.Enroll_KeepsATitleWithinItsBound_AndNoneBeyondIt`, `EnrollmentHandlerTests.Enroll_KeepsATitleWithinItsBound_AndNoneBeyondIt`, `EnrollmentTest.AnEnrollment_KeepsTheTitleItWasTakenUnder_WhateverBecomesOfTheTraining`, `AgreedTitleRules.TheTitleAnEnrollmentKeeps_IsTakenOnce_WhenTheSeatIs` |

## Who receives a notice

[Enrollment and withdrawal notices](../business-rules/enrollment-withdrawal-and-history.md#enrollment-and-withdrawal-notices) · [Account erasure and Session cancellation](../business-rules/enrollment-withdrawal-and-history.md#account-erasure-and-session-cancellation)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-10 | **Given** a published session, **when** a member enrolls, **then** its trainer is emailed, in their language, the member's name, the session and how many seats in the room are now taken out of how many, or how many participants follow remotely, and the member is emailed a confirmation of their seat and of how to withdraw. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AnEnrollment_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats`, `EnrollmentNoticeConsumerTests.AnEnrollment_IsConfirmedToItsMember`, `NotificationComposerTests.ParticipantEnrolledForTheTrainer_NamesTheParticipantAndTheSeats` |
| AC-NOT-11 | **Given** a participant who withdraws by their own choice, **when** the withdrawal is recorded, **then** the trainer is told who gave back a seat and how many of that kind remain taken, and the participant is sent a confirmation. | Implemented | ADR 0136 | `EnrollmentNoticeConsumerTests.AWithdrawal_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats`, `EnrollmentNoticeConsumerTests.AWithdrawal_IsConfirmedToItsMember_WhileTheyHaveAnAccount`, `NotificationComposerTests.ParticipantWithdrewForTheTrainer_CountsTheSeatsOfItsKind` |
| AC-NOT-12 | **Given** an account erased while it held a seat in a session not yet begun, **when** the seat is given back, **then** nobody is told of a withdrawal. | Implemented | ADR 0136 | `EnrollmentRules.AnErasedAccountsSeat_IsAnnouncedToNobody` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
