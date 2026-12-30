# Trainer replacement and continuity — Scheduling scenarios

## Accepting future Occurrences

[USR-07](../business-rules/trainer-replacement-and-continuity.md#temporary-cover) covers the full selection and the checks repeated at acceptance.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-03 | **Given** a session already underway, **when** a colleague accepts a future class, **then** only that class changes hands. Earlier attendance remains with its original trainer. | Implemented | #256, ADR 0183 | `TrainerReplacementTests.Acceptance_DuringSession_LeavesEarlierTeachingWithItsTrainer` |
| AC-USR-04 | **Given** a selection of future classes, **when** a colleague answers, **then** the whole selection transfers only upon consent with current eligibility and availability. | Implemented | #256, ADR 0183 | `TrainerReplacementTests.Answer_RechecksEveryOccurrenceBeforeTransfer`, `TrainerReplacementChangeTests.OnlyTheInvitedColleague_CanAnswerAnAuthorizedRequest`, `TrainerCalendarTest.Replacement_RequiresTheColleaguesConsentAndKeepsTheSessionPrivate`, `WaitingListTests.AnswerReplacement_ConfirmedColleagueReleasesTheirWaitingPlace`, `TrainerReplacementsTests.Qualification_MustBeConfirmedForTheSelectedColleague` |

## Gaps in cover

[USR-07](../business-rules/trainer-replacement-and-continuity.md#temporary-cover) limits cover to future Occurrences. See also [NOT-27](../business-rules/cancellation-and-shared-notifications.md#postponement-and-interruption) for postponement without a new date.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-05 | **Given** an explicitly uncovered class, **when** no colleague agrees in time, **then** postpone once with no invented date and accept a new future slot only by agreement. | Implemented | #256, ADR 0183 | `TrainerReplacementTests.Deadline_PostponesOnceWithoutInventingADate_ThenAllowsAnAgreedFutureStart` |
| AC-USR-07 | **Given** a confirmed substitute, **when** that colleague is suspended or removed, **then** reopen only their future duties. Keep the principal’s session, earlier records and other teaching duties. The trainer may then ask another colleague. An uncovered start follows AC-USR-05. A colleague who gives up one class themselves follows AC-SES-22. | Implemented | #256, #444, ADR 0183 | `SessionWithdrawalConsumerTests.WithdrawingASubstitute_ReopensTheSearchAndKeepsTheSession`, `TrainerReplacementTests.WithdrawSubstitute_AfterTheFirstStart_ReopensOnlyFutureDuties`, `TrainerReplacementTests.WithdrawSubstitute_BeforeConsent_LeavesTheSlotOpenForANewInvitation`, `HeldClassTests.ProposeReplacement_AfterTheColleagueWasWithdrawn_Succeeds` |

## Access during an assignment

[USR-07](../business-rules/trainer-replacement-and-continuity.md#temporary-cover) defines the assignment. [ENR-44](../business-rules/refusals-discipline-and-exclusions.md#authority-and-grounds-for-exclusion) covers the authority to end an enrollment.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-08 | **Given** an invitation to teach one occurrence, **when** the colleague accepts, **then** allow the roster and disciplinary decisions only from that start inclusive until that end exclusive. The principal keeps access throughout the session. | Implemented | #256, #294, ADR 0183 | `AttendanceTest.Replacement_CanReviewDisciplineOnlyDuringAcceptedTeaching`, `ExclusionRepositoryTests.ReplacementAuthority_CoversOnlyTheConfirmedWindowIncludingGaps` |

## Withdrawing an absence and returning a class

[SES-36, SES-37 and SES-38](../business-rules/trainer-replacement-and-continuity.md#requests-and-returns) distinguish a pending invitation from accepted cover. [NOT-52 and NOT-53](../business-rules/trainer-replacement-and-continuity.md#notices-to-trainers) identify the Trainers to notify.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-SES-20 | **Given** a trainer who reported an absence and asked a colleague who has not answered, **when** the trainer takes the absence back before the class, **then** they teach it, it is not postponed at its start, and the colleague is told and can no longer accept. **When** they try once the class has started, **then** it is refused. | Implemented | ADR 0212, SES-36 | `TrainerCalendarTest.AReportedAbsence_IsTakenBackAlone_AndAColleaguesClassWithTheirConsent`, `ClassReturnTests.TakeBackAbsence_FromTheStartOn_IsRefused` |
| AC-SES-21 | **Given** a colleague who accepted to teach a class, **when** its trainer asks for it back, **then** the colleague still teaches it until they agree. **When** they agree before the start, **then** the trainer teaches it. **When** they refuse or do not answer, **then** the colleague teaches it as planned. | Implemented | ADR 0212, SES-37 | `TrainerCalendarTest.AReportedAbsence_IsTakenBackAlone_AndAColleaguesClassWithTheirConsent`, `ClassReturnTests.ExpireReplacements_WithAnUnansweredReturn_LetsTheColleagueTeach` |
| AC-SES-22 | **Given** a colleague who accepted to teach a class, **when** its trainer or the administration asks another colleague, or reports the absence again, **then** it is refused and the first colleague still teaches the class. **When** that colleague gives the class up before it starts, **then** their time is free and the trainer is told and may ask another colleague. **When** they try once the class has started, **then** it is refused. | Implemented | ADR 0214, SES-38 | `TrainerCalendarTest.AColleaguesClass_IsAskedOfNobodyElse_UntilTheyGiveItUp`, `HeldClassTests.AHeldClass_WhateverIsAskedNext_IsTaughtByTheColleagueWhoAgreed`, `HeldClassTests.GiveUpClass_ByNobodyWhoHoldsItInTime_IsRefused`, `EnrollmentNoticeConsumerTests.AClassReturned_IsToldToWhomItConcerns` |

## Participant notices and teaching methods

[NOT-31 and NOT-33](../business-rules/trainer-replacement-and-continuity.md#participant-notices-and-teaching-autonomy) distinguish a change of Trainer or teaching method from a change of time or place. The teaching example is marked `Decided`.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-USR-06 | **Given** unchanged logistics, **when** a colleague accepts, **then** send no participant notice. A postponement or new schedule is communicated without identifying the colleague or the cause. | Implemented | #256, ADR 0183 | `SchedulingFactTranslationTests.Replacement_StagesOneParticipantNoticeOnlyForAMissedStart`, `EnrollmentNoticeConsumerTests.Replacement_NeverSendsPrivateArrangementsToParticipants` |
| AC-NOT-28 | **Given** a replacement who accepts the original time and location, **when** the replacement becomes effective, **then** no participant receives a change-of-trainer message. If the time also moves, announce the schedule without identifying the replacement. | Implemented | #258, #256 | `SchedulingFactTranslationTests.Replacement_StagesOneParticipantNoticeOnlyForAMissedStart`, `EnrollmentNoticeConsumerTests.Replacement_NeverSendsPrivateArrangementsToParticipants` |
| AC-NOT-30 | **Given** a session on designing interoperable services, **when** the original trainer or a replacement switches a WCF exercise to a REST API module while preserving the promised learning objectives, dates, location, access and price, **then** the trainer can proceed without seeking approval and participants receive no email or SMS about the switch. | Decided | #258 | — |

## Postponement and cancellation

[NOT-54 and NOT-55](../business-rules/trainer-replacement-and-continuity.md#notices-to-trainers) explain when a postponement releases a colleague and why a Session cancellation generates only one email per colleague.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-54 | **Given** Sophie agreed to teach Jean’s class on Tuesday at 09:00, **when** Jean or the administration postpones it on Monday without a new date, **then** Sophie receives one email saying that the class is postponed and that they are free, and Jean the notice of a postponed class. **When** Jean had asked for the class back, **then** Sophie still receives one email. **When** Sophie had given the class up, **then** they receive none. | Implemented | #450, NOT-54 | `TrainerCalendarTest.APostponedClass_IsToldToTheColleagueWhoHeldIt`, `HeldClassTests.PostponeWithoutDate_OfAHeldClass_NamesItsColleagueOnce`, `HeldClassTests.Postponement_OfAClassNobodyHolds_NamesNoColleague` |
| AC-NOT-55 | **Given** Sophie agreed to teach two classes of Jean’s session, **when** the session is canceled before either begins, by Jean or by the system, **then** Sophie receives one email that lists both classes and says that they are free, without the cause or Jean’s note. **When** Jean had asked for one of them back, **then** Sophie still receives one email, which says that no reply is needed. **When** Jean cancels one class they had asked back and the session goes on, **then** Sophie receives one email about that class. | Implemented | #458, NOT-55 | `TrainerCalendarTest.ACanceledSession_IsToldOnceToTheColleagueWhoHeldItsClasses`, `HeldClassTests.ACanceledSession_ByAnyRoad_NamesTheColleagueStillToTeach`, `SessionNoticeConsumerTests.ACancellation_IsWrittenOnceToEachColleagueWhoWasStillToTeach` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
