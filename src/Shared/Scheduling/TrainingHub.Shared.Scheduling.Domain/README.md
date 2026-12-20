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
  and how many seats are taken (`SeatOccupancy`), for the session and on each occurrence. A draft is published
  with all of them at once, only for a training on offer, and only while its enrollment has not
  closed. A published session may return to draft before its first start if empty and not kept for
  its participants. The minimum is judged once at the close. A departure at or after the close
  preserves a reached minimum before the seat is released. Below the minimum the worker cancels
  only before the session starts
  ([ADR 0121](../../../../docs/adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md),
  [ADR 0123](../../../../docs/adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md),
  [ADR 0161](../../../../docs/adr/0161-preserve-the-enrollment-verdict-at-the-close.md)).
  A draft changes freely; so does a published session until somebody enrolls. The first enrollment freezes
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
  its trainer (`TrainerWithdrawal`, deleted or suspended). A session somebody joined is kept for its participants through any withdrawal of
  its training, and takes nobody new
  ([ADR 0118](../../../../docs/adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
  The aggregates' halves of those changes are internal; the service runs the
  session's checks first, then the calendar's, and either both change or neither does
  ([ADR 0117](../../../../docs/adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)).
  The application layer loads both aggregates, hands them the present instant and commits them in
  one transaction.
- **`Enrollment`**, one member's commitment to follow a whole session: the seat they took, of which
  kind, at what price, and what became of it, from confirmed to withdrawn, by its member or with an erased
  account, or canceled with its session. The session keeps the
  count of its seats; an enrollment says who holds each one, and outlives the session's own life. A
  member who joins again makes a new enrollment, with its own price and its own history. Only a
  member who proved their address enrolls, which `IParticipantVerification` answers
  ([ADR 0127](../../../../docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)).
  It keeps the seat enrolled in and every change of seat made for one occurrence
  (`OccurrenceSeatChange`): the seat held on a day is the seat of the last change made for it, and
  nothing stores it a second time
  ([ADR 0142](../../../../docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)).
- **`EnrollmentDomainService`**, the one path by which a seat is taken, changed for a day or given back: it changes the
  session's seats and the enrollment as one, because the invariant between them — the seats a
  session counts are its active enrollments — belongs to neither. The use case saves both in one
  commit, and the session's version settles two members racing for the last seat
  ([ADR 0127](../../../../docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)). It
  also ends an enrollment with its canceled session, the seat kept counted as a record
  ([ADR 0135](../../../../docs/adr/0135-cancel-the-enrollments-with-their-session.md)). A change
  of seat moves one seat on one occurrence, until forty-eight hours before it starts and, toward
  the room, only while the room has a seat left that day: the room's capacity is judged day by day
  ([ADR 0142](../../../../docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)).
- **`AttendanceSheet`**, what was recorded of one day of a session, one per occurrence: it names
  the session, the occurrence and the session's trainer, keeps the schedule of its day, which follows the day
  if it is rescheduled after the sheet was opened, and lists the enrollments that held a seat that day, each with an `AttendanceEntry` and its `AttendanceMark`
  (`NotRecorded`, `Present`, `Late` or `Absent`), and the day's `DayOutcome`, which is recorded once
  and never changes: `Given` when the trainer closes the sheet once the day has ended, `NotGiven`
  with a `NotGivenCause` and an optional confidential note, `Interrupted` when cancellation cuts a day short (ADR 0162), or `PresumedGiven` when nobody said
  anything for seven days (`AttendanceSheet.PresumptionDelay`). No mark is taken before the day has
  begun. The trainer has until seven days after its scheduled end to mark, correct and append
  private observations, even after completion. Interrupted and undelivered days freeze immediately.
  Each entry keeps its corrections and observations. Absence excludes any grade from calculations
  ([ADR 0168](../../../../docs/adr/0168-keep-attendance-corrections-for-each-occurrence.md)).
  A sheet is opened by its trainer's first gesture, by the cancellation of a session for each
  day begun, or by the settlement for a day it presumes, and by nothing else. It keeps the schedule
  of its day: `Reschedule` moves it with a day rescheduled after it was opened, its marks kept. A
  published session whose every day has an outcome is `Completed`, by the settlement alone, and
  from then on refuses every change, as a canceled session does (`TrainingSession.Completed`)
  ([ADR 0145](../../../../docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md),
  [ADR 0149](../../../../docs/adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md),
  [ADR 0150](../../../../docs/adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md)).
- **`TrainingId`** and **`TrainerId`**, Scheduling's own identifiers for a training and a trainer
  of the Catalog. The values are the same; the types are not shared, because one bounded context
  never references another. A trainer is named by the Catalog's trainer, never by the account
  behind it: the kernel's `UserId` appears only where an account acts — whoever
  reschedules an occurrence or cancels a session, and the participant of an enrollment
  ([ADR 0120](../../../../docs/adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)).

- **The ports its persistence answers**: `ITrainingSessionRepository`, which also finds every
  session of a training or of a trainer, the session an enrollment is for whatever became of it
  since, and those the attendance settlement owes a sheet or a completion, `ITrainerCalendarRepository`, `IEnrollmentRepository` and `IAttendanceSheetRepository`,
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
A session raises four domain events, all about a session that already exists, the first three below and `TrainingSessionCompletedDomainEvent`, raised by `Complete` once every one of its days has an outcome, which only a log line answers:
`TrainingSessionCanceledDomainEvent` from `Cancel`, the one way a session becomes canceled whoever
decides it, `TrainingOccurrenceRescheduledDomainEvent` from a moved day, and
`RemoteAccessChangedDomainEvent` from `ChangeDelivery` when the remote room's address or
instructions change once somebody has enrolled in a published session, which names the session and nothing
of the room ([ADR 0139](../../../../docs/adr/0139-announce-a-changed-remote-room-to-the-participants-who-join-it.md)). The cancellation and the reschedule carry the cause or
the reason, never the note a trainer wrote, which stays on the session
([ADR 0132](../../../../docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)). A
cancellation also ends the session's enrollments and opens the sheet of each day it held, in the
save that canceled it
([ADR 0135](../../../../docs/adr/0135-cancel-the-enrollments-with-their-session.md), ADR 0149). An
enrollment raises three more: `ParticipantEnrolledDomainEvent` as it starts, and
`ParticipantWithdrewDomainEvent` when its participant withdraws, which the trainer is told of and
the member gets a confirmation of; the seat of an erased account goes back without either
([ADR 0136](../../../../docs/adr/0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md)).
The third is `ParticipantChangedSeatDomainEvent`, raised when a change of seat for one occurrence
is recorded and never for a request for the seat already held; it carries the change the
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
