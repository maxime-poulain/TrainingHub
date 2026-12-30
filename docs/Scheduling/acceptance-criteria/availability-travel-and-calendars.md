# Availability, travel and calendars — Scheduling scenarios

## Calendar reservations

[CAL-02 and CAL-05](../business-rules/availability-travel-and-calendars.md#trainer-calendar) cover adjacent slots and the removal of ended commitments.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-06 | **Given** two slots with no required trip or unavailability, **when** one ends exactly as the other starts, **then** both are accepted; **when** they strictly overlap, **then** the second is refused. | Implemented | — | `OccurrenceScheduleTests.Overlaps_OneScheduleEndingAsTheOtherStarts_IsFalse`, `TrainingSessionDraftTests.PlanOccurrence_ASlotStartingAsAnotherEnds_IsAccepted`, `TrainerCalendarTests.PlanningAnOccurrence_ASlotStartingAsAnotherSessionsEnds_IsAccepted` |
| AC-SES-07 | **Given** a trainer's calendar holding commitments that have already ended, **when** a reservation is refused after those commitments were dropped, **then** no active commitment is changed; dropping the ended ones is allowed, because it is not committed and decides nothing. | Implemented | ADR 0117 | `TrainerCalendarTests.AWrite_DropsTheCommitmentsThatHaveEndedAndKeepsTheOneUnderWay`, `TrainerCalendarTests.MovingAnOccurrence_ASlotTakenByAnotherSession_IsRefusedAndTheTrainerStaysCommittedWhereTheyWere` |

## Attendance and teaching

[USR-17 and USR-18](../business-rules/availability-travel-and-calendars.md#attendance-and-teaching) apply when the same person attends one Session and teaches another, or confirms two places.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-09 | **Given** a remote class ending at 11:00, **when** the member accepts another class starting at 10:30, **then** the conflict prevents confirmation. An 11:00 start fits. A waiting list offer keeps its expiry after a refusal. Concurrent confirmations cannot reserve the same member twice. | Implemented | USR-17 | `MemberCommitmentsTests.Check_AllowsAdjacentAppointments`, `EnrollmentTest.WaitingList_RechecksCommitmentsOnlyAtAcceptance`, `EnrollmentTest.ConcurrentEnrollments_CommitOnlyOneOverlappingSeat` |
| AC-USR-10 | **Given** a trainer who attends another trainer’s occurrence on Tuesday from 14:00 to 16:00, **when** they add an occurrence to their own published session on Tuesday at 14:00, **then** it is refused and nothing changes. **When** they add it at 16:00 in the same place, **then** it is accepted. | Implemented | #426, USR-18 | `TrainingSessionApplicationServiceTests.PlanOccurrence_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedSessionAsItWas`, `TrainingOccurrenceChangeCommandHandlerTests.PlanOccurrence_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedSessionAsItWas`, `EnrollmentTest.ATrainer_NeverPutsAPublishedClassOnTheHoursTheyAttend` |

## Trainer travel and unavailability

[CAL-08 through CAL-11](../business-rules/availability-travel-and-calendars.md#travel-and-unavailability) distinguish a new reservation from an existing commitment affected by a declaration.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAL-01 | **Given** a class ending at noon and travel to another location, **when** the trainer starts the next class at 12:59, **then** the gap is too short. 13:00 meets the travel rule. | Implemented | #257, ADR 0176, ADR 0178 | `TrainerCalendarTest.ASecondLocation_RequiresSixtyMinutes_AndARefusalReservesNothing` |
| AC-CAL-02 | **Given** an occurrence on Tuesday from 09:00 to noon, **when** its trainer declares Tuesday unavailable, **then** the declaration succeeds, the occurrence stays scheduled and is flagged for rescheduling, and a new Tuesday afternoon occurrence is refused. | Implemented | #257, ADR 0176, ADR 0178 | `TrainerCalendarTest.DeclaringUnavailability_FlagsTheExistingOccurrenceAndBlocksNewReservations` |

## Participant travel

[ENR-60](../business-rules/availability-travel-and-calendars.md#participant-travel) allows confirmation of a short trip. [USR-17](../business-rules/availability-travel-and-calendars.md#attendance-and-teaching) still blocks an overlap.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-55 | **Given** a class ending in Charleroi at noon, **when** the member requests an onsite seat in Brussels at 12:15, **then** show 15 minutes available against 60 recommended. The member can confirm or go back. A changed trip requires a fresh decision. Starting at 13:00, staying at the same address or following remotely needs no warning. | Implemented | ENR-60 | `EnrollmentTest.ShortTrip_RequiresAcknowledgmentBeforeTakingTheSeat`, `EnrollDialogTests.TravelWarning_AsksBeforeRetrying`, `WaitingListTests.TravelWarning_AcceptanceRetriesTheSameOffer`, `EnrollmentsTests.TravelWarning_BackingOutKeepsTheRemoteSeat`, `MemberCommitmentsTests.CheckAttendance_EnoughTimeSameAddressOrRemote_NoWarning` |

## My commitments

[CAL-12](../business-rules/availability-travel-and-calendars.md#my-commitments) distinguishes an overlap from a short trip when a class moves or loses its date.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAL-03 | **Given** overlapping attendance and teaching, **when** one class loses its date, **then** the next read shows that class once under pending dates and clears the overlap. Filter dated entries by role and inclusive Brussels dates. Pending entries follow the role filter alone. | Implemented | CAL-12 | `PersonalCalendarQueryTests.BothRoles_ShareOneOrderAndKeepTheirEffectiveSeatsAcrossPages`, `PersonalCalendarTests.FilteringUsesLocalDaysAndKeepsUndatedCommitments` |
| AC-CAL-04 | **Given** a class attended onsite and one taught 59 minutes later in the same building, **when** the first is moved to a replacement venue, **then** both are flagged as a short trip and neither as an overlap. With 60 minutes between them, or once the first is followed remotely, neither is flagged. | Implemented | CAL-12, ENR-60, ADR 0195 | `PersonalCalendarQueryTests.AShortTrip_IsFlaggedApartFromOverlaps_FromTheReplacementVenue`, `PersonalCalendarTests.ShortTripsAreShownApartFromOverlaps` |

## Calendar downloads

[CAL-13 through CAL-18](../business-rules/availability-travel-and-calendars.md#calendar-downloads) govern who can download the file, what it contains and how a later copy updates appointments.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-CAL-05 | **Given** a member who attends one class and teaches another, **when** they download the file, **then** it holds those two classes and nobody else's. A visitor is asked to sign in, and a member without any class receives no file. | Implemented | CAL-13, ADR 0201 | `PersonalCalendarExportTests.HeldCommitments_AreTheOnesTheCalendarShows`, `AttendanceTest.CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn` |
| AC-CAL-06 | **Given** a file downloaded before a class moved, **when** the member downloads it again, **then** the class has the same identifier, a higher sequence and its new time, and appears once. | Implemented | CAL-15, ADR 0201 | `CommitmentCalendarFileTests.AMovedClass_KeepsItsIdentifier_UnderAHigherSequence`, `AttendanceTest.CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn` |
| AC-CAL-07 | **Given** a session canceled after its participant enrolled, **when** they download the file in French, **then** the class is marked as canceled at its former slot, its title starts with “Annulé” and it keeps nobody busy. | Implemented | CAL-14, CAL-16, ADR 0201 | `AttendanceTest.CalendarExport_CancelsACanceledClass_InTheMembersLanguage` |
| AC-CAL-08 | **Given** a participant who declined the second of two classes, **when** they download the file, **then** the first is an appointment and the second is marked as canceled. | Implemented | CAL-16, ENR-65, ADR 0201 | `PersonalCalendarExportTests.ADeclinedClass_IsGivenUp_AndTheOtherIsHeld` |
| AC-CAL-09 | **Given** a class followed remotely, **when** the participant downloads the file, **then** it says the class is remote and holds no link. | Implemented | CAL-17, ADR 0201 | `AttendanceTest.CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn`, `CommitmentCalendarFileTests.TheDescription_SaysTheRoleAndTheMode` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
