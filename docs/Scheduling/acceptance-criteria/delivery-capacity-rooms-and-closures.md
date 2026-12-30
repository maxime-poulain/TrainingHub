# Delivery, capacity, rooms and closures — Scheduling scenarios

## Delivery modes

[DEL-01 through DEL-04 and DEL-17](../business-rules/delivery-capacity-rooms-and-closures.md#delivery-modes-and-places) specify which settings each mode requires.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-DEL-01 | **Given** the Hybrid mode, **when** the configuration lacks the place, the room's capacity or the remote room, **then** the configuration is refused. | Implemented | — | `DeliveryConfigurationTests.Create_APartTheModeNeedsAndDoesNotGet_IsRefusedOncePerMissingPart` |

## Capacity and occupancy

[DEL-05 through DEL-09](../business-rules/delivery-capacity-rooms-and-closures.md#capacity-and-occupancy) separate onsite capacity from remote attendance. See also [SES-19](../business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment) for changes after enrollment.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-DEL-02 | **Given** the Hybrid mode, **when** every seat in the room is taken, **then** a remote enrollment is still accepted and is not refused as though the session were full. | Implemented | ADR 0127, ADR 0141, #179 | `TrainingSessionSeatTests.ReserveSeat_AFullRoom_IsRefusedWhileTheRemoteRoomStillSeats` |
| AC-DEL-03 | **Given** a session with more seats taken in its room than a proposed capacity, **when** the trainer lowers the room's capacity to it, **then** the change is refused with `TrainingSession.CapacityBelowOccupancy`. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken` |
| AC-DEL-05 | **Given** a session with seats taken, **when** the trainer lowers the room's capacity below the seats taken in it, **then** it is refused; **when** the trainer raises it, **then** it is accepted. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken`, `EnrollmentTest.AfterAnEnrollment_TheRoomGrowsAndTheRemoteRoomChanges_AndThePlaceStays` |
| AC-DEL-06 | **Given** a session held in a room alone, **when** its minimum number of participants would exceed the room's capacity, whichever of the two is set first, **then** the change is refused with `TrainingSession.MinimumAboveCapacity`; **given** an occurrence held in a smaller room, **when** the minimum is set above that room's capacity, **then** the change is refused the same way; **given** a session with a remote room, **then** the minimum is not bounded. | Implemented | ADR 0141, #382 | `TrainingSessionDraftTests.ChangeMinimumParticipants_MoreThanTheRoomSeats_IsRefused`, `TrainingSessionDraftTests.ChangeMinimumParticipants_WithARemoteRoom_IsNotBoundedByTheRoom`, `TrainingSessionDraftTests.ChangeDelivery_FewerSeatsThanTheMinimum_IsRefused`, `OccurrenceVenueChangeTests.ChangeMinimumParticipants_AboveAReplacementRoom_IsRefusedWithoutAnyChange`, `OccurrenceVenueChangeTests.ChangeMinimumParticipants_WithARemoteRoom_IsNotBoundedByAReplacementRoom`, `TrainingSessionApplicationServiceTests.ChangeMinimumParticipants_AboveTheSeatsOffered_IsRefused` |

## Joining details

[DEL-11, DEL-13 and DEL-14](../business-rules/delivery-capacity-rooms-and-closures.md#joining-details) govern what an enrolled Member can read and what the confirmation includes.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-DEL-07 | **Given** a session on site and a member enrolled in it, **when** they open "My enrollments", **then** they read the place's name, its full address and how to get in. | Implemented | ADR 0138 | `EnrollmentsTests.AnOnsiteSeat_ReadsThePlaceAndHowToGetIn`, `EnrollmentTest.AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn` |
| AC-DEL-08 | **Given** a hybrid session, **when** a participant in the remote room opens "My enrollments", **then** they are offered the remote room and its instructions, and not the address; a participant in the room reads the reverse. | Implemented | ADR 0138 | `EnrollmentsTests.ARemoteSeat_OffersTheRemoteRoom`, `SessionAccessTests.ARemoteSeat_ReadsTheRemoteRoomAlone`, `SessionAccessTests.AnOnsiteSeat_ReadsThePlaceAlone` |
| AC-DEL-09 | **Given** a member who withdrew, or whose session was canceled, **when** they open "My enrollments", **then** they read no access at all. | Implemented | ADR 0138 | `EnrollmentsTests.NoAccess_ShowsTheCityAlone`, `SessionAccessTests.AnEnrollmentThatNoLongerTakesPart_ReadsNothing` |
| AC-DEL-10 | **Given** a member who takes a seat in the remote room, **when** their confirmation is composed, **then** it carries the remote room's address and what to know before joining. | Implemented | ADR 0138 | `NotificationComposerTests.EnrollmentConfirmed_SaysTheSeatAndHowToWithdraw` |

## Remote access changes

Check [SES-17, SES-19 and SES-20](../business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment) for changes after the first seat is taken. [DEL-12 and NOT-19](../business-rules/delivery-capacity-rooms-and-closures.md#remote-access-changes) determine when to announce a change and who receives it.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-DEL-04 | **Given** a session in which a first seat has been taken, **when** the trainer changes the remote room's address, **then** the change is accepted as long as the mode and the place stay the same and no capacity falls below its occupancy. | Implemented | — | `TrainingSessionSeatTests.AfterTheFirstEnrollment_TheAddressOfTheRemoteRoomMayStillChange`, `TrainingSessionSeatTests.TheFirstEnrollment_FreezesTheDeliveryModeAndThePlace`, `EnrollmentTest.AfterAnEnrollment_TheRoomGrowsAndTheRemoteRoomChanges_AndThePlaceStays` |
| AC-NOT-13 | **Given** a published session with a participant in its remote room, **when** the trainer changes the room's address or its instructions, **then** that participant is emailed the new address and instructions, in their language. | Implemented | ADR 0139 | `TrainingSessionEventTests.ChangeDelivery_ANewRemoteRoomAfterTheFirstSeat_IsAnnounced`, `RemoteRoomNoticeConsumerTests.AChangedRoom_IsWrittenToEachRemoteParticipant` |
| AC-NOT-14 | **Given** a hybrid session, **when** its remote room changes, **then** a participant on site and a participant who gave back their remote seat are not written to. | Implemented | ADR 0139 | `ParticipantAccountQueryTests.TheRemoteRoom_IsTheConfirmedRemoteSeats` |
| AC-NOT-15 | **Given** a session nobody has joined, or a draft, **when** its remote room changes, **then** nothing is announced; **given** a session with a seat taken, **when** only a capacity changes, **then** nothing is announced either. | Implemented | ADR 0139 | `TrainingSessionEventTests.ChangeDelivery_ANewRemoteRoomBeforeTheFirstSeat_AnnouncesNothing`, `TrainingSessionEventTests.ChangeDelivery_TheSameRemoteRoom_AnnouncesNothing` |
| AC-NOT-16 | **Given** a session whose last occurrence has ended, **when** its remote room changes, **then** the change is kept and nobody is written to. | Implemented | ADR 0139 | `RemoteRoomNoticeConsumerTests.NoRoomLeftToJoin_WritesToNobody` |

## Room bookings and venue changes

[SES-28, SES-29, ENR-63 and NOT-30](../business-rules/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes) cover concurrent room use, the option to join remotely and the recipients of a venue change notice.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-14 | **Given** a session using room A from 09:00 to 11:00, **when** another trainer requests A from 10:30 to noon, **then** Scheduling refuses without identifying the other trainer or participants. Room B in the same building is available. Another class may use A from 11:00. | Implemented | SES-28 | `RoomCodeTests.AdjacentDatesFitButOneOverlapRefusesTheSelection`, `SessionDescriptionTests.ARefusedRoomChange_LeavesTheCodeAvailableForCorrection`, `TrainerReplacementsTests.ABookedRoom_LeavesTheInvitationOpenWithTheRefusal` |
| AC-SES-15 | **Given** a published session of two days in Brussels with a participant due in the room, **when** its trainer moves the first day to another address an hour before it starts, **then** the participant reads the new address for that day and the usual one for the second, and may follow the first day remotely. | Implemented | ADR 0195, SES-29, ENR-63 | `AttendanceTest.ADayHeldElsewhere_GivesItsOwnAddress_AndLeavesTheOthersInPlace`, `OccurrenceVenueChangeTests.ChangeSeat_ToRemoteOnAMovedClass_IsAllowedUntilItStarts` |
| AC-NOT-27 | **Given** a hybrid session, **when** one occurrence is moved to another place, **then** the participants due onsite for that occurrence are told at once, with its address. Those joining remotely are not. | Implemented | #258, #313, NOT-30 | `ParticipantNoticeTests.AMovedClass_IsToldToItsOnsiteParticipantsAndToBothTrainers`, `ParticipantAccountQueryTests.AMovedClass_ReachesItsOnsiteParticipantsWhileItIsTheLatestMove` |

## Room closures

[SES-30 through SES-34 and NOT-51](../business-rules/delivery-capacity-rooms-and-closures.md#room-closures) cover closing and reopening rooms, conflicting bookings and the notice to the Trainer.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-16 | **Given** a class booked in `BRU-1`, **when** an administrator closes `BRU-1` and `BRU-2` that day, **then** the closure shows their name and that class, which stays where it is, and its trainer cannot move it to `BRU-2`. | Implemented | ADR 0205, SES-30, SES-31, SES-32 | `RoomClosureTest.AClosedRoom_ShowsItsBookings_AndRefusesNewOnesUntilReopened` |
| AC-SES-17 | **Given** the same closure, **when** the administrator reopens the rooms, **then** the trainer can book `BRU-2`, and a second reopening is refused. | Implemented | ADR 0205, SES-33 | `RoomClosureTest.AClosedRoom_ShowsItsBookings_AndRefusesNewOnesUntilReopened` |
| AC-SES-18 | **Given** a trainer who is moving a class to a room, **when** an administrator closes that room at the same moment, **then** either the closure shows the class or the move is refused. | Implemented | ADR 0205, SES-34 | `RoomClosurePersistenceTests.ABookingThatComesFirst_IsFoundByTheClosureThatWaitedForIt`, `RoomClosurePersistenceTests.AClosureThatComesFirst_RefusesTheBookingThatWaitedForIt` |
| AC-NOT-51 | **Given** a trainer with a class booked in a room, **when** an administrator closes that room, **then** the trainer is emailed that class and the closed days, without the reason. | Implemented | ADR 0205, #360 | `RoomClosureTest.AClosedRoom_ShowsItsBookings_AndRefusesNewOnesUntilReopened` |

## Return to draft after a replacement request

[SES-35](../business-rules/trainer-replacement-and-continuity.md#requests-and-returns) distinguishes a declined request from one that still awaits an answer.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-19 | **Given** a published session nobody ever enrolled in, whose trainer asked a colleague to teach one occurrence, **when** the colleague declines, **then** the trainer may take the session back to draft. **Given** a request still awaiting an answer, **then** they may not. | Implemented | #425, SES-35 | `TrainingSessionTest.ASessionWhoseColleagueDeclined_ReturnsToDraft_ButNotWhileTheyMayAnswer`, `TrainerReplacementTests.Unpublish_AfterAnEndedRequest_GivesTheClassBackToItsTrainer`, `TrainerReplacementTests.LiveArrangement_BlocksTheReturnToDraftTheScheduleAndThePlace` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
