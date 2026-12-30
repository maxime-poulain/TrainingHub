# Seats, prerequisites and accommodations — Scheduling scenarios

## Confirming the current prerequisites

[Prerequisite declarations](../business-rules/seats-prerequisites-and-accommodations.md#prerequisite-declarations)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-70 | **Given** a training that asks for “Basic SQL”, **when** a member opens the enrollment dialog, **then** they read that text and cannot enroll until they tick that they meet it. A request sent without the declaration is refused and takes no seat. For a training that states none, the dialog asks nothing. **Given** a full room, a closed enrollment or a session kept for its participants, **then** the request reads that refusal, with or without the declaration. | Implemented | ENR-41, ENR-90 | `PrerequisitesDeclarationTests.ASessionThatTakesNobodyNew_SaysWhy_AndAsksForNothing`, `EnrollDialogTests.Prerequisites_AreShownAndDeclared_BeforeTheEnrollmentIsSent`, `PrerequisitesTests.Enroll_RequiresTheDeclaration_AndKeepsIt`, `PrerequisitesHandlerTests.WithoutPrerequisites_NothingIsAsked`, `EnrollmentTest.ThePrerequisites_AreDeclaredBeforeASeatIsTaken_AndKeptAsTheyWereRead` |
| AC-ENR-71 | **Given** a member who joined the waiting list without being asked anything, **when** a seat is offered, **then** accepting it asks for the declaration, and a refusal keeps the offer. A late invitation does the same, and a transfer keeps the original seat until the declaration is made. | Implemented | ENR-91 | `PrerequisitesDeclarationTests.EveryWayToASeat_AsksForTheDeclaration_BeforeAnythingChanges`, `EnrollmentTest.AfterClose_OnlyTheOwnerInvitesAndOnlyTheMemberAccepts`, `EnrollmentTest.TheWaitingList_ReservesTheReleasedSeatForItsRecipient` |
| AC-ENR-72 | **Given** a member who has read “Basic SQL”, **when** the trainer changes the text to “Advanced SQL” before they confirm, **then** the request answers `409`, no seat is taken, and the dialog shows “Advanced SQL” with the box unticked. | Implemented | ENR-92 | `EnrollDialogTests.PrerequisitesChangedMeanwhile_ShowTheNewText_AndAskAgain`, `EnrollmentTest.ThePrerequisites_AreDeclaredBeforeASeatIsTaken_AndKeptAsTheyWereRead` |
| AC-ENR-73 | **Given** a participant who confirmed “Basic SQL”, **when** the trainer later asks for “Advanced SQL”, **then** their enrollment still reads “Basic SQL” with the instant they confirmed it, and nothing asks them again. | Implemented | ENR-93 | `PrerequisitesTests.AChangedText_IsReadAgainBeforeTheSeat_AndRewritesNothingAfterIt`, `EnrollmentTest.ThePrerequisites_AreDeclaredBeforeASeatIsTaken_AndKeptAsTheyWereRead` |
| AC-ENR-74 | **Given** a participant who declared that they meet the prerequisites, **when** their trainer reads the roster, **then** the declaration is not there. | Implemented | ENR-94 | `EnrollmentTest.ThePrerequisites_AreDeclaredBeforeASeatIsTaken_AndKeptAsTheyWereRead`, `PrerequisitesDeclarationRules.OnlyTheParticipantsOwnRead_CarriesTheDeclaration` |

## Seat availability and deadlines

[Seat changes by Occurrence](../business-rules/seats-prerequisites-and-accommodations.md#seat-changes-by-occurrence)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-05 | **Given** a participant enrolled in the room of a hybrid session of several occurrences, **when** they ask for the remote room for one occurrence more than forty-eight hours ahead, **then** the change is accepted, that occurrence counts one seat less in the room and one more remotely, and the other occurrences and the number of participants are unchanged (ENR-13, ENR-27). | Implemented | ADR 0142 | `EnrollmentSeatChangeTests.ChangeSeat_ToTheRemoteRoom_FreesTheSeatInTheRoomThatDay`, `EnrollmentRepositoryTests.AChangeOfSeat_ComesBackWithItsEnrollment_AndIsCountedOnItsDayAlone` |
| AC-ENR-21 | **Given** a remote participant and a room full on one occurrence, **when** they ask for the room for that occurrence, **then** it is refused with `TrainingSession.SeatsExhausted` and nothing changes; **when** they ask for an occurrence the room has a seat left on, **then** it is accepted. | Implemented | ADR 0142 | `EnrollmentSeatChangeTests.ChangeSeat_ToAFullRoom_IsRefusedAndChangesNothing`, `EnrollmentSeatHandlerTests.ChangeSeat_ToARoomFullThatDay_IsRefused_AndTakenForADayWithASeatLeft` |
| AC-ENR-22 | **Given** an occurrence, **when** a change of seat is asked exactly forty-eight hours before it starts, **then** it is accepted; **when** it is asked one second later, **then** it is refused with `TrainingSession.SeatChangeTooLate`. | Implemented | ADR 0142 | `EnrollmentSeatChangeTests.ChangeSeat_AroundTheNotice_IsTakenUntilFortyEightHoursBeforeTheDay` |
| AC-ENR-23 | **Given** a session held in a room alone, or in a remote room alone, **when** a participant asks for the seat it does not offer, **then** it is refused with `TrainingSession.SeatNotOffered`. | Implemented | ADR 0142 | `EnrollmentSeatChangeTests.ChangeSeat_ToASeatTheSessionDoesNotOffer_IsRefused` |
| AC-ENR-24 | **Given** two remote participants and one seat left in the room for an occurrence, **when** both ask for it at the same time, **then** exactly one is seated and the room is never above its capacity. | Implemented | ADR 0142 | `SchedulingPersistenceTests.TwoParticipantsChangingToTheLastSeatOfTheRoom_OnlyOneIsSeated` |

## Seat display and notifications

[Seat information and notices](../business-rules/seats-prerequisites-and-accommodations.md#seat-information-and-notices) · [Seat changes by Occurrence](../business-rules/seats-prerequisites-and-accommodations.md#seat-changes-by-occurrence)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-25 | **Given** a participant enrolled in the room of a hybrid session, on an occurrence more than forty-eight hours ahead, **when** they choose "Follow remotely" for that occurrence in "My enrollments" and confirm, **then** the remote seat is asked for that occurrence alone, the list is read again and the occurrence says the seat held; **when** they back out of the question, **then** nothing is sent. | Implemented | ADR 0142 | `EnrollmentsTests.ChangingADaysSeat_AsksFirst_ThenSendsTheOtherSeat`, `EnrollmentsTests.BackingOutOfAChange_SendsNothing` |
| AC-ENR-26 | **Given** an occurrence less than forty-eight hours ahead, **when** the participant reads "My enrollments", **then** the occurrence says its seat and until when it could change, and offers no change; **given** an occurrence already begun, **then** it says its seat alone. | Implemented | ADR 0142 | `EnrollmentsTests.ADayPastItsDeadline_SaysUntilWhenItCouldChange_AndOffersNothing`, `EnrollmentsTests.ADayAlreadyBegun_SaysItsSeatAlone` |
| AC-NOT-22 | **Given** a participant in the room of a hybrid session of two occurrences, **when** they change to the remote room for the second occurrence, **then** the trainer is emailed who changed, for which occurrence, that their seat is now remote and how many seats of the room are taken for that occurrence, and the participant is emailed a confirmation of that occurrence's seat and of the instant until which it may change again. | Implemented | ADR 0143 | `EnrollmentFactTranslationTests.AChangeOfSeat_IsPublishedWithItsDayAndTheRoomOfThatDay`, `EnrollmentNoticeConsumerTests.AChangeOfSeat_IsWrittenToTheTrainer_WhileBothHaveAnAccount`, `EnrollmentNoticeConsumerTests.AChangeOfSeat_IsConfirmedToItsParticipant_WhileTheyHaveAnAccount` |
| AC-NOT-23 | **Given** a participant who asks for the seat they already hold on an occurrence, or whose change is refused, **when** the request is answered, **then** nobody is written to. | Implemented | ADR 0143 | `EnrollmentRules.ASeatAlreadyHeld_IsAnnouncedToNobody`, `EnrollmentSeatChangeTests.ChangeSeat_ToTheSeatAlreadyHeld_ChangesNothing`, `EnrollmentSeatChangeTests.ChangeSeat_ThatIsRefused_AnnouncesNothing` |

## Sharing and deleting requests

[Consent and access to requests](../business-rules/seats-prerequisites-and-accommodations.md#consent-and-access-to-requests)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-65 | **Given** a confirmed participant, **when** they choose large print without agreeing to share it, **then** nothing is sent or stored. **When** they agree, **then** their request is kept with the instant of that consent, and choosing extra breaks instead a day later replaces it whole. | Implemented | ADR 0202, ENR-85 | `AccommodationTests.AFirstRequest_NeedsAChoiceAndAnAgreement`, `AccommodationRequestChangeTests.ARequest_IsStoredReplacedAndDeleted` |
| AC-ENR-66 | **Given** a session whose second class has a replacement trainer, **when** a request is open, **then** the responsible trainer and the administration read it for both classes and the replacement for the second alone. **When** a trainer with no class in it asks, **then** the session is not found. | Implemented | ADR 0202, ENR-87 | `AccommodationRequestChangeTests.Requests_AreReadByWhoeverMustActOnThem` |
| AC-ENR-67 | **Given** an open request, **when** the participant withdraws it, **then** it is gone from storage, the trainer no longer sees it, the seat is kept, and a second withdrawal changes nothing. | Implemented | ADR 0202, ENR-85 | `AccommodationRequestChangeTests.ARequest_IsStoredReplacedAndDeleted`, `AttendanceTest.AccommodationRequest_IsSharedWithTheOrganizersAlone_UntilWithdrawn` |
| AC-ENR-68 | **Given** an open request, **when** the enrollment ends, the session is canceled or completed, or the account is erased, **then** the request is no longer stored. **When** the request and the completion are saved at the same time, **then** none is left behind. | Implemented | ADR 0202, ENR-88 | `AccommodationRequestTests.EndingTheEnrollment_DeletesTheRequest`, `AttendanceSettlementTests.CompletingTheSession_DeletesItsAccommodationRequests`, `SchedulingPersistenceTests.ARequestAndTheCompletion_NeverLeaveARequestBehind` |

## Moving to another room

[Room changes and confidentiality](../business-rules/seats-prerequisites-and-accommodations.md#room-changes-and-confidentiality) · [Consent and access to requests](../business-rules/seats-prerequisites-and-accommodations.md#consent-and-access-to-requests)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-69 | **Given** a request made on Monday, **when** the class moves to another building on Tuesday, **then** the schedule says one request has to be checked again. **When** the participant sends it again on Wednesday, **then** the mark is gone. | Implemented | ADR 0202, ENR-89 | `AccommodationRequestChangeTests.AMovedClass_MarksTheRequestsMadeBefore` |
| AC-NOT-45 | **Given** a class in a room and one open request for it, **when** its trainer chooses another place, **then** the dialog recalls that there is a request to check, and the email about the move says so to the trainers who may read it. | Implemented | ADR 0202, NOT-45 | `AccommodationTests.ChoosingANewPlace_RecallsTheRequests`, `ParticipantNoticeTests.AMovedClass_IsToldToItsOnsiteParticipantsAndToBothTrainers` |
| AC-NOT-46 | **Given** a request for step-free access, **when** the trainers receive the email about a new place, **then** it names no need and no participant, in English, French and Russian. | Implemented | ADR 0202, NOT-46 | `NotificationComposerTests.AMovedClass_WithRequestsToCheck_SaysSoWithoutNamingANeed` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
