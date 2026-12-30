# Attendance and completion — Scheduling scenarios

## Taking attendance

[Opening a sheet](../business-rules/attendance-and-completion.md#opening-a-sheet) · [Marks and recorded time](../business-rules/attendance-and-completion.md#marks-and-recorded-time)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-01 | **Given** an enrollment in a session with several occurrences, **when** attendance is recorded, **then** it refers to one given occurrence; an enrollment that held no seat for that occurrence is refused (`AttendanceSheet.UnknownParticipant`). | Implemented | ADR 0145 | `AttendanceSheetTests.RecordMark_ForAnEnrollmentNotOnTheSheet_IsRefused`, `AttendanceSheetTests.RecordMark_OnceTheDayStarted_ReplacesWhatWasRecorded` |
| AC-ATT-03 | **Given** a published session with an occurrence that has not started, **when** its trainer takes the sheet, **then** it is refused; **given** it has started, **then** the marks are recorded. | Implemented | ADR 0145 | `AttendanceSheetTests.Open_BeforeTheDayStarted_IsRefused`, `AttendanceSheetTests.RecordMark_OnceTheDayStarted_ReplacesWhatWasRecorded`, `AttendanceTest.ADayThatHasNotStarted_HasNoSheetToOpen`, `AttendanceTest.ADayItsTrainerTakes_IsMarkedThenClosed_AndKeepsItsOutcome` |

## Changing a mark

[Marks and recorded time](../business-rules/attendance-and-completion.md#marks-and-recorded-time) · [Corrections and observations](../business-rules/attendance-and-completion.md#corrections-and-observations)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-02 | **Given** a recorded mark, **when** the trainer corrects it within the window, **then** the sheet keeps both values, the author and the instant and shows the change with the author's role. | Implemented | ATT-05, ATT-26, ADR 0168 | `AttendanceTest.CorrectingAttendanceKeepsPrivateHistoryAndRecomputesEligibility`, `AttendanceSheetRepositoryTests.LegacyEntryKeepsItsFirstCorrectionAndPrivateObservations` |
| AC-ATT-07 | **Given** a mark recorded as `Absent`, **when** an administrator replaces it by `Present` with a reason, **then** the previous mark, the new one, the author, the instant and the reason are kept; **given** a mark `NotRecorded`, **then** the replacement is refused. | Implemented | ADR 0146, ADR 0169 | `AttendanceTest.AdministratorCorrectsOnlyRecordedMarksWithAPrivateReason` |
| AC-ATT-14 | **Given** a participant marked Absent on Tuesday, **when** they request Present, **then** only administration can decide. Refusing preserves Absent and permits a timely appeal. Approving with a private reason updates the statement. A concurrent change requires reloading the mark and its correction count, even if the mark returns to Absent. | Implemented | ATT-31, ENR-51 | `AttendanceServiceTests.Review_OnlyAdministrationCanChangeTheEvidence`, `AttendanceSheetHandlerTests.Review_RejectsStaleEvidenceAndAllowsAppeal`, `AttendanceTest.PrivateReviewRefreshesOnlyTheOwnersStatement`, `AttendanceStatementTests.OwnerCanRequestReviewOrAppeal`, `AttendanceReviewsTests.Review_DecidesOnlyTheDisplayedRequest` |
| AC-ATT-16 | **Given** a participant with no mark who requested Present, **when** the trainer’s seven days are over and an administrator accepts with a private reason, **then** the sheet records Present with the administrator and the instant, and the statement counts it. One instant earlier the approval is refused and the trainer still owns the first mark. A stale decision returns 409 and leaves the request pending. Without a pending request, administration cannot supply the mark. | Implemented | ATT-13, ATT-26, ATT-31, ADR 0198 | `AttendanceSheetTests.AttendanceReview_MissingMarkAfterTheRecordingWindow_IsSuppliedByAdministration`, `AttendanceServiceTests.Review_AfterTheRecordingWindow_SuppliesTheMissingMark`, `AttendanceSheetHandlerTests.Review_AfterTheRecordingWindow_SuppliesTheMissingMark`, `AttendanceReviewsTests.Review_MissingMarkAfterTheRecordingWindow_IsRecordedWithAReason`, `AttendanceTest.PrivateReviewSuppliesAMissingMarkOnlyAfterTheTrainersWindow` |

## Support and reported absences

[Corrections and observations](../business-rules/attendance-and-completion.md#corrections-and-observations) · [Absence reports and justification](../business-rules/attendance-and-completion.md#absence-reports-and-justification)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-11 | **Given** one recorded absence and one unknown mark, **when** a trainer reads the second sheet, **then** there is no prompt. Recording a second absence on a day confirmed given shows one prompt. Reopening the sheet or recording a third absence adds none. Correcting either absence to present clears the prompt if only one absence remains. | Implemented | ATT-28 | `AttendanceSheetTests.OnlyOneSheetOffersSupportWhileTheEvidenceIsRetained`, `AttendanceSheetPageTests.CorrectingAnAbsenceClearsTheSupportPrompt`, `AttendanceTest.CorrectingOneDayDoesNotCreateRepeatedAbsences` |
| AC-ATT-12 | **Given** a participant who reports a Thursday absence on Monday, **when** they ask for justification, **then** administration can decide the request. The assigned trainer sees only the declaration and can still mark the participant Present on Thursday. | Implemented | ATT-29, ATT-30 | `AbsenceReportTests.ADeclarationNeverChangesTheSeatOrPreventsPresent`, `AbsenceReportsTests.ADecision_ConcernsTheDisplayedRequest`, `AbsenceReportsTests.Trainers_SeeOnlyTheDeclarationForTheirAssignedDay` |

## Time on site

[Marks and recorded time](../business-rules/attendance-and-completion.md#marks-and-recorded-time)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-15 | **Given** a class from 09:00 to 12:00 with a break from 10:00 to 10:15, **when** a late participant attends from 09:20 to 11:30, **then** the verified duration is 115 minutes. An exit at 10:05 with return at 10:10 changes nothing. A correction to Absent removes those minutes. | Implemented | ATT-32, ENR-51, ENR-57 | `AttendanceServiceTests.RecordTime_RecalculatesAfterAnAdministrativeCorrection`, `AttendanceSheetHandlerTests.RecordTime_RecalculatesAfterAnAdministrativeCorrection`, `AttendanceTest.AttendanceTimes_ReviseTheParticipantsStatement`, `AttendanceStatementTests.VerifiedZeroIsDistinctFromMissingTimes` |

## Closing and completing

[Delivery and closure](../business-rules/attendance-and-completion.md#delivery-and-closure) · [Presumption and completion](../business-rules/attendance-and-completion.md#presumption-and-completion)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-04 | **Given** an occurrence that has ended, **when** its trainer closes the sheet, **then** the occurrence is `Given` and keeps that outcome; **when** the trainer declares it not given with a cause, **then** the occurrence is `NotGiven`. | Implemented | ADR 0145 | `AttendanceServiceTests.CloseSheet_AttestsTheDayOnceItEnded_AndOnlyOnce`, `AttendanceServiceTests.DeclareOccurrenceNotGiven_KeepsTheCause_AndTheNote`, `AttendanceSheetHandlerTests.Close_AttestsTheDayOnceItEnded_AndOnlyOnce`, `AttendanceTest.ADayItsTrainerTakes_IsMarkedThenClosed_AndKeepsItsOutcome`, `AttendanceTest.AnOccurrenceNotGiven_KeepsItsCauseAndItsNote_AndIsNotClosedBeforeItEnds` |
| AC-ATT-05 | **Given** an occurrence that ended seven days ago with no outcome and either an existing sheet or a published session, **when** the worker passes, **then** the occurrence is `PresumedGiven`, its marks are unchanged and a later closing by the trainer is refused. **When** an administrator resolves a dispute with a justified correction, **then** only the teaching minutes used for refunds change. The attendance marks and original presumption remain. | Implemented | ADR 0145, ADR 0182 | `AttendanceSettlementTests.AnOpenSheet_IsPresumed_AndKeepsItsMarks`, `AttendanceSettlementTests.ADayNobodyAttested_IsPresumedGivenAfterSevenDays_AndTheSessionIsCompleted`, `AttendanceSheetTests.Close_ADayThatHasItsOutcome_IsRefused`, `AttendanceServiceTests.CorrectTeachingTime_RequiresAnExistingSheetAndTheReviewedValue`, `RefundEntitlementTests.CorrectingAPresumption_ChangesTheRefundWithoutChangingTheOutcome` |
| AC-ATT-06 | **Given** a published session whose last occurrence has just received its outcome, **when** the worker passes, **then** the session is `Completed`; **given** a canceled session, **then** it never is. | Implemented | ADR 0145 | `AttendanceSettlementTests.ASheetItsTrainerClosed_KeepsItsOutcome_AndCompletesTheSession`, `TrainingSessionCompletionTests.Complete_ForACanceledSession_LeavesItCanceled` |

## Interrupted and missing sheets

[Cancellation and interruption](../business-rules/attendance-and-completion.md#cancellation-and-interruption)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-09 | **Given** a session canceled fifteen minutes into an occurrence, **when** the cancellation commits, **then** the occurrence is `Interrupted`, any marks survive and the seven-day worker has nothing to presume, whether the trainer opened a sheet or not. | Implemented | ADR 0162 | `AttendanceSheetsOnCancellationTests.CancelDuringADay_RecordsTheInterruption_WhateverTheTrainerAlreadyMarked`, `AttendanceTest.ADayCanceledWhileUnderWay_RecordsTheInterruptionWithoutAnEarlierSheet` |
| AC-ATT-10 | **Given** a canceled session with no sheet for an occurrence that ended at or before cancellation, **when** its trainer requests a sheet or the worker runs seven days after the occurrence ended, **then** neither creates a sheet. Delivery remains unknown and the refund amount stays undetermined, unless the session is free (FIN-02, ATT-17, FIN-11). | Implemented | ADR 0149, ADR 0173, #252 | `AttendanceServiceTests.OpenSheet_AfterCancellation_DoesNotRecreateAMissingSheet`, `AttendanceSheetHandlerTests.Open_AfterCancellation_DoesNotRecreateAMissingSheet`, `AttendanceSettlementTests.ACanceledSessionWithoutASheet_StaysUnsettledAfterSevenDays`, `CancellationRefundTests.EveryStartedOccurrenceNeedsItsOwnNotGivenOutcome` |

## Personal evidence and statements

[Participant records](../business-rules/attendance-and-completion.md#participant-records) · [Delivery and closure](../business-rules/attendance-and-completion.md#delivery-and-closure)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-08 | **Given** a participant, **when** they read their enrollments, **then** the list includes no marks, outcomes or remarks. Only their detail can include the limited evidence in ENR-51 and the counts in ENR-57. | Implemented | ADR 0122, ADR 0145, `EnrollmentHttpResponse` | — |
| AC-ENR-44 | **Given** Monday marked Present and confirmed given, Tuesday unmarked and Wednesday canceled before teaching, **when** the owner prints, **then** only Monday appears. A correction to Late changes the revision. If no qualifying mark remains, the owner sees why no statement is available. Another member cannot retrieve it. | Implemented | ENR-51 | `EnrollmentTest.OnlyTheParticipantCanReadTheirStatement`, `AttendanceStatementTests.OwnerCanPrintTheLocalizedStatement`, `AttendanceStatementTests.MissingEvidenceExplainsWhyNoStatementIsAvailable` |
| AC-ENR-52 | **Given** a past class without a mark and a future appointment, **when** the owner checks participation, **then** one class is unknown and one pending. Recording an absence changes the first count. Declaring the class never given removes that absence. A printable statement is optional. | Implemented | ENR-57 | `EnrollmentApplicationServiceTests.ParticipationDistinguishesMissingMarksFromAbsences`, `AttendanceStatementTests.SummaryIsAvailableWithoutAStatement`, `AttendanceStatementTests.RefreshReplacesAnAbsenceAfterCorrection` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
