# Pauses and make-up sessions — Scheduling scenarios

## Approval and early return

[Request and approval](../business-rules/pauses-and-make-up-sessions.md#request-and-approval) · [Early return and termination](../business-rules/pauses-and-make-up-sessions.md#early-return-and-termination)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-59 | **Given** a participant enrolled in five weekly classes, **when** they ask to miss the second and third and return for the fourth, **then** nothing changes until the trainer approves. **When** the second class moves before the answer, **then** the approval is refused, nothing is saved, and the participant asks again with the new date. | Implemented | ADR 0199, ENR-67, ENR-68 | `AttendanceTest.ABreak_IsAskedAnsweredAndEndedEarly_WithTheSeatsKept`, `ParticipationBreakTests.AMovedClass_MakesTheRequestAndItsApprovalStale`, `ParticipationBreakScreenTests.AskingForABreak_ShowsEveryDate_ThenSendsTheStartsShown`, `SessionParticipantBreaksTests.AStaleAnswer_Explains_AndRefreshesTheRoster` |
| AC-ENR-60 | **Given** an approved break over two classes, **when** the participant returns after the first one began, **then** the first stays on break, the second is theirs again with the seat they had, and a second click changes nothing. | Implemented | ADR 0199, ENR-70, ENR-72 | `AttendanceTest.ABreak_IsAskedAnsweredAndEndedEarly_WithTheSeatsKept`, `ParticipationBreakServiceTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakHandlerTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakScreenTests.ReturningEarly_NamesTheClassesGivenBack` |

## Attendance and notices on break

See [ATT-33](../business-rules/attendance-and-completion.md#breaks-and-guest-attendance) for the attendance sheet.

[Request and approval](../business-rules/pauses-and-make-up-sessions.md#request-and-approval) · [Notices during a break](../business-rules/pauses-and-make-up-sessions.md#notices-during-a-break)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-17 | **Given** a participant on break for Tuesday’s class, **when** its trainer opens the sheet, **then** the participant is named on break and has no mark to take. Their record counts one class on break and no absence. | Implemented | ADR 0199, ATT-33 | `ParticipationBreakServiceTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakHandlerTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `AttendanceSheetPageTests.ParticipantsOnBreak_AreNamedWithoutAMarkToTake` |
| AC-NOT-37 | **Given** two participants of one class, one of them on break, **when** the class is a day away, **then** only the other is reminded. **When** the first returns that evening, **then** they are reminded too. | Implemented | ADR 0199, NOT-40 | `ParticipationBreakReadTests.AReminder_SkipsTheBreakWithoutSettlingIt_AndFollowsAnEarlyReturn` |

## Eligibility and repeat requests

[Eligibility and proposal](../business-rules/pauses-and-make-up-sessions.md#eligibility-and-proposal)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-61 | **Given** a participant who reported their absence from yesterday’s class and is marked absent, **when** they ask for the same training’s class of tomorrow, its trainer proposes it and they confirm, **then** they hold a place and read the way in for that date alone, pay nothing, and still have one enrollment. | Implemented | ADR 0200, ENR-74 to ENR-78, ENR-81 | `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession` |
| AC-ENR-82 | **Given** a participant who stayed away from yesterday’s class without a word, **when** they ask to make it up, **then** the request is refused and says that only an absence reported beforehand can be made up. **Given** they reported it the evening before and administration refused to excuse it, **then** they may ask. | Implemented | ADR 0207, ENR-74, ATT-29 | `MakeUpTests.Request_OfAnAbsenceNobodyReported_IsRefused`, `MakeUpTests.Request_OfAReportedAbsence_IsAcceptedWhateverItsJustification`, `AttendanceTest.AnAbsenceNobodyReported_CannotBeMadeUp` |
| AC-ENR-87 | **Given** a participant who missed a class on 1 February and its make-up class on 8 February, **when** they ask for another make-up, **then** both classes stay in My commitments. | Implemented | #422, ENR-106 | `PersonalCalendarQueryTests.AMissedMakeUpClass_StaysInTheHistory_OnceAnotherIsAskedFor`, `AttendanceTest.AMissedMakeUpClass_StaysInMyCommitments_BesideTheNextOne` |

## Reserving a place

[Capacity and calendar checks](../business-rules/pauses-and-make-up-sessions.md#capacity-and-calendar-checks) · [Eligibility and proposal](../business-rules/pauses-and-make-up-sessions.md#eligibility-and-proposal)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-62 | **Given** one seat left in the room on that date and an offer of the waiting list holding it, **when** the trainer proposes that class, **then** the proposal is refused, nothing is saved, and the member who was waiting keeps the offer. | Implemented | ADR 0200, ADR 0211, ENR-79 | `MakeUpTests.Proposal_NeverTakesAPlaceReservedForTheWaitingList`, `MakeUpPersistenceTests.AGuestAndAWaitingOffer_OnlyOneTakesTheLastPlace` |
| AC-ENR-63 | **Given** a proposal made on Monday at 10:00 for a class on Tuesday at 09:00, **when** the participant confirms on Tuesday at 08:59, **then** the place is theirs. **When** they confirm at 09:00, **then** it is refused. | Implemented | ADR 0200, ADR 0211, ENR-77 | `MakeUpTests.Proposal_HoldsThePlaceForThreeDays_AndNeverPastTheStart`, `MakeUpTests.Confirmation_AtTheStartOrForAnotherDate_ChangesNothing` |
| AC-ENR-83 | **Given** a room of ten, a minimum of five and three participants, **when** the trainer proposes a class to an absent participant, **then** one place is held for three days and six are left. **When** they do not answer in time, **then** seven are left and one of their three proposals is used. | Implemented | ADR 0211, #389, ENR-100, ENR-101, ENR-103 | `MakeUpTests.Proposal_HoldsOnePlaceOfTheRoom_UntilNobodyAnswered` |
| AC-ENR-84 | **Given** a session in a room of ten that needs ten participants, **when** the trainer proposes one of its classes as a make-up, **then** the proposal is refused, whether three or seven people are enrolled. **Given** a minimum of nine, **then** it is accepted. | Implemented | ADR 0211, #389, ENR-101 | `MakeUpTests.Proposal_InARoomAlone_LeavesTheMinimumReachable` |
| AC-ENR-85 | **Given** a hybrid session whose room is full on that date, **when** a make-up is proposed, **then** the participant follows the class remotely and no participant loses a seat. | Implemented | ADR 0211, #389, ENR-102 | `MakeUpTests.Proposal_InAFullHybridRoom_HoldsARemoteSeat` |
| AC-ENR-90 | **Given** a room of ten that needs ten participants, where ten enrolled and two left after the session was confirmed, **when** the trainer proposes one of the two free places to Toto for a make-up class, **then** the place is held for him. **Given** the same room between the close and that confirmation, **then** the proposal is refused. | Implemented | ADR 0211, #389, ENR-101 | `MakeUpTests.Proposal_AroundTheSettlement_IsHeldToTheMinimumUntilThen` |

## A changed host class

[Withdrawal and cancellation](../business-rules/pauses-and-make-up-sessions.md#withdrawal-and-cancellation)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-64 | **Given** a make-up booked for Thursday, **when** the trainer moves that class to the next Thursday, **then** the place stays held and the participant has three days to confirm the new date. **When** the trainer cancels it instead, **then** the request is open again and both are told. | Implemented | ADR 0200, ADR 0211, ENR-83 | `MakeUpReadTests.AMovedHost_AsksForAFreshConfirmation`, `MakeUpReadTests.ACanceledHost_ReopensTheRequest` |

## Guest attendance

See [ATT-34 through ATT-37](../business-rules/attendance-and-completion.md#breaks-and-guest-attendance) for the guest’s mark and its effect on the original absence.

[Eligibility and proposal](../business-rules/pauses-and-make-up-sessions.md#eligibility-and-proposal) · [Capacity and calendar checks](../business-rules/pauses-and-make-up-sessions.md#capacity-and-calendar-checks)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-18 | **Given** a guest on the sheet of a class, **when** its trainer marks them present and closes the sheet, **then** the participant’s record shows one absence and one class made up, and a second make-up of that class is refused. | Implemented | ADR 0200, ATT-34, ATT-35 | `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession` |
| AC-ATT-19 | **Given** a guest who does not come, **when** the trainer marks them absent and closes the sheet, **then** their record still shows one absence and none made up, and they may ask again. | Implemented | ADR 0200, ATT-36, ENR-82 | `MakeUpServiceTests.AMissedMakeUp_LeavesRoomForAnotherRequest`, `MakeUpHandlerTests.AMissedMakeUp_LeavesRoomForAnotherRequest` |

## Proposal and class notices

[Guest and Trainer notices](../business-rules/pauses-and-make-up-sessions.md#guest-and-trainer-notices)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-38 | **Given** a make-up proposed at 10:00, **when** the notice is delivered, **then** the participant reads the class, the kind of seat held and that they have until 10:00 three days later, in their language, and the trainer who proposed it reads nothing. | Implemented | ADR 0200, ADR 0211, NOT-41 | `EnrollmentNoticeConsumerTests.AMakeUp_IsToldToWhoeverDidNotDecideIt`, `NotificationComposerTests.AMakeUp_IsToldAtEveryStep_InTheReadersLanguage`, `NotificationComposerTests.AMakeUp_SaysWhichSeatIsHeld_WhileItWaitsForAnAnswer` |
| AC-NOT-39 | **Given** a guest of Thursday’s class, **when** it is a day away, **then** they are reminded once, with its address, and are told nothing of the next class of that session. | Implemented | ADR 0200, NOT-43 | `MakeUpReadTests.ABookedClass_IsRemindedOfOnce` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
