# TrainingHub.Shared.Scheduling.Domain — the Scheduling domain model, written once

This project is the home of the Scheduling context's domain model: its aggregates, entities, value
objects, domain services, domain events and ports. Both application styles build on it — the layered one under
`src/DDD` and the CQRS one under `src/DDDWithCqrs` — so a business rule is written once and the two
stacks are compared at equal business scope.

## What it holds

- **`TrainingSession`**, the aggregate of one planned delivery of a training: its occurrences
  (`TrainingOccurrence`, each with the history of its reschedules), how it is delivered
  (`DeliveryConfiguration` — a place and its capacity, a remote room, or both), when it
  can be enrolled in (`EnrollmentPeriod`), the fewest participants it needs
  (`MinimumParticipants`), what a participant pays (`Price`, the session's own, started from the
  price its training suggests,
  [ADR 0124](../../../../docs/adr/0124-price-a-session-not-a-training.md),
  [ADR 0125](../../../../docs/adr/0125-start-a-session-from-the-price-its-training-suggests.md))
  and how many seats are taken, for the session (`SeatOccupancy`) and on each occurrence, its guests
  included (`OccurrenceOccupancy`). A draft is published
  with all of them at once, only for a training on offer, and only while its enrollment has not
  closed. Returning a published session to draft requires no enrollment history, no started class
  and no outstanding guest, priority or replacement commitment (LIF-05, WAI-12, SES-35). The minimum is judged once at the close. A departure at or after the close
  preserves a reached minimum before the seat is released. Below the minimum the worker cancels
  only before the session starts
  ([ADR 0121](../../../../docs/adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md),
  [ADR 0123](../../../../docs/adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md),
  [ADR 0161](../../../../docs/adr/0161-preserve-the-enrollment-verdict-at-the-close.md)).
  A draft changes freely; so does a published session until somebody enrolls, except
  for an occurrence that has begun, which moves only through a reschedule. The first enrollment freezes
  the schedule, the delivery mode, the place, the enrollment period, the minimum number of
  participants and the price. From then on an occurrence moves through a reschedule: planned, at least
  forty-eight hours ahead, or unforeseen, with no notice owed.
- **`TrainerCalendar`**, one per trainer and identified by the trainer: the commitments
  of that trainer, and the rule that no two of them overlap. A session cannot see the other
  sessions of its trainer, so the rule lives here. The calendar is opened alone and changes only
  beside the occurrence a commitment answers to.
- **`TrainingSessionPlanningDomainService`**, the one path to every change that concerns a session
  and its trainer's calendar: planning, moving, removing or rescheduling an occurrence, canceling or
  discarding a session, settling its enrollment at the close, and withdrawing its training (`TrainingWithdrawal`, final or reversible) or
  its trainer (`TrainerWithdrawal`, deleted or suspended). A published session with occupied seats is kept for its participants through withdrawal of
  its training, and takes nobody new
  ([ADR 0118](../../../../docs/adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
  The aggregates' halves of those changes are internal; the service runs the
  session's checks first, then the calendar's, and either both change or neither does
  ([ADR 0117](../../../../docs/adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)).
  The application layer loads both aggregates, hands them the present instant and commits them in
  one transaction.
- **`TeachingRecord`** preserves a trainer's declaration of minutes taught or a justified
  correction by an administrator. The original outcome and attendance marks stay intact.
  Only the latest minutes count, up to the planned duration of the occurrence.
- **`RefundEntitlement`** records the decision returned by `EnrollmentStatus.RefundDue`.
  It uses scheduled duration, delivery evidence and the agreed price including VAT to
  distinguish a full or partial refund, a pending decision and no claim
  ([ADR 0182](../../../../docs/adr/0182-prorate-refunds-by-undelivered-teaching-time.md)).
- **`Enrollment`**, one member's commitment to follow a whole session: the seat they took, of which
  kind, at what price, and what became of it, from confirmation to withdrawal, refusal,
  departure, exclusion or cancellation with the session. The session keeps the
  count of its seats; an enrollment says who holds each one, and outlives the session's own life. A
  member who joins again makes a new enrollment, with its own price and its own history. Only a
  member who proved their address enrolls, which `IParticipantVerification` answers
  ([ADR 0127](../../../../docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)).
  It keeps the seat enrolled in and every change of seat made for one occurrence
  (`OccurrenceSeatChange`): the seat held on an occurrence is the seat of the last change made for it, and
  nothing stores it a second time
  ([ADR 0142](../../../../docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)).
  It also keeps the breaks the participant asked for (`ParticipationBreak`): the occurrences they
  miss with the trainer's approval, without giving up a seat
  ([ADR 0199](../../../../docs/adr/0199-keep-the-seat-of-a-participant-on-break.md)).
  It also holds the practical needs its participant agrees to share (`AccommodationRequest`), and
  deletes them when it ends
  ([ADR 0202](../../../../docs/adr/0202-keep-a-participants-practical-needs-on-their-enrollment-alone.md)).
- **`EnrollmentDomainService`**, the one path by which a seat is taken, changed for an occurrence or given back: it changes the
  session's seats and the enrollment as one, keeping seat counts consistent with each decision.
  An exclusion retains the seat for a possible correction (ENR-48). The use case saves both in one
  commit, and the session's version settles two members racing for the last seat
  ([ADR 0127](../../../../docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)). It
  also ends an enrollment with its canceled session, the seat kept counted as a record
  ([ADR 0135](../../../../docs/adr/0135-cancel-the-enrollments-with-their-session.md)). A change
  of seat moves one seat on one occurrence, at least forty-eight hours before it starts,
  except for a switch to remote after a venue change (ENR-63). A switch to onsite needs a free seat: the room's capacity is judged per occurrence
  ([ADR 0142](../../../../docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)).
- **`AttendanceSheet`** records attendance for one occurrence. It identifies the session,
  occurrence and trainer. Each enrollment holding a seat for that occurrence has an
  `AttendanceEntry` with its seat and `AttendanceMark` (`NotRecorded`, `Present`, `Late`
  or `Absent`). A sheet opens on the trainer’s first action, on cancellation after the
  first start, or when the settlement worker presumes delivery. Rescheduling preserves
  the sheet and marks and updates its schedule.
  The `OccurrenceOutcome` is recorded once. After the scheduled end the trainer can
  confirm delivery (`Given`) or record `NotGiven` with a `NotGivenCause` and optional
  confidential note. Cancellation during an occurrence records `Interrupted` (ADR 0162).
  After seven days without an outcome the worker records `PresumedGiven`
  (`AttendanceSheet.PresumptionDelay`).
  Marks can be recorded from the current scheduled start. The trainer can correct them
  and add private observations until seven days after the scheduled end, even after
  completion. Interrupted and undelivered occurrences freeze immediately. Each entry
  retains its corrections and observations. Absence excludes any grade from calculations
  ([ADR 0168](../../../../docs/adr/0168-keep-attendance-corrections-for-each-occurrence.md)).
  Only the worker completes a published session once all occurrences have outcomes.
  Canceled and completed sessions remain final
  ([ADR 0145](../../../../docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md),
  [ADR 0149](../../../../docs/adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md),
  [ADR 0150](../../../../docs/adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md)).
- **`FeedbackSurvey`** opens when a session is completed and closes 14 days later. It says who is invited,
  the confirmed participants present or late at one class or more, and whether an answer is still accepted.
  It holds no answer.
- **`FeedbackAnswer`** is what one participant thinks of the trainer and of the training, one `SubjectReview`
  each: from 1 to 5 stars and an optional comment. It counts as soon as it is written. It names its `Author`,
  whom only the aggregate and its repository read, and `UnlinkAuthor` forgets them with their enrollment.
  `FeedbackAverages` adds up the answers of a session, from the first one
  ([ADR 0220](../../../../docs/adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)).
  A `CommentReport` holds one of its two comments up to the administration, and never says who reported.
- **`RemovedAnswer`** takes the place of an answer the administration removed, with both reviews and its author, whom
  `UnlinkAuthor` forgets with their enrollment. While its warning may still count it is deleted instead, because both hold
  the instant of the removal
  ([ADR 0222](../../../../docs/adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md)).
- **`FeedbackRight`** holds what counts against a warned member, under the identifier of their account. `Warn` counts a
  removal for 90 days, and the third active warning suspends stars and comments for 90 days. Every question takes the
  present instant, so the right comes back without anybody changing the row. `EraseEnded` forgets what has ended
  ([ADR 0225](../../../../docs/adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)).
- **`AuthorSearch`** records which administrator looked for the author of a removed comment, when and why. It never holds
  whom they found.
- **`MakeUp`** holds the exchange about one class missed and the class of another session that
  replaces it. It names the enrollment marked absent, and only `EnrollmentDomainService` changes it,
  because the place of a guest is counted by the class that hosts them
  ([ADR 0200](../../../../docs/adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)).
  A proposal holds that place for three days, and `SpentProposals` counts the three an absence may use
  (ADR 0211).
- **`RoomClosure`** holds the rooms nobody can book for whole days, who closed them and who opened
  them again. It never touches the classes already booked there
  ([ADR 0205](../../../../docs/adr/0205-close-a-room-without-moving-the-classes-already-booked-in-it.md)).
- **`TrainingId`** and **`TrainerId`**, Scheduling's own identifiers for a training and a trainer
  of the Catalog. The values are the same; the types are not shared, because one bounded context
  never references another. A trainer is named by the Catalog's trainer, never by the account
  behind it: the kernel's `UserId` appears only where an account acts — whoever
  reschedules an occurrence or cancels a session, the participant of an enrollment, the author of an answer and the administrator who decides about a comment
  ([ADR 0120](../../../../docs/adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)).

- **The ports its persistence answers**: `ITrainingSessionRepository`, which also finds every
  session of a training or of a trainer, the session an enrollment is for whatever became of it
  since, and those the attendance settlement owes a sheet or a completion, `ITrainerCalendarRepository`, `IEnrollmentRepository`, `IAttendanceSheetRepository`, `IFeedbackSurveyRepository`, `IFeedbackAnswerRepository`, `IRemovedAnswerRepository`, `IFeedbackRightRepository`, `IAuthorSearchRepository`, `IMakeUpRepository` and `IRoomClosureRepository`,
  each beside its aggregate, and `ISchedulingUnitOfWork`, the unit of
  work a Scheduling use case commits through
  ([ADR 0114](../../../../docs/adr/0114-give-each-bounded-context-a-persistence-of-its-own.md)).
  Their adapters live in `TrainingHub.Shared.Scheduling.Infrastructure`.
- **`ITrainingOffer`**, the port a session asks at publication whether its training is on offer:
  a fact only the Training Catalog holds, so its adapter, in the same infrastructure, passes the
  question to the port no context owns
  ([ADR 0119](../../../../docs/adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)).

Every behavior that depends on the present instant receives it as a parameter
([ADR 0113](../../../../docs/adr/0113-hand-the-domain-the-present-instant-never-a-clock.md)), and
every behavior that changes an aggregate answers a `Result`, even when nothing can refuse it today
([ADR 0130](../../../../docs/adr/0130-answer-every-change-to-an-aggregate-with-a-result.md)).
The root README [lists every domain event](../../../../README.md#domain-events). A whole-session
reservation raises `SeatOfferedDomainEvent`. Declining an onsite one, or letting its deadline pass, raises
`SeatOfferDeclinedDomainEvent`, which ends the member's requests in the other sessions of the training
([ADR 0213](../../../../docs/adr/0213-serve-the-members-who-waited-before-the-next-session-opens.md)).
A member can leave or accept through their current `WaitingEntryId`. Each entry has a position
under the session's version. The busiest occurrence limits capacity and an offer protects a
place on every date until its exclusive deadline ([ADR 0172](../../../../docs/adr/0172-offer-a-place-in-a-full-room-to-the-next-waiting-member.md)).
While enrollment is open that deadline is `SeatOfferDuration`, three days, or the close when it
comes first ([ADR 0210](../../../../docs/adr/0210-hold-an-offered-seat-for-three-days-while-enrollment-is-open.md)).
After a successful close the trainer can authorize a fresh invitation before teaching starts.
The session retains onsite priority and records the decision in `LateApproval` (ADR 0192).
Once every occurrence has an outcome, `Complete`
raises `TrainingSessionCompletedDomainEvent`. Scheduling logs completion and stages
the session ID for a thank-you email (ADR 0180). A session also raises
`TrainingSessionCanceledDomainEvent` from `Cancel`, the one way a session becomes canceled whoever
decides it, `TrainingOccurrenceRescheduledDomainEvent` from a rescheduled occurrence, and
`RemoteAccessChangedDomainEvent` from `ChangeDelivery` when the remote room's address or
instructions change once somebody has enrolled in a published session, which names the session and nothing
of the room ([ADR 0139](../../../../docs/adr/0139-announce-a-changed-remote-room-to-the-participants-who-join-it.md)). The cancellation and the reschedule carry the cause or
the reason, never the note a trainer wrote, which stays on the session
([ADR 0132](../../../../docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)). A
cancellation also ends the session's enrollments and opens the sheet of each occurrence it held, in the
save that canceled it
([ADR 0135](../../../../docs/adr/0135-cancel-the-enrollments-with-their-session.md), ADR 0149). An
enrollment raises `ParticipantEnrolledDomainEvent` as it starts, and
`ParticipantWithdrewDomainEvent` when its participant withdraws, which the trainer is told of and
the member gets a confirmation of; the seat of an erased account goes back without either
([ADR 0136](../../../../docs/adr/0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md)).
It raises `ParticipantChangedSeatDomainEvent` when a change of seat for one occurrence
is recorded, never for a request for the seat already held. The event carries the change the
enrollment keeps, and the trainer and the participant are told the same way
([ADR 0143](../../../../docs/adr/0143-tell-the-trainer-and-the-participant-of-a-seat-changed-for-one-occurrence.md)). A
discarded draft is left in `TrainingSessionStatus.Discarded`, never stored: whoever discarded it
removes it through its repository in the same commit.

## What it may reference

The shared kernel, [`TrainingHub.Shared`](../../TrainingHub.Shared), and nothing else. Nothing about
persistence, HTTP or messaging belongs here, and no project of another bounded context is ever
referenced: Scheduling names a neighbor's aggregate by an identifier and hears of it through the
published facts
([ADR 0109](../../../../docs/adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md)).
