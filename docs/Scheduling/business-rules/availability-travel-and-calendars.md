# Availability, travel and calendars — Scheduling rules

For a trip between physical locations, start with the role the person is acting in.
A [Trainer](#travel-and-unavailability) needs the full travel interval.
A [Participant](#participant-travel) can accept a short trip after reviewing the warning.
Neither can accept [overlapping commitments](#attendance-and-teaching).

See the [acceptance scenarios](../acceptance-criteria/availability-travel-and-calendars.md)
for the boundary cases and the distinction between the personal calendar and its downloaded copy.

## Trainer calendar

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CAL-01 | There is one calendar per trainer, identified by Scheduling's `TrainerId`. | Implemented | ADR 0117, ADR 0120 | `TrainerCalendarTests.OpenFor_ATrainer_IsIdentifiedByTheTrainerAndStartsEmpty`, `SchedulingPersistenceTests.ASecondCalendarForOneTrainer_IsRefusedAsAUniquenessViolation` |
| CAL-02 | Two occurrences of the same trainer cannot overlap, even in different sessions (`TrainerCalendar.Overlap`). | Implemented | ADR 0117 | `TrainerCalendarTests.PlanningAnOccurrence_ASlotOverlappingAnOccurrenceOfAnotherSession_IsRefused`, `TrainingSessionTest.AnOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsAConflict` |
| CAL-03 | An occurrence planned in a draft already reserves its slot. | Implemented | ADR 0117 | `TrainerCalendarTests.PlanningAnOccurrence_AFreeSlot_CommitsTheTrainer`, `TrainingSessionApplicationServiceTests.PlanOccurrence_AddsTheOccurrence_AndCommitsTheTrainer` |
| CAL-04 | Planning, moving, removing or rescheduling an occurrence changes the session and the calendar together, through `TrainingSessionPlanningDomainService`; canceling or discarding a session frees its hours the same way. | Implemented | ADR 0117 | `SessionAndCalendarRules.TheTrainersCalendar_ChangesOnlyThroughThePlanningService`, `SessionAndCalendarRules.EveryChangeThePlanningServiceMakes_IsMadeByNothingElse`, `TrainingSessionPlanningDomainServiceTests.RescheduleOccurrence_Accepted_MovesTheTrainersCommitmentWithTheOccurrence` |
| CAL-05 | The calendar drops ended commitments once they no longer affect travel. The history stays in the sessions. | Implemented | ADR 0117 | `TrainerCalendarTests.AWrite_DropsTheCommitmentsThatHaveEndedAndKeepsTheOneUnderWay`, `TravelAndUnavailabilityTests.Cleanup_KeepsTheLastPlaceWhileItCanStillPreventTravel` |
| CAL-06 | Two concurrent writers of the same calendar cannot both commit the same slot while ignoring the other's version change. | Implemented | ADR 0114 | `SchedulingPersistenceTests.TwoReservationsOfOneCalendar_TheSecondLosesTheRace`, `TrainerCalendarRepositoryTests.ACalendarChangedUnderTheUnitOfWork_IsAConcurrencyConflict`, `TrainingSessionTest.TwoOccurrences_TakingTheSameSlotAtOnce_LetExactlyOneThrough` |
| CAL-07 | A calendar holds one commitment per occurrence: reserving an occurrence it already holds is refused (`TrainerCalendar.AlreadyReserved`), whichever session asks. | Implemented | ADR 0117 | `TrainerCalendarTests.PlanningAnOccurrence_AnIdentifierAnotherSessionAlreadyCommittedTheTrainerTo_IsRefused` |

## Attendance and teaching

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| USR-17 | Check every dated occurrence against the member’s confirmed attendance and assigned teaching across published sessions. Refuse overlaps at enrollment, offer acceptance, publication and acceptance of cover. A draft reserves trainer time under CAL-03 but creates no cross-role commitment. A later move preserves seats and privately warns affected participants. Screens name the day and hours of the other class in Brussels time and in the reader’s language. | Implemented | #311, CAL-02, ENR-03 | `MemberCommitmentsTests.Check_RejectsOverlapOnTheSecondDay`, `ProblemDetailsMessagesTests.Read_ACommitmentConflict_SaysTheHoursInBrusselsTime`, `TrainerReplacementChangeTests.AConflictingEnrollment_PreventsTemporaryTeaching`, `SessionNoticeConsumerTests.AMovedDay_IsWrittenToEveryParticipant_WithBothSchedules` |
| USR-18 | Adding an occurrence to a published session, alone or in a repeated selection, or changing the time of one of its occurrences is refused when its trainer attends an occurrence of another session at that time, as at publication (USR-17). They choose another time, or leave that session first. | Implemented | #426, USR-17 | `MemberCommitmentsTests.CheckSelection_ReportsEveryConflictAtItsPosition`, `TrainingSessionApplicationServiceTests.AddOccurrences_WhileTheTrainerAttendsAnotherSession_ReportsEachDateAndAddsNone`, `TrainingSessionApplicationServiceTests.ChangeOccurrenceSchedule_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedClassWhereItWas`, `TrainingOccurrenceChangeCommandHandlerTests.AddOccurrences_WhileTheTrainerAttendsAnotherSession_ReportsEachDateAndAddsNone`, `TrainingOccurrenceChangeCommandHandlerTests.ChangeOccurrenceSchedule_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedClassWhereItWas`, `SchedulingPersistenceTests.AnEnrollmentThatComesFirst_RefusesTheClassThatWaitedForIt` |

## Travel and unavailability

[ADR 0176](../../adr/0176-check-travel-and-unavailability-on-the-trainers-calendar.md)
and [ADR 0178](../../adr/0178-keep-unavailability-on-the-trainers-own-calendar.md)
cover the two kinds of calendar entries. Two occurrences can touch at the same
address. Onsite and hybrid delivery use the physical address. Remote teaching
uses time but adds no destination. A draft can reserve time before the trainer
sets delivery. Setting or changing delivery and publishing the session also check
the calendar.

The trainer enters a start and an exclusive end in Brussels time. The calendar
shows the affected occurrences until their overlap ends or the trainer resolves
it. Each declaration uses the version the trainer read. Ended declarations
disappear from the screen. A successful declaration or reservation removes expired
entries, and deleting the trainer clears all private periods even without a session.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CAL-08 | Allow at least 60 minutes for travel when the trainer must change locations between occurrences, including across sessions. An occurrence held elsewhere counts at its own place (SES-29). | Implemented | #257, ADR 0176, ADR 0178 | `TravelAndUnavailabilityTests.TravelBetweenPlaces_RequiresAnHourInEitherOrder`, `TravelAndUnavailabilityTests.InsertingRemoteTeaching_SubtractsTheTeachingTimeFromTheTrip`, `TravelAndUnavailabilityTests.ChangingDelivery_RechecksAllPlacesBeforeChangingEitherAggregate` |
| CAL-09 | A trainer can declare an interval of unavailability even when it overlaps a commitment. Block new occurrences and moves into the interval. | Implemented | #257, ADR 0176, ADR 0178 | `TravelAndUnavailabilityTests.Unavailability_ProtectsTheOpenIntervalOnPlanningAndMoving`, `TravelAndUnavailabilityTests.RepeatedDates_RecheckTravelAndAvailabilityBeforeSavingAnything`, `TravelAndUnavailabilityTests.Rescheduling_RefusesABlockedDestinationWithoutAddingHistory` |
| CAL-10 | Flag every overlapping occurrence for the trainer to reschedule. Preserve the existing commitment, session and enrollments. Declaring unavailability triggers neither automatic cancellation nor a participant notice. A subsequent reschedule follows the usual notice rules. | Implemented | #257, ADR 0176, ADR 0178 | `TrainerCalendarTest.DeclaringUnavailability_FlagsTheExistingOccurrenceAndBlocksNewReservations`, `TrainerCalendarTests.BlockingTime_SendsOnlyThePeriodAndRevealsEveryConflict` |
| CAL-11 | Keep medical evidence outside TrainingHub. The trainer hands the certificate to reception. Participants receive no explanation of the trainer's personal circumstances. | Implemented | #257, ADR 0176, ADR 0178 | `TrainerCalendarTests.BlockingTime_SendsOnlyThePeriodAndRevealsEveryConflict` |

## Participant travel

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ENR-60 | Before enrolling, accepting an invitation or switching onsite, check the preceding and following appointments for each affected date. Include confirmed seats as held on that date and teaching assignments, including replacements, in published sessions. Ignore canceled and undated classes. An overlap is binding (USR-17). For different complete physical addresses less than 60 minutes apart, privately show both venues and cities as available, Brussels times, gap and allowance. Proceed only after the participant accepts the current warning. Backing out changes no seat, invitation or notification. Remote appointments and missing addresses require no estimate. | Implemented | #316, ADR 0128, ADR 0142 | `MemberCommitmentsTests.CheckAttendance_ShortTrips_RequireTheCurrentWarning`, `MemberCommitmentsTests.CheckAttendance_EnoughTimeSameAddressOrRemote_NoWarning`, `WaitingListTests.ShortTrip_LeavesOfferAndRemoteSeatIntactUntilAcknowledged`, `EnrollmentHandlerTests.Enroll_ShortTrip_StoresOnlyAfterAcceptance`, `EnrollmentApplicationServiceTests.Enroll_ShortTrip_RequiresAcknowledgment` |

## My commitments

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CAL-12 | My commitments combines the member’s confirmed attendance and assigned teaching in published sessions and retains visible history. Use the actual teacher and seat on that date. Flag overlapping appointments across roles. Flag separately two consecutive appointments held at different addresses less than 60 minutes apart, under the rule of ENR-60 and at the venue of each date (SES-29). Name neither address. A postponed class awaiting a date has no appointment time. A canceled class and one the member declined are no longer theirs (CAN-07, ENR-65). One missed on break stays, marked so (ENR-70). A class booked to make up another is shown, marked so (ENR-80). Once given, it stays in the history like any other when its session is completed or canceled, until the enrollment it belongs to leaves the history (RET-01). When that enrollment ends, it keeps a make-up class that had started by then, and loses one moved to a later date. Exclude offers, invitations and private unavailability. | Implemented | #317, ENR-42 | `PersonalCalendarQueryTests.BothRoles_ShareOneOrderAndKeepTheirEffectiveSeatsAcrossPages`, `PersonalCalendarQueryTests.Cancellation_KeepsOnlyEarlierAppointmentsOfTheCaller`, `PersonalCalendarQueryTests.AShortTrip_IsFlaggedApartFromOverlaps_FromTheReplacementVenue`, `PersonalCalendarQueryTests.AMakeUpClassGiven_StaysInTheHistory`, `PersonalCalendarQueryTests.AMakeUpClassMovedPastADeparture_IsNoLongerTheirs`, `PersonalCalendarQueryTests.AMakeUpClass_ExpiresWithItsEnrollment`, `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession`, `PersonalCalendarTests.ShortTripsAreShownApartFromOverlaps`, `PersonalCalendarTests.AClassOnBreak_StaysInTheCalendar_MarkedSo`, `PersonalCalendarTests.AMakeUpClass_IsMarkedSo_AndLeadsToItsEnrollment` |

## Calendar downloads

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CAL-13 | A signed-in member can download My commitments as a calendar file. It holds the commitments of CAL-12, theirs alone, over the whole period the screen keeps, whatever page or filter is shown, a class booked to make up another included (ENR-80). Without a commitment, present or former, there is no file. | Implemented | #361, ADR 0201 | `PersonalCalendarExportTests.HeldCommitments_AreTheOnesTheCalendarShows`, `PersonalCalendarExportTests.AMakeUpClass_IsHeldOnceBooked_AndCorrectedOnceLost`, `PersonalCalendarExportTests.AMakeUpClassGiven_StaysHeld_AsTheCalendarShows`, `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession`, `PersonalCalendarExportTests.NothingIsExported_WithoutAVisibleEnrollment`, `AttendanceTest.CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn`, `PersonalCalendarTests.ExportSaysWhenThereIsNothingAndWhenItFailed` |
| CAL-14 | Write one appointment for each class and role, at its exact instant whatever the clocks do. Name the training, the role, the mode of delivery and, for a class held in a room, its city. Use the language the member reads. | Implemented | #361, ADR 0201 | `CommitmentCalendarFileTests.AHeldClass_IsAConfirmedAppointment`, `CommitmentCalendarFileTests.EachRole_HasItsOwnIdentifier`, `CommitmentCalendarFileTests.EveryInstant_IsWrittenInUtc`, `CommitmentCalendarFileTests.TheWords_FollowTheLanguageOfTheRequest` |
| CAL-15 | Importing a later file updates the classes of an earlier one instead of adding them again. A class keeps its identifier through a move, a postponement and a second enrollment, and the latest file always prevails. | Implemented | #361, ADR 0201 | `CommitmentCalendarFileTests.AMovedClass_KeepsItsIdentifier_UnderAHigherSequence`, `PersonalCalendarExportTests.APostponedClass_AwaitsItsDate_ThenIsHeldAgainUnderTheSameIdentity`, `PersonalCalendarExportTests.AWithdrawal_GivesTheClassUp_UntilTheMemberEnrollsAgain` |
| CAL-16 | Mark as canceled, at its former slot, a class that was canceled or postponed without a date, or that the member declined, withdrew from or no longer teaches. The same goes for a class of another session they had confirmed to make up a missed one, and then gave up or lost, even to a new date they have not confirmed. That slot keeps nobody busy. A class canceled before the member enrolled was never theirs and stays out, and so does one only proposed to them. | Implemented | #361, ADR 0200, ADR 0201 | `CommitmentCalendarFileTests.AFormerSlot_IsNoAppointment`, `PersonalCalendarExportTests.ACanceledClass_IsCanceledForEveryoneItWasPromisedTo`, `PersonalCalendarExportTests.ACanceledSession_KeepsOnlyWhatWasGiven`, `PersonalCalendarExportTests.ADeclinedClass_IsGivenUp_AndTheOtherIsHeld`, `PersonalCalendarExportTests.AReplacedTrainer_GivesTheClassUp_AndSoDoesTheColleagueOncePostponed`, `PersonalCalendarExportTests.AClassGivenBack_IsHeldByItsTrainerAgain`, `PersonalCalendarExportTests.AMakeUpClass_IsHeldOnceBooked_AndCorrectedOnceLost`, `PersonalCalendarExportTests.AMakeUpClassMovedPastADeparture_IsGivenUp` |
| CAL-17 | Keep out of the file the remote link, the address, the access instructions, every name and email address, and every note. The member finds the way in on TrainingHub. | Implemented | #361, ADR 0201 | `CommitmentCalendarFileTests.TheFile_NamesNobody`, `CommitmentCalendarFileTests.TheDescription_SaysTheRoleAndTheMode`, `AttendanceTest.CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn` |
| CAL-18 | The file is a copy. TrainingHub keeps no trace of it, offers no address a calendar could read by itself and imports no external calendar. A later change reaches the copy only when the member downloads and imports the file again, and the screen says so. | Implemented | #361, ADR 0201 | `PersonalCalendarTests.ExportHandsTheFileToTheBrowser` |
| CAL-19 | A class missed on break (ENR-70) stays in the file as a confirmed class whose title says the participant is on break, and its slot keeps nobody busy. Leave its city and mode out. An early return makes it an ordinary appointment again in the next file, under the same identifier. | Implemented | #361, ADR 0199, ADR 0201 | `CommitmentCalendarFileTests.AClassOnBreak_StaysReadable_AndKeepsNobodyBusy`, `PersonalCalendarExportTests.AClassOnBreak_IsMarkedSo_UntilTheEarlyReturn` |

[All Scheduling rules](../05-business-rules.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
