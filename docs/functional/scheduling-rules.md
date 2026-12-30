# Scheduling — business rules and acceptance scenarios

Use the [rule index](../Scheduling/05-business-rules.md) and [scenario index](../Scheduling/13-acceptance-criteria.md)
to find current definitions. This page retains pending entries and links to migrated groups
under their original headings. The records under [`docs/adr/`](../adr/README.md) say how the
system is built; this page says what it is for. When the two meet, a rule cites the record that
decided it.

A rule keeps its identifier for life, so a rule met in a pull request, a test or a conversation can
always be found here. A rule the business abandons keeps its row, struck through.

**Statuses.** Each says what master does, not what was hoped:

- **Implemented**: the code does it, and a use case reaches it.
- **Domain only**: the aggregate does it, but no use case or endpoint triggers it yet.
- **Decided**: the business agreed on it; nothing builds it yet.
- **Observed**: what the code does, with no business decision behind it.
- **Known gap**: the product differs from a decided rule, on purpose, for now.
- **Open (OPEN-nn)**: it waits for a decision, listed under [Open questions](#open-questions).
- **Withdrawn**: abandoned by a decision; the row says what replaced it.

**Evidence.** *Source* names the records (`ADR 0127`) and the pull requests (`#179`) that decided or
built a rule. *Tests* names the tests that prove it, as `ClassName.MethodName`; a test of the
TestKit runs against both hosts. Two architecture rules check this page and the migrated topics: every cited test
exists, and every cited record exists ([ADR 0134](../adr/0134-hold-the-functional-rules-to-the-code.md)).
Whether a status is true, and whether a test proves what its row says, is a reviewer's call: a
change that alters a business rule changes its row in the same commit.

## Overview

A trainer creates a session and plans each occurrence. A participant withdraws from
a session. An owner unpublishes a training. The [agreed Scheduling terms](../strategic-design/ubiquitous-language.md#agreed-scheduling-terms)
also distinguish the first enrollment from the opening of enrollment and the first
start from a rescheduled start (ADR 0174).

Scheduling turns a training the Catalog describes into sessions people can join. A session sets the
dates (its occurrences) and how it is delivered: on site, remotely or both. It also has the trainer
who owns the training, a price, the capacity of its room, an enrollment period and a minimum of
participants. Scheduling records who holds each seat and freezes what was promised once somebody
enrolls. When enrollment closes, it holds the session to its minimum. When a session somebody joined
is canceled, or one of its occurrences moves, it tells the participants. Each occurrence it is held is proven by
an attendance sheet its trainer takes, and a session whose every occurrence has an outcome is completed. This page lists the business rules
one by one, with their status and their proof. It does not describe the model again. The aggregates,
the invariants and the boundary with the Catalog are in [Bounded
contexts](../strategic-design/bounded-contexts.md#context--scheduling) and the [Context
map](../strategic-design/context-map.md). What each domain type holds is in the [README of the
Scheduling domain](../../src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/README.md).

Who acts:

- **Visitor**: anybody, signed in or not. Reads the sessions a training is offered in, on the
  training's public page ([ADR
  0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)).
- **Member**: the account that registering opens ([ADR
  0126](../adr/0126-register-a-member-and-make-a-trainer-by-choice.md)). A member who has proven
  their email address enrolls in a published session that is not their own. They can withdraw until
  the session begins, and they read "My enrollments". Another member's enrollment is not found.
- **Trainer**: a member who chose, once, to offer trainings (`POST /Auth/become-trainer`). A trainer
  creates, describes, prices, publishes, unpublishes, discards, reschedules and cancels the sessions
  of their own trainings, reads who holds a seat, and takes the attendance sheet of each occurrence of
  their sessions (section 12). Somebody else's session answers "not found",
  never "forbidden" ([ADR
  0122](../adr/0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md)).
  A trainer is still a member and may enroll in another trainer's session.
- **Administrator**: never edits a session. For one occurrence, an administrator may ask for cover,
  postpone it, hold it elsewhere or cancel it, as its trainer can (USR-07, SES-29, CAN-07). They alone close rooms (SES-30). When an administrator withholds a training or suspends
  a trainer in the Catalog, the fact reaches Scheduling, which cancels or keeps the sessions
  concerned ([ADR
  0118](../adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
- **The system**: the consumers that respond to the Catalog's facts and to an erased account; the
  settlement that holds each session to its minimum ([ADR
  0121](../adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)); the reminders
  staged a day before each occurrence ([ADR
  0140](../adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)); the
  notices sent from Scheduling's own outbox ([ADR
  0132](../adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)); the attendance
  settlement, which presumes an occurrence nobody attested and completes a session ([ADR
  0145](../adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)); and the sheets a
  cancellation opens for the occurrences its session held ([ADR
  0149](../adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)).

### A session's life

A session's `TrainingSessionStatus` is `Draft`, `Published`, `Canceled`, `Completed` or `Discarded`. Every other
stage a reader may expect (enrollment open, frozen, confirmed, kept) is a fact the session holds
beside its status. It is never a status of its own.

| Stage | How the code says it | What moves the session there |
|---|---|---|
| Draft | `TrainingSessionStatus.Draft` | Creation by the training's owner (`TrainingSession.CreateDraft`), with the price the training suggests, if any. Its occurrences already hold the trainer's calendar. Only its trainer sees it. |
| Published | `TrainingSessionStatus.Published` | `PublishAsync`, once the session has an occurrence (none started yet), a delivery, an enrollment period that has not closed and closes no later than the first occurrence, a minimum, a price, and a training on offer in the Catalog. |
| Enrollment open | `EnrollmentPeriod` with `OpensAt <= now < ClosesAt` | Time alone. A published session can be enrolled in only inside its period. |
| Frozen | `HasEverHadAnEnrollment` | The first seat taken. From then on the schedule, the delivery mode and place, the enrollment period, the minimum and the price no longer change, and an occurrence moves only by a reschedule. The flag stays set when the seat is given back. |
| Kept for its participants | `KeptForItsParticipants` | Its training was withdrawn while somebody held a seat. The session is still delivered, takes nobody new and is never unpublished. |
| Settled | `EnrollmentSettled` | The worker, a release or a first late invitation records the verdict at or after closing (MIN-07). If the session met its minimum at the close, it stays `Published` and is confirmed. If it is below and has not begun, it is canceled for `BelowMinimum`. If it is below and has already begun, it is only marked settled ([ADR 0123](../adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md)). |
| Back to draft | `Unpublish` | The trainer, before the first start, before anyone has ever enrolled, while no place is held for a guest (LIF-05) and unless the session is kept for its participants. |
| Canceled | `TrainingSessionStatus.Canceled`, with its `SessionCancellation` | A published session that is not over, canceled by its trainer for a cause they choose, or by the system: training withdrawn, trainer withdrawn, minimum not reached. The trainer's calendar is freed and the session is kept. |
| Completed | `TrainingSessionStatus.Completed` | The attendance worker, once every occurrence of a published session has an outcome (ATT-12). From then on it refuses every change, as a canceled session does (LIF-14). |
| Discarded | `TrainingSessionStatus.Discarded` | A draft thrown away by its trainer, or by its training being deleted or transferred, or its trainer deleted. Never stored: it is removed in the same commit. |

### An enrollment's life

An `Enrollment` is one member's episode in one session, made and ended only through
`EnrollmentDomainService` ([ADR
0127](../adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)).

- **Confirmed** (`EnrollmentStatus.Confirmed`): the member enrolled in a published session that
  takes new participants, while its enrollment was open. The member chose a seat the session offers
  (`DeliveryChoice`) and one was left. No approval or payment is asked. The enrollment keeps the
  session's price at that moment (`AgreedPrice`) and the title its training carries then
  (`AgreedTitle`, [ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)).
  When the training states prerequisites, the member confirms them first, and the enrollment keeps
  the text they confirmed (ENR-90, [ADR 0203](../adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)).
  While it is confirmed, the member may ask for practical accommodations, which are deleted when the
  enrollment or the session ends
  ([ADR 0202](../adr/0202-keep-a-participants-practical-needs-on-their-enrollment-alone.md)), may
  change the seat they hold for one occurrence, until
  forty-eight hours before it starts, and may decline one that was moved, until its new start
  ([ADR 0196](../adr/0196-let-a-participant-decline-one-moved-occurrence.md),
  [ADR 0142](../adr/0142-let-a-participant-change-seat-for-one-occurrence.md)): the enrollment
  stays confirmed, and keeps every change. It is *active* until the last scheduled end (ENR-42).
  When nothing is left scheduled because an occurrence awaits a new date, it *awaits new dates*:
  the seat is held without a way in until a date is set
  ([ADR 0186](../adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)).
  They may also ask for a break: once the trainer approves it, the participant misses the classes they
  named and keeps their seat ([ADR 0199](../adr/0199-keep-the-seat-of-a-participant-on-break.md)).
  A class they missed can be made up in another session, as a guest for that date, when they had
  reported that absence before it began ([ADR 0207](../adr/0207-make-up-a-class-only-when-the-absence-was-reported.md))
  ([ADR 0200](../adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)). A place is held for them
  from the trainer’s proposal on ([ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)).
  None of these is a status of its own.
- **Withdrawn** (`EnrollmentStatus.Withdrawn`): the member gave the seat back before the first
  occurrence started, or their account was erased before the session began. This status is final.
  The enrollment is kept as history, and enrolling again starts a new `Enrollment`.
- **Canceled** (`EnrollmentStatus.Canceled`): the session was canceled while the member held a
  seat, so the enrollment ended with it, at the session's own instant (`CanceledAt`), in the same
  save ([ADR 0135](../adr/0135-cancel-the-enrollments-with-their-session.md)). This status is final.
  The seat stays counted, as a record of who held one. The member is told by email, and "My
  enrollments" shows the session as canceled, with its cause.

A member can join the [waiting list](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md) for a full room. A private invitation
reserves a place for all dates until the earlier of three days and the enrollment close.

### What Scheduling does not do yet

- No payment processing. Scheduling determines the refund due at cancellation or completion,
  after a refusal and after a withdrawal made in time (FIN-11–13, FIN-16, FIN-23, FIN-26).
- Trainers read evaluations and refusals across sessions (ENR-38). The trainer can refuse a seat before the first start (ENR-35 to ENR-37). Negative records in other sessions trigger a private alert (ENR-39).
- Participants rate a session and its trainer reads averages (ENR-95 to ENR-114). Comments can be reported and
  removed (ENR-115 to ENR-123), and three warnings still active suspend the right to answer (ENR-118). Anybody reads the ratings and comments on the public pages (ENR-125 to ENR-128).
- The principal stays responsible while temporary cover is agreed for specific classes (USR-07, ENR-44).

### Glossary

| Term | Meaning |
|---|---|
| Training | What is taught, described by the Catalog. Scheduling names it by its own `TrainingId` and copies nothing of it but a draft's starting price (FIN-19), the title an enrollment keeps (ENR-49) and the prerequisites its participant confirmed (ENR-93). |
| Session | One planned delivery of a training, for one trainer: `TrainingSession`. |
| Occurrence | One dated sitting of a session, from a start to an end in Brussels time: `TrainingOccurrence`, with its `OccurrenceSchedule`. |
| Trainer's calendar | Everything one trainer is committed to deliver, across all their sessions; it refuses an overlap: `TrainerCalendar`. |
| Delivery | How a session is delivered (`DeliveryMode`: `Onsite`, `Remote`, `Hybrid`), with its place (`TrainingLocation`), remote room (`RemoteAccess`) and the `Capacity` of its room, the only one there is (ADR 0141): `DeliveryConfiguration`. |
| Seat | The kind of place a participant takes, `Onsite` or `Remote`: `DeliveryChoice`. Seats taken are counted in `SeatOccupancy` for the session and in `OccurrenceOccupancy` for each occurrence, guests included. |
| Price | What a seat costs, in euros, excluding VAT, with a Belgian VAT rate: `Price`. The training may suggest one (`IndicativePrice`, in the Catalog). |
| Enrollment period | When a session can be enrolled in: `EnrollmentPeriod`. |
| Offered session | A published session that takes new participants and whose enrollment has not closed, as anybody reads it: `OfferedSessionDto`. |
| Enrollment | One member's seat in one session, and what became of it: `Enrollment`, `EnrollmentStatus`. |
| Agreed title | The title a training carried when a seat was taken in it, kept by the enrollment and read by its participant beside the present one: `AgreedTitle` (ENR-49, ENR-50). |
| Prerequisites declaration | What a participant said of themselves before taking a seat: the prerequisites they confirmed, and when. Nobody verifies it: `PrerequisitesDeclaration` (ENR-90 to ENR-94). |
| Former slot | The schedule an occurrence keeps for reference while it awaits a new date after a postponement: `TrainingOccurrence.AwaitsNewDate`. It is no appointment (ENR-52). |
| Awaiting new dates | A confirmed seat in a published session with nothing left scheduled and an occurrence awaiting a new date: `EnrollmentStatus.AwaitsNewDatesAt`. Derived at each read, never a status (ENR-52 to ENR-54). |
| Waiting list | The members who have asked to be offered an onsite seat for the whole session, in the order they joined (WAI-01 to WAI-11). A request nobody answered gives a priority in the next session of the training (WAI-12 to WAI-14). |
| Seat offer | A place in the room held for one waiting member on every occurrence until a deadline. A late invitation, onsite or remote, is offered the same way after the close (ENR-61). Only acceptance creates an enrollment (WAI-04 to WAI-06). |
| Participant | The member who holds an enrollment: `Enrollment.Participant`, a `UserId`. |
| Freeze | What the first enrollment does to a session: `HasEverHadAnEnrollment`. A change it forbids is refused with a `*Frozen` error code, such as `TrainingSession.PriceFrozen`. |
| Minimum | The fewest participants a session needs to take place: `MinimumParticipants`. |
| Settlement | The verdict on the minimum at the close. `TrainingSession.ReleaseSeat` preserves a reached minimum before a departure. The worker calls `TrainingSession.SettleEnrollment` for sessions still due. Both record `EnrollmentSettled`. |
| Kept for its participants | A session whose training was withdrawn after somebody joined: `KeptForItsParticipants`. |
| Withdrawal (of a training, of a trainer) | How a training or a trainer was taken away from a session: `TrainingWithdrawal`, `TrainerWithdrawal`, each `Final` or `Reversible`. |
| Reschedule | A recorded move of an occurrence in a published session, with or without enrollments (RES-11). Each `OccurrenceReschedule` carries a `RescheduleReason` (`Planned` or `Unforeseen`) and an optional confidential `RescheduleNote`. |
| Cancellation | Why, when and by whom a session or one of its occurrences was canceled: `SessionCancellation`. |
| Canceled occurrence | An occurrence called off alone, kept on record beside the schedule: `CanceledOccurrence` (CAN-07). |
| Occurrence held elsewhere | An occurrence moved to another place than its session’s: `TrainingOccurrence.ReplacementVenue`, with its `VenueChange` history (SES-29). |
| Room closure | The days during which one or more managed rooms cannot be booked: `RoomClosure` (SES-30). |
| Declined occurrence | A moved occurrence whose seat one participant gave back, keeping the others: `DeclinedOccurrence` (ENR-64). |
| Participation break | The classes one participant misses by agreement, with their seat kept and a class to come back for: `ParticipationBreak` (ENR-67). Not a coffee break, which belongs to the hours of one class. |
| Accommodation request | The practical needs a participant agrees to share in order to attend, with the instant of that consent: `AccommodationRequest`, `AccommodationNeed`, `AccommodationConsent` (ENR-85). |
| Make-up | One missed class followed in another session of the same training: `MakeUp`. The participant asks, the trainer of the host session designates the class and holds a place in it, and the participant confirms it (ENR-74 to ENR-84, ENR-100 to ENR-104). |
| Guest | The participant who holds a place in one class of a session they are not enrolled in, to make up another: `AttendanceEntry.IsGuest` (ENR-78, ATT-34). |
| Cause | The closed category a cancellation gives: `CancellationCause`. |
| Note | What the trainer wrote when canceling or rescheduling: `CancellationNote`, `RescheduleNote`. Only the trainer reads it again, and no notice or published fact carries it. |
| Refusal | A trainer's decision to end the enrollment of a participant of their session before its first occurrence, for a motive from a closed list: `EnrollmentStatus.Refused`, `ConductMotive`. See ADR 0147. |
| Evaluation | One trainer’s assessment of an attendee on one occurrence. See EVA-01 through EVA-05 and ADR 0167. |
| Negative record | A record that holds an effective exclusion, a refusal, an evaluation carrying a motive, or an evaluation under a threshold (EVA-04), provisional or final. It warns the trainer of a session when its participant enrolls (ENR-39). See ADR 0147. |
| History | What a trainer reads of a member who has enrolled: the evaluations and the refusals, motive included, that any trainer recorded, each under the name of its author and the training it was written for. Built (ENR-38, ADR 0171). |
| Attendance sheet | The list of the enrollments that hold a seat on one occurrence, the guests who make up a class there included (ATT-34), with a mark each, taken by the trainer from the start of the occurrence: `AttendanceSheet`, `AttendanceEntry`, `AttendanceMark`. The trainer opens it from Planning (ATT-24). |
| Outcome | An occurrence is attested (`Given`), declared `NotGiven` with a cause, `Interrupted` by cancellation, or `PresumedGiven` after seven days without an outcome. Built (ADR 0145, ADR 0149, ADR 0162). |
| Fact | What Scheduling publishes after a commit: `TrainingSessionCompletedIntegrationEvent`, `TrainingSessionCanceledIntegrationEvent`, `TrainingOccurrenceCanceledIntegrationEvent`, `TrainingOccurrenceRescheduledIntegrationEvent`, `TrainingOccurrenceVenueChangedIntegrationEvent`, `TrainingSessionRemoteAccessChangedIntegrationEvent`, `TrainerReplacementChangedIntegrationEvent`, `ParticipantEnrolledIntegrationEvent`, `ParticipantWithdrewIntegrationEvent`, `ParticipantLeftIntegrationEvent`, `ParticipantChangedSeatIntegrationEvent`, `ParticipantDeclinedOccurrenceIntegrationEvent`, `ParticipationBreakRequestedIntegrationEvent`, `ParticipationBreakDecidedIntegrationEvent`, `ParticipantReturnedFromBreakIntegrationEvent`, `EnrollmentRefusedIntegrationEvent`, `SeatOfferedIntegrationEvent`, `MakeUpChangedIntegrationEvent`, `AnswerRemovedIntegrationEvent` and, staged by the reminder worker rather than by a change, `TrainingOccurrenceReminderDueIntegrationEvent`, `EnrollmentReconfirmationDueIntegrationEvent`, `NewDateReminderDueIntegrationEvent`, `NewDateEscalationDueIntegrationEvent` and `FeedbackReminderDueIntegrationEvent`. |
| Notice | An email sent from a fact, in the recipient's language, with Brussels times, composed by `NotificationComposer`. Among them: `SessionCompleted`, `SessionCanceled`, `SessionCanceledForItsTrainer`, `OccurrenceRescheduled`, `RemoteRoomChanged`, `OccurrenceReminder`, `EnrollmentConfirmed`, `WithdrawalConfirmed`, `SeatChangeConfirmed`, `BreakDecided`, `MakeUpChanged`, and for the trainer `ParticipantEnrolledForTheTrainer`, `ParticipantWithdrewForTheTrainer`, `ParticipantChangedSeatForTheTrainer`, `BreakRequestedForTheTrainer`, `MakeUpChangedForTheTrainer`. |

## Rules

### 1. Identity, members and trainers

Accounts themselves — registering, proving an address, signing in, roles and policies, a
suspension's effect on access — are the subject of
[Identity & Access](identity-and-access-rules.md); follow the links and remaining rows below for Scheduling.

Moved to **Actors, roles and access**

- [USR-01, USR-02, USR-03, USR-04, USR-05, USR-06, USR-14](../Scheduling/business-rules/actors-roles-and-access.md#account-and-trainer-identity)
- [USR-08, USR-09, USR-13, USR-15](../Scheduling/business-rules/actors-roles-and-access.md#membership-and-enrollment)
- [USR-10, USR-11, USR-12, USR-16](../Scheduling/business-rules/actors-roles-and-access.md#session-ownership-and-access)

Moved to **Availability, travel and calendars**

- [`USR-17`, `USR-18`](../Scheduling/business-rules/availability-travel-and-calendars.md#attendance-and-teaching)

Moved to **Trainer replacement and continuity**

- [`USR-07`](../Scheduling/business-rules/trainer-replacement-and-continuity.md#temporary-cover)

**Identifiers are never swapped.** `TrainingSession.TrainerId` and the identity of a `TrainerCalendar` use Scheduling's own `TrainerId`. `OccurrenceReschedule.RescheduledBy` is a `UserId`, because it names the account that recorded the reschedule; `Enrollment.Participant` is a `UserId` too, because it names the account of the enrolled member. One is never used in place of the other.

### 2. Sessions and occurrences

Moved to **Occurrences and recurrence**

- [`SES-01`, `SES-02`, `SES-03`, `SES-05`](../Scheduling/business-rules/occurrences-and-recurrence.md#sessions-and-individual-occurrences)
- [`SES-04`, `SES-06`, `SES-07`](../Scheduling/business-rules/occurrences-and-recurrence.md#brussels-dates-and-times)
- [`SES-09`, `SES-10`, `SES-11`, `SES-12`](../Scheduling/business-rules/occurrences-and-recurrence.md#planning-and-calendar-commitments)
- [`SES-08`](../Scheduling/business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences)

#### Freeze details

Moved to **Occurrences and recurrence**

- [`SES-21`](../Scheduling/business-rules/occurrences-and-recurrence.md#sessions-and-individual-occurrences)
- [`SES-22`](../Scheduling/business-rules/occurrences-and-recurrence.md#brussels-dates-and-times)

Moved to **Session lifecycle, publication and freeze**

- [`SES-13`, `SES-14`, `SES-15`, `SES-16`, `SES-17`, `SES-18`, `SES-19`, `SES-20`](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment)

#### Planning repeated occurrences

Moved to **Occurrences and recurrence**

- [`SES-25`, `SES-26`](../Scheduling/business-rules/occurrences-and-recurrence.md#brussels-dates-and-times)
- [`SES-23`, `SES-24`, `SES-27`](../Scheduling/business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences)

Moved to **Delivery, capacity, rooms and closures**

- [`SES-28`, `SES-29`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)
- [`SES-30`, `SES-31`, `SES-32`, `SES-33`, `SES-34`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#room-closures)

Moved to **Trainer replacement and continuity**

- [`SES-35`, `SES-36`, `SES-37`, `SES-38`](../Scheduling/business-rules/trainer-replacement-and-continuity.md#requests-and-returns)

### 3. Lifecycle of a training session

Moved to **Session lifecycle, publication and freeze**

- [`LIF-01`, `LIF-02`, `LIF-03`, `LIF-04`, `LIF-05`, `LIF-06`, `LIF-07`](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#session-transitions)
- [`LIF-08`, `LIF-09`, `LIF-10`, `LIF-11`, `LIF-12`, `LIF-13`, `LIF-14`, `LIF-18`](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#statuses-and-completion)
- [`LIF-15`, `LIF-16`, `LIF-17`](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#editing-and-reading-sessions)

**Use cases**, the same in both stacks: create a session, plan an occurrence, describe the delivery, describe the enrollment period, set the minimum, set the price (#176), publish, unpublish, cancel, discard a draft, move, remove and reschedule an occurrence, read a session or the sessions of a training, read its participants (#179); open the attendance sheet of an occurrence, read it, record a mark, close it, declare the occurrence not given (section 12). The read exposes the price, the seats taken in the room and the remote participants, `EnrollmentHasBegun` (the HTTP name of `HasEverHadAnEnrollment`), `EnrollmentSettled`, `KeptForItsParticipants`, `HeldByAReplacement` (whether a replacement holds the session as it stands, SES-35), the cancellation cause and the history of reschedules. For members and visitors: read the offered sessions of a training (anonymous, #180), enroll, change the seat held for one occurrence (ENR-13), withdraw, read an enrollment and "My enrollments" (#179, #180); see section 8.

**Screens** (#181, #189): from the training's page, the trainer plans, describes and publishes a session; from the session's page, they reschedule an occurrence (reason `Planned` or `Unforeseen`, optional note), cancel the session (cause, optional note), read the paged list of participants and the reschedule history of an occurrence. From Planning the trainer opens the attendance sheet for an occurrence that has begun. Completed sessions keep their attendance history (ATT-24).

#### 3.1 Cancellation and its cause

Moved to **Cancellation and shared notifications**

- [`CAN-01`, `CAN-02`, `CAN-03`, `CAN-04`, `CAN-05`, `CAN-06`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#session-cancellation)
- [`CAN-07`, `CAN-08`, `CAN-09`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#canceling-one-occurrence)

A session is not completed merely because its last occurrence has ended: that is `IsOver`, which closes decisions such as a cancellation, a return to draft, a departure or an exclusion. What "really over" means for the business is the occurrence's outcome, in section 12 (ATT-07 to ATT-17): a session is `Completed` once every one of its occurrences has one.

### 4. Publication and the Catalog

Moved to **Session lifecycle, publication and freeze**

- [`PUB-01`, `PUB-02`, `PUB-03`, `PUB-04`, `PUB-05`, `PUB-12`](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#publication-and-the-catalog)
- [`PUB-06`, `PUB-07`, `PUB-08`, `PUB-09`, `PUB-10`, `PUB-11`](../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#enrollment-period-and-minimum)

### 5. Withdrawal of a training or a trainer: the Scheduling consumers

#### 5.1 Withdrawal rules

Moved to **Withdrawals triggered by Catalog**

- [`INT-01`, `INT-02`, `INT-03`, `INT-04`, `INT-05`, `INT-06`, `INT-07`](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts)

#### 5.2 Invariants and integration

Moved to **Withdrawals triggered by Catalog**

- [`INT-10`, `INT-11`, `INT-12`](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#sessions-kept-for-participants)
- [`INT-08`, `INT-09`, `INT-13`, `INT-14`, `INT-15`, `INT-16`, `INT-17`](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency)

#### 5.3 Effects not covered

Every session these consumers cancel goes through `TrainingSession.Cancel` and publishes `TrainingSessionCanceledIntegrationEvent` (ADR 0132, #190): the participants who held a seat in it and its trainer are told by email (NOT-01, NOT-06), and so are the colleagues who were still to teach one of its classes (NOT-55). Cancellation ends the enrollments that still held a seat (ENR-21, ADR 0135). Scheduling determines the refund due for each eligible enrollment (FIN-11–12, ADR 0182). The financial rules have yet to be settled for a suspended or deleted trainer, and for a training withheld after its session has started. When unpublishing a training first causes a session to be kept for its participants (`KeptForItsParticipants`), they receive an email confirming that their session continues (NOT-12).

### 6. TrainerCalendar and availability

Moved to **Availability, travel and calendars**

- [`CAL-01`, `CAL-02`, `CAL-03`, `CAL-04`, `CAL-05`, `CAL-06`, `CAL-07`](../Scheduling/business-rules/availability-travel-and-calendars.md#trainer-calendar)

#### Travel and unavailability

Moved to **Availability, travel and calendars**

- [`CAL-08`, `CAL-09`, `CAL-10`, `CAL-11`](../Scheduling/business-rules/availability-travel-and-calendars.md#travel-and-unavailability)
- [`CAL-12`](../Scheduling/business-rules/availability-travel-and-calendars.md#my-commitments)
- [`CAL-13`, `CAL-14`, `CAL-15`, `CAL-16`, `CAL-17`, `CAL-18`, `CAL-19`](../Scheduling/business-rules/availability-travel-and-calendars.md#calendar-downloads)

### 7. Delivery, capacity and access

Moved to **Delivery, capacity, rooms and closures**

- [`DEL-01`, `DEL-02`, `DEL-03`, `DEL-04`, `DEL-10`, `DEL-16`, `DEL-17`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#delivery-modes-and-places)
- [`DEL-05`, `DEL-06`, `DEL-07`, `DEL-08`, `DEL-09`, `DEL-15`, `DEL-18`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#capacity-and-occupancy)
- [`DEL-11`, `DEL-13`, `DEL-14`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#joining-details)
- [`DEL-12`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#remote-access-changes)

### 8. Enrollment and withdrawal

Enrollment is built. `Enrollment` is an aggregate of its own, and the session keeps the count of its seats (ADR 0127). Both stacks reach it through the same use cases (`EnrollmentChange`). The member's screens come with ADR 0128 (#180), and the trainer's list of participants with #189. The title an enrollment keeps comes with ADR 0185 (#314).

Moved to **Availability, travel and calendars**

- [`ENR-60`](../Scheduling/business-rules/availability-travel-and-calendars.md#participant-travel)

Moved to **Delivery, capacity, rooms and closures**

- [`ENR-63`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)

Moved to **Enrollment, withdrawal and history**

- [`ENR-01`, `ENR-02`, `ENR-03`, `ENR-03a`, `ENR-04`, `ENR-09`, `ENR-17`, `ENR-18`, `ENR-41`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#eligibility-and-uniqueness)
- [`ENR-05`, `ENR-06`, `ENR-13`, `ENR-16`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#taking-a-seat)
- [`ENR-07`, `ENR-08`, `ENR-10`, `ENR-11`, `ENR-12`, `ENR-14`, `ENR-15`, `ENR-19`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history)
- [`ENR-20`, `ENR-21`, `ENR-40`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#account-erasure-and-session-cancellation)
- [`ENR-22`, `ENR-23`, `ENR-24`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#offers-and-participant-lists)
- [`ENR-42`, `ENR-43`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#activity-and-attendance)
- [`ENR-49`, `ENR-50`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#agreed-title)
- [`ENR-25`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#enrollment-and-withdrawal-notices)

Moved to **Seats, prerequisites and accommodations**

- [`ENR-90`, `ENR-91`, `ENR-92`, `ENR-93`, `ENR-94`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#prerequisite-declarations)
- [`ENR-26`, `ENR-27`, `ENR-28`, `ENR-29`, `ENR-30`, `ENR-31`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#seat-changes-by-occurrence)
- [`ENR-32`, `ENR-33`, `ENR-34`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#seat-information-and-notices)
- [`ENR-85`, `ENR-86`, `ENR-87`, `ENR-88`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#consent-and-access-to-requests)
- [`ENR-89`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#room-changes-and-confidentiality)

Moved to **Waiting lists, invitations and transfers**

- [`ENR-61`](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md#late-invitations)
- [`ENR-62`](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md#enrollment-transfers)

Moved to **Pricing, refunds and departure**

- [`ENR-58`](../Scheduling/business-rules/pricing-refunds-and-departure.md#permanent-departure)

Moved to **Rescheduling and pending dates**

- [`ENR-52`, `ENR-53`, `ENR-54`, `ENR-55`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#enrollment-while-dates-are-pending)
- [`ENR-56`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#tracking-unresolved-dates)
- [`ENR-64`, `ENR-65`, `ENR-66`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#declining-a-moved-occurrence)

Moved to **Refusals, discipline and exclusions**

- [`ENR-35`, `ENR-36`, `ENR-37`, `ENR-107`](../Scheduling/business-rules/refusals-discipline-and-exclusions.md#refusal-before-the-first-start)
- [`ENR-38`, `ENR-39`](../Scheduling/business-rules/refusals-discipline-and-exclusions.md#history-and-alerts)
- [`ENR-44`, `ENR-45`, `ENR-46`](../Scheduling/business-rules/refusals-discipline-and-exclusions.md#authority-and-grounds-for-exclusion)
- [`ENR-47`, `ENR-105`](../Scheduling/business-rules/refusals-discipline-and-exclusions.md#documents-and-signatures)
- [`ENR-48`](../Scheduling/business-rules/refusals-discipline-and-exclusions.md#administrative-correction)

Moved to **Reminders and reconfirmation**

- [`ENR-59`](../Scheduling/business-rules/reminders-and-reconfirmation.md#requesting-and-recording-reconfirmation)
- [`ENR-108`](../Scheduling/business-rules/reminders-and-reconfirmation.md#withdrawal-during-reconfirmation)

Moved to **Attendance and completion**

- [`ENR-51`, `ENR-57`](../Scheduling/business-rules/attendance-and-completion.md#participant-records)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ENR-67 | A participant with a confirmed enrollment may ask to miss several classes in a row and keep their seat (`POST /Enrollment/{enrollmentId}/participation-break`). The request names each class and the one they come back for, with the start shown. It covers every class between the first one missed and the return, never the first class of the session, and no class that has begun. Without a return it is refused: leaving for good is ENR-58. No length is imposed, no notice is required beyond the first start, and no reason is asked or kept. My enrollments shows every class missed and the return before the request is sent. A date changed since it was read answers a conflict (`Enrollment.BreakChanged`), and another member’s enrollment answers `404`. Nothing changes until the trainer approves. This is no coffee break, which belongs to the hours of one class. | Implemented | ADR 0199, #329 | `ParticipationBreakTests.Request_IsAnnounced_AndChangesNothingBeforeApproval`, `ParticipationBreakTests.Request_ThatIsNoInterruptionWithAReturn_IsRefused`, `ParticipationBreakTests.Request_AroundTheFirstMissedStart_IsRefusedFromThatInstant`, `ParticipationBreakTests.Request_WithAClassNobodyCanAttend_IsRefused`, `ParticipationBreakServiceTests.ARefusal_NeverReachesTheSave`, `ParticipationBreakHandlerTests.ARefusal_NeverReachesTheSave`, `ParticipationBreakValidatorTests.Request_LeavingAClassOut_IsRefused`, `ParticipationBreakScreenTests.AskingForABreak_ShowsEveryDate_ThenSendsTheStartsShown`, `ParticipationBreakScreenTests.CancelingTheRequest_SendsNothing`, `ParticipationBreakScreenTests.ARequestThatDidNotPass_Explains_AndReadsTheListAgain` |
| ENR-68 | Only the trainer responsible for the session approves or refuses the request, from the roster (`POST /TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/participation-break/decision`), whoever teaches the classes concerned. The answer names the request that was read. If a date changed since that request, approving it answers a conflict and saves nothing: refuse it, and ask for a new one. From the first missed start on, it can only be refused. An answer is final. | Implemented | ADR 0199, #329 | `ParticipationBreakTests.Approval_CoversTheChosenClasses_AndKeepsEverySeat`, `ParticipationBreakTests.Refusal_ChangesNothing_AndLeavesRoomForAnotherRequest`, `ParticipationBreakTests.Decision_ByAnotherTrainerOrOnAnotherRequest_IsRefused`, `ParticipationBreakTests.Decision_AfterTheFirstMissedStart_CannotApprove`, `ParticipationBreakTests.AMovedClass_MakesTheRequestAndItsApprovalStale`, `ParticipationBreakServiceTests.AnApprovedBreak_ReadsTheSameForTheParticipantAndTheTrainer`, `ParticipationBreakHandlerTests.AnApprovedBreak_ReadsTheSameForTheParticipantAndTheTrainer`, `SchedulingPersistenceTests.ApprovingABreakAndMovingItsClass_OnlyOneCanCommit`, `ParticipationBreakScreenTests.AClassChangedSinceTheRequest_SaysToAskAgain`, `SessionParticipantBreaksTests.Answering_SendsTheRequestRead_AndRefreshesTheRoster`, `SessionParticipantBreaksTests.AStaleAnswer_Explains_AndRefreshesTheRoster`, `SessionParticipantBreaksTests.TheApproval_LeavesWithTheFirstClassMissed` |
| ENR-69 | A break covers classes, not dates. A class moved past the return stays missed, and one moved into the period is attended. A class canceled (CAN-07) or declined (ENR-64) inside a break stays so. When the class they come back for moves, awaits a date or is canceled, participation resumes at the first class outside the break. The enrollment stays confirmed throughout. | Implemented | ADR 0199, #329 | `ParticipationBreakTests.ApprovedBreak_FollowsItsClassesWhenTheyMove`, `ParticipationBreakTests.ApprovedBreak_FreezesTheSeatAndTheAbsence`, `OccurrenceDecisionRules.ABreak_ChangesWhoIsExpected_AndNeverWhoHoldsASeat` |
| ENR-70 | The seat of every missed class stays taken, is offered to nobody and keeps its price: a break creates no refund (FIN-13). Its hours stay a commitment, so another session at that time is refused, and an early return never is. During the break the participant reads no way in for those classes, and cannot change their seat or report an absence for them (`Enrollment.OnBreak`). An absence already reported for one is removed on approval. | Implemented | ADR 0199, #329 | `ParticipationBreakReadTests.TheMissedClass_StaysACommitment_AndItsDatesAreStillAnnounced`, `ParticipationBreakReadTests.TheRemoteRoom_IsForWhoeverIsExpectedInIt`, `ParticipationBreakReadTests.TheCalendar_MarksTheClassesMissed`, `ParticipationBreakTests.ApprovedBreak_FreezesTheSeatAndTheAbsence`, `OccurrenceDecisionRules.ABreak_ChangesWhoIsExpected_AndNeverWhoHoldsASeat`, `ParticipationBreakScreenTests.AClassOnBreak_IsMarked_AndOffersNothingToAttendIt`, `PersonalCalendarTests.AClassOnBreak_StaysInTheCalendar_MarkedSo` |
| ENR-71 | An enrollment has at most one open break, requested or approved (`Enrollment.BreakAlreadyOpen`). A request nobody answered before its first class lapses, and an approved break is over once its last class begins. Either leaves room for another. | Implemented | ADR 0199, #329 | `ParticipationBreakTests.Request_WhileOnBreak_IsRefusedUntilItsLastClassBegins`, `ParticipationBreakTests.Request_AfterALapsedOne_ReplacesIt`, `ParticipationBreakScreenTests.EachState_SaysWhereTheBreakStands` |
| ENR-72 | The participant alone may return early (`POST /Enrollment/{enrollmentId}/participation-break/return`), without approval. They get back every class of the break yet to begin, with the seat they had, and My enrollments names those classes before they confirm. One already begun stays on break. They may also take back a request nobody answered (`DELETE /Enrollment/{enrollmentId}/participation-break`). Repeating either changes nothing and announces nothing. | Implemented | ADR 0199, #329 | `ParticipationBreakTests.Return_GivesBackTheClassesNotBegun_Once`, `ParticipationBreakTests.Return_WithNothingToGiveBack_ChangesNothing`, `ParticipationBreakTests.Retract_APendingRequest_ClosesItOnce`, `ParticipationBreakServiceTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakHandlerTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakServiceTests.ARetractedRequest_LeavesTheRoster`, `ParticipationBreakHandlerTests.ARetractedRequest_LeavesTheRoster`, `ParticipationBreakScreenTests.TakingBackARequest_AsksFirst`, `ParticipationBreakScreenTests.ReturningEarly_NamesTheClassesGivenBack` |
| ENR-73 | A withdrawal, a departure, a refusal, an exclusion, a transfer, the cancellation of the session and the erasure of the account close the break in the same change. The classes already missed stay on break. Correcting an exclusion revives none of it. An account erased while the session is under way loses its pending request. | Implemented | ADR 0199, #329 | `ParticipationBreakTests.EndingTheEnrollment_ClosesTheBreak`, `PrerequisitesTests.ATransferDuringABreak_AsksFirst_ThenClosesTheBreak`, `PrerequisitesHandlerTests.ATransferDuringABreak_AsksFirst_ThenClosesTheBreak`, `ParticipationBreakTests.EndingTheEnrollment_ClosesAPendingRequest`, `ParticipationBreakTests.Reinstatement_RevivesNoBreak`, `EnrollmentErasureConsumerTests.AnErasedAccount_LeavesNoRequestToAnswer` |
| ENR-74 | A participant with a confirmed enrollment may ask to make up a class they are marked Absent from, once that class is recorded or presumed given, if they reported that absence before the class began (ATT-29, `POST /MakeUp`). Whether they asked for a justification, and what administration decided, changes nothing. Without a report, or once it is retracted, the request is refused (`MakeUp.AbsenceNotReported`) and My enrollments does not offer it. A request already open goes on. They may name the class they would like, or leave the choice to the trainer, and write no reason. A class not recorded, not given, canceled, declined or missed on break cannot be made up (`MakeUp.NotAnAbsence`), nor can one of an enrollment that ended (`Enrollment.NotActive`). | Implemented | ADR 0200, ADR 0207, #322, #417 | `MakeUpTests.Request_WithoutARecordedAbsence_IsRefused`, `MakeUpTests.Request_OfAnAbsenceNobodyReported_IsRefused`, `MakeUpTests.Request_AfterAReportAroundTheStart_NeedsItBeforehand`, `MakeUpTests.Request_OfAReportedAbsence_IsAcceptedWhateverItsJustification`, `MakeUpServiceTests.AnAbsenceNobodyReported_IsNeitherOfferedNorMadeUp`, `MakeUpHandlerTests.AnAbsenceNobodyReported_IsNeitherOfferedNorMadeUp`, `AttendanceTest.AnAbsenceNobodyReported_CannotBeMadeUp`, `MakeUpScreenTests.TheScreen_SaysThatOnlyAReportedAbsenceIsMadeUp`, `MakeUpTests.Request_OfAnAbsence_AwaitsTheTrainerAndHoldsNoPlace`, `MakeUpServiceTests.AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce`, `MakeUpHandlerTests.AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce`, `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession`, `MakeUpScreenTests.AWish_IsChosenAmongTheClasses_ThenSent`, `MakeUpScreenTests.WithoutAClass_TheChoiceIsLeftToTheTrainer`, `MakeUpScreenTests.ARefusedRequest_IsReadInTheDialog` |
| ENR-75 | The make-up class starts at most ninety days after the start of the missed one, that instant included (`MakeUp.TooLate`). A request is refused from the ninetieth day. An absence has one open request, proposal or booking at a time (`MakeUp.AlreadyOpen`) and one successful make-up at most (`MakeUp.AlreadyMadeUp`). | Implemented | ADR 0200, #322 | `MakeUpTests.Request_AroundNinetyDays_IsRefusedFromThatInstant`, `MakeUpTests.Proposal_AroundNinetyDays_AcceptsThatInstantAndNoLater`, `MakeUpReadTests.ASecondOpenRequest_IsRefusedByTheDatabase`, `MakeUpPersistenceTests.TwoRequestsForOneAbsence_OnlyOneIsStored`, `MakeUpServiceTests.ARefusal_NeverReachesTheSave`, `MakeUpHandlerTests.ARefusal_NeverReachesTheSave` |
| ENR-76 | Every trainer who has a published session of that training reads the request, and may refuse it, without a motive. Only the trainer responsible for the host session proposes one of its classes as equivalent, the one wished for or another (`POST /MakeUpRequest/{makeUpId}/proposal`). The class belongs to another published session of the same training, in which the participant holds no seat, has a date and a trainer, and has not begun. Somebody else’s session answers `404`. A suspended trainer still reads the requests and answers none. | Implemented | ADR 0200, #322 | `MakeUpTests.Proposal_OfAnotherTrainingOrTheirOwnSession_IsRefused`, `MakeUpServiceTests.ACancellationOrARefusal_LeavesTheAbsenceOpen`, `MakeUpHandlerTests.ACancellationOrARefusal_LeavesTheAbsenceOpen`, `MakeUpServiceTests.ARefusal_NeverReachesTheSave`, `MakeUpHandlerTests.ARefusal_NeverReachesTheSave`, `MakeUpRequestsTests.EveryRequest_IsReadWithWhatItWaitsFor`, `MakeUpRequestsTests.AProposal_ChoosesAmongTheTrainersOwnClassesInTime`, `MakeUpRequestsTests.Refusing_AsksFirst_ThenSaysWhatBecameOfIt`, `MakeUpRequestsTests.ASuspendedTrainer_ReadsWithoutAnswering`, `MakeUpRequestsTests.ThePageBehind_ShowsTheRequestsAgain_OnceTheyAreRead` |
| ENR-77 | The participant confirms the class proposed within three days (ENR-100), and never from its start on: both instants are excluded (`MakeUp.ProposalExpired`). They confirm the start they read and choose their seat (`POST /MakeUp/{makeUpId}/confirmation`). An expired proposal goes back to the trainers, who may answer again while a proposal is left (ENR-103). It keeps its deadline, so the participant reads that the time to confirm has passed and that the trainer may propose again, and the trainers read that it was not confirmed in time. A request opened again for another reason keeps none. | Implemented | ADR 0200, ADR 0211, #322, #389 | `MakeUpTests.Proposal_HoldsThePlaceForThreeDays_AndNeverPastTheStart`, `MakeUpTests.Confirmation_AroundTheDeadline_IsRefusedFromThatInstant`, `MakeUpTests.Confirmation_AtTheStartOrForAnotherDate_ChangesNothing`, `MakeUpScreenTests.AProposal_IsConfirmedBeforeItsDeadlineOnly`, `MakeUpTests.ReopenedRequest_KeepsNoDeadline`, `MakeUpTests.LapsedProposal_StaysLapsedWhenItsClassMoves`, `MakeUpServiceTests.AProposalNotConfirmedInTime_KeepsItsDeadlineOnBothReads`, `MakeUpHandlerTests.AProposalNotConfirmedInTime_KeepsItsDeadlineOnBothReads`, `MakeUpScreenTests.ALapsedProposal_SaysSo_AndIsNeverCalledAWish`, `MakeUpRequestsTests.ALapsedProposal_SaysSo_AndMayBeAnsweredAgain`, `MakeUpScreenTests.Confirming_SendsTheStartReadAndTheSeat_ThenTheTripAccepted`, `MakeUpScreenTests.ThePageBehind_ShowsTheNewState_OnceItIsRead` |
| ENR-78 | A make-up takes a place for that date alone, held from the proposal on (ENR-100). It starts no enrollment (ENR-01), costs nothing and creates no refund. The guest counts toward neither the participants, the minimum, the seats sold nor the completion of the host session, is not on its roster, and reads none of its other dates. | Implemented | ADR 0200, ADR 0211, #322, #389 | `MakeUpTests.Confirmation_TakesAPlaceOnThatDateOnly`, `MakeUpServiceTests.AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce`, `MakeUpHandlerTests.AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce`, `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession` |
| ENR-79 | A make-up takes only a seat in the room that is free on that date once the seats taken, the places held and the offers of the waiting list are counted (WAI-05). The proposal takes it (ENR-100). A confirmation asks the room again only when the participant chooses the other kind of seat. The remote room has no limit (ADR 0141). When two people take the last place at once, the version of the host session lets one through. A place given back goes to the waiting list first. While a guest holds the last place on one date, a new onsite enrollment in the whole session is refused (ENR-06), unless that place is held for the very person who enrolls (ENR-103). | Implemented | ADR 0200, ADR 0211, #322, #389 | `MakeUpTests.Proposal_NeverTakesAPlaceReservedForTheWaitingList`, `MakeUpTests.Confirmation_KeepsThePlaceHeld_OrLeavesItForARemoteSeat`, `MakeUpTests.Booking_OfTheLastPlace_RefusesTheNextEnrollment`, `MakeUpPersistenceTests.AGuestAndASeatChange_OnlyOneTakesTheLastPlace`, `MakeUpPersistenceTests.TwoGuests_OnlyOneTakesTheLastPlace`, `MakeUpPersistenceTests.AGuestAndAWaitingOffer_OnlyOneTakesTheLastPlace`, `MakeUpServiceTests.ARefusedConfirmation_LeavesThePlaceHeld`, `MakeUpHandlerTests.ARefusedConfirmation_LeavesThePlaceHeld`, `MakeUpScreenTests.ARefusedConfirmation_SaysWhatRemainsPossible`, `MakeUpRequestsTests.ARefusedProposal_IsReadInTheDialog`, `MakeUpScreenTests.ARefusal_IsReadBesideTheButtons`, `MakeUpRequestsTests.ALongList_HidesNeitherTheConsequenceNorTheRefusal` |
| ENR-80 | At confirmation, an overlap with another commitment is refused (USR-17), and a short trip asks for the same acceptance as an enrollment (ENR-60). From then on the class is one of the participant’s commitments, on that date only, and My commitments shows it as a make-up (CAL-12). A request and a proposal take no time. | Implemented | ADR 0200, #322 | `MakeUpTests.Confirmation_ChecksTheOtherCommitmentsOfTheParticipant`, `MakeUpReadTests.ABookedClass_IsACommitment_OnThatDateOnly`, `MakeUpScreenTests.Confirming_SendsTheStartReadAndTheSeat_ThenTheTripAccepted`, `PersonalCalendarTests.AMakeUpClass_IsMarkedSo_AndLeadsToItsEnrollment` |
| ENR-81 | The participant follows the request, the proposal and the booking on the enrollment that missed the class. Once booked, they read the way in to that class from the seat they chose, and nothing of the other dates (DEL-11). | Implemented | ADR 0200, #322 | `MakeUpServiceTests.AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce`, `MakeUpHandlerTests.AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce`, `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession`, `MakeUpScreenTests.EveryState_IsReadOnTheMissedClass`, `MakeUpScreenTests.ABookedClass_ShowsItsSeatAndWayIn_UntilItStarts` |
| ENR-82 | The participant may take back a request, a proposal or a booking until the class starts (`DELETE /MakeUp/{makeUpId}`, then `MakeUp.ClassStarted`), which releases the place at once. A repeat changes nothing. Taking back a proposal or giving up a booking uses one of their three proposals, unless its class has no date or no trainer at that moment, or moved and its new date is still unanswered (ENR-83). A request nobody answered uses none (ENR-103). After a cancellation, a refusal or a make-up they missed as well, they may ask again within the ninety days while a proposal is left. | Implemented | ADR 0200, ADR 0211, #322, #389 | `MakeUpTests.Cancellation_AroundTheStart_GivesThePlaceBackOnlyBefore`, `MakeUpServiceTests.ACancellationOrARefusal_LeavesTheAbsenceOpen`, `MakeUpHandlerTests.ACancellationOrARefusal_LeavesTheAbsenceOpen`, `MakeUpServiceTests.AMissedMakeUp_LeavesRoomForAnotherRequest`, `MakeUpHandlerTests.AMissedMakeUp_LeavesRoomForAnotherRequest`, `MakeUpScreenTests.GivingUp_AsksFirst_ThenSaysWhatBecameOfIt`, `MakeUpScreenTests.AnAbsence_StaysBesideTheClassThatMadeItUp`, `MakeUpScreenTests.GivingUpAClassWithoutADate_IsPlainlyFree` |
| ENR-83 | When the host class or its session is canceled, or its trainer declares it not given, the request opens again in the same save. When the trainer moves the class, even one already confirmed, the participant has three days for the new date, with the place held meanwhile, and never past its start. Declining that new date, or leaving it without an answer, uses none of the three proposals (ENR-103). If the new date falls outside the ninety days, the place is released and the request opens again. A class confirmed, at its new date or not, and then given up by the participant counts as one of the three, unless it has no date or no trainer at that moment. A class postponed without a date keeps the booking until its new date is known. A class that had begun before it moved keeps its guest. The host session keeps its word: it cannot return to draft (LIF-05), and that class moves only through a recorded reschedule (SES-16). | Implemented | ADR 0200, ADR 0211, #322, #389 | `MakeUpTests.LostClass_ReopensTheRequest`, `MakeUpTests.MovedClass_NeedsAFreshConfirmation`, `MakeUpTests.Proposals_AreUsedByTheParticipantAlone`, `MakeUpTests.HostSession_KeepsItsPromisesToAGuest`, `MakeUpReadTests.ACanceledHost_ReopensTheRequest`, `MakeUpReadTests.AHostClassNotGiven_ReopensTheRequest`, `MakeUpReadTests.AMovedHost_AsksForAFreshConfirmation`, `MakeUpScreenTests.APostponedClass_IsNoAppointment`, `MakeUpRequestsTests.ARequest_SaysWhetherAClassIsLostOrLeftToTheTrainer` |
| ENR-84 | When the original mark is corrected to something other than Absent, or the enrollment ends by a departure, an exclusion, a cancellation or the erasure of the account, whatever is still open closes in the same change, and a place not yet used is released. A class that has started stays as it was attended. | Implemented | ADR 0200, ADR 0211, #322, #389 | `MakeUpTests.Close_ReleasesOnlyAPlaceNotUsedYet`, `MakeUpTests.EndedEnrollment_IsAnnounced_AndMakesNothingUp`, `MakeUpReadTests.WithoutTheAbsenceOrTheEnrollment_TheMakeUpCloses`, `MakeUpReadTests.AnErasedAccount_LeavesNoPlaceBehind` |
| ENR-100 | A make-up proposal holds one place in that class for the three days the participant has to answer, and never past its start. Both deadlines are exclusive. The place is released as soon as they refuse, or within a minute of the end of that time. It goes to the waiting list first (WAI-04). A class the trainer moves keeps its place for three fresh days, and a class confirmed then given up uses one of the three proposals, except as ENR-103 says (ENR-83). A confirmation and the end of that time cannot both succeed. A participant has one make-up place in a class at most: a class where they already have one, proposed or confirmed, is not proposed again for another of their absences, and nothing changes (`MakeUp.PlaceAlreadyHeld`). | Implemented | ADR 0211, #389 | `MakeUpTests.Proposal_HoldsOnePlaceOfTheRoom_UntilNobodyAnswered`, `MakeUpTests.Proposal_HoldsThePlaceForThreeDays_AndNeverPastTheStart`, `MakeUpTests.GuestSeat_OnEveryPath_CountsOnceInTheRoomAndAmongTheGuests`, `MakeUpTests.LapsedPlace_IsGivenBackOnce_WhoeverComesFirst`, `MakeUpTests.LapsedPlace_GoesToTheWaitingListFirst`, `MakeUpServiceTests.ASecondProposal_ReplacesThePlaceNobodyConfirmed`, `MakeUpHandlerTests.ASecondProposal_ReplacesThePlaceNobodyConfirmed`, `MakeUpSettlementTests.OnlyALapsedPlace_IsGivenBack`, `MakeUpSettlementTests.ASessionThatFails_DoesNotStopTheOthers`, `MakeUpSettlementTests.AnOldProposal_WhoseSessionIsGone_IsSettledOnce`, `MakeUpReadTests.AnOldProposal_WhoseSessionIsGone_StopsNothing`, `MakeUpTests.Proposal_OfAClassWhereTheyAlreadyHaveAPlace_IsRefused`, `MakeUpReadTests.AMakeUpPlace_IsHeldFromTheProposalOn`, `MakeUpServiceTests.AClassThatAlreadyHoldsTheirPlace_IsNotProposedForAnotherAbsence`, `MakeUpHandlerTests.AClassThatAlreadyHoldsTheirPlace_IsNotProposedForAnotherAbsence`, `MakeUpPersistenceTests.AConfirmationAndTheSettlement_OnlyOneDecides`, `MakeUpPersistenceTests.TwoSettlements_GiveThePlaceBackOnce`, `HeldPlacesMigrationTests.ExistingMakeUps_CountTheirGuests_WhateverBecameOfTheirClass`, `AttendanceTest.AProposal_HoldsAPlace_AndThreeAreTheMost`, `MakeUpScreenTests.TheSeatHeld_IsChosenFirst`, `EnrollmentRules.AProposal_HoldsOnePlaceForThreeDays_AndTheThirdIsTheLast`, `TrainingSessionTests.ASeatTakenByAGuest_IsExplained_BesideTheParticipants` |
| ENR-101 | Propose a make-up in the room only when a place is free on that date: the places of the room, less the participants, the guests and the places held. That always applies. In a session held in a room alone, the places the guests leave on each date must also still allow the minimum: the capacity less the guests is never below it (`TrainingSession.GuestsLeaveTooFewSeats`, MIN-02). Otherwise the participant waits for another session. The number enrolled so far plays no part. This second limit binds until enrollment is settled (`EnrollmentSettled`), and not merely until the close: between the two the session is not confirmed yet. Once it is settled, a guest may take any free place, even if the capacity less the guests falls below the minimum. The owner decided this on 23 December 2026. A higher minimum and a smaller room, that of one occurrence held elsewhere included, are held to the same limit until the same instant. | Implemented | ADR 0211, #389 | `MakeUpTests.Proposal_InARoomAlone_LeavesTheMinimumReachable`, `MakeUpTests.Proposal_ToASecondGuest_CountsTheFirst`, `MakeUpTests.Proposal_AroundTheSettlement_IsHeldToTheMinimumUntilThen`, `MakeUpTests.Proposal_OnceEnrollmentIsSettled_StillNeedsAFreePlace`, `MakeUpTests.SmallerRoom_AroundTheSettlement_IsHeldToTheMinimumUntilThen`, `MakeUpTests.HostSession_KeepsItsMinimumReachable_WhileAGuestHoldsAPlace`, `MakeUpTests.AnotherRoom_WithTheMinimumOutOfReachAlready_IsRefusedOnlyWhenSmaller`, `MakeUpPersistenceTests.TwoGuests_OnlyOneTakesTheLastPlace`, `EnrollmentRules.AProposal_HoldsOnePlaceForThreeDays_AndTheThirdIsTheLast`, `MakeUpServiceTests.AClassThatCannotTakeAGuest_IsNotProposed`, `MakeUpHandlerTests.AClassThatCannotTakeAGuest_IsNotProposed` |
| ENR-102 | In a hybrid session whose room has no place free on that date, propose the make-up remotely, which holds a remote seat. The minimum is never at stake there, because remote participants count toward it and have no limit (ADR 0141). The participant may still choose the other seat when they confirm, if one is free by then. | Implemented | ADR 0211, #389 | `MakeUpTests.Proposal_InAFullHybridRoom_HoldsARemoteSeat`, `MakeUpTests.Confirmation_KeepsThePlaceHeld_OrLeavesItForARemoteSeat`, `MakeUpTests.Confirmation_InAFullRoom_IsRefused_AndKeepsTheRemoteSeatHeld`, `MakeUpTests.Confirmation_OfARemoteSeat_OffersThePlaceLeftToTheWaitingList`, `MakeUpServiceTests.AFullRoomOfAHybridSession_HoldsARemoteSeat`, `MakeUpHandlerTests.AFullRoomOfAHybridSession_HoldsARemoteSeat` |
| ENR-103 | A missed class gives three make-up proposals at most (`MakeUp.NoProposalLeft`), within the ninety days of ENR-75. A proposal refused, taken back or left without an answer counts, and so does a class confirmed and then given up or missed as well (ENR-82). One that the trainer cancels or moves does not count, whether the participant declines the new date or leaves it unanswered. Nor does a request taken back before any proposal, or a refusal by the trainer. A class that has no date or no trainer is lost already: declining it or giving it up then is free, and so is silence when that is still so at the end of the time to answer. If a trainer or a date was found before then, silence counts again, unless the class moved. The third one left without an answer closes the request at the end of the time to answer: from then on a new request, a proposal and a refusal are all refused, even before the place is given back. When the participant enrolls in the session that holds a place for them, by any road to a seat, the seat takes the place held, the request opens again and that uses none, unless the time to answer was over. A free place still goes to the waiting list first. Their own request for a seat there does not stop them from taking an onsite place held for them, nor does one made after it. Once a seat is reserved for them, they accept that one instead. If the enrollment is refused, the proposal and its place stay as they were. When the room is full, the training's page offers the enrollment instead of the waiting list to the one participant whose onsite place is held there, and says that it releases the place and uses none. If another class of that session has no room, the reason is read and the waiting list is offered again. Everybody else reads a full room. The participant and the trainer read how many are left. Proposals refused or left unanswered before this rule are not counted. | Implemented | ADR 0211, #389 | `MakeUpTests.Proposals_AreUsedByTheParticipantAlone`, `MakeUpTests.ThirdProposal_LeftUnanswered_ClosesTheAbsence`, `MakeUpTests.ThirdClass_Missed_LeavesNoFurtherRequest`, `MakeUpServiceTests.ThreeProposalsRefused_LeaveNothingToAskFor`, `MakeUpHandlerTests.ThreeProposalsRefused_LeaveNothingToAskFor`, `MakeUpTests.Enrollment_OfWhoeverHasAPlaceHeld_TakesItsPlace`, `MakeUpTests.Enrollment_OfWhoeverHasTheLastPlaceHeld_NeverOvertakesTheWaitingList`, `MakeUpTests.Enrollment_OfWhoeverHasTheLastPlaceHeld_IsNotStoppedByTheirOwnRequestForASeat`, `MakeUpTests.Enrollment_AroundTheDeadline_GivesBackEveryPlaceHeld`, `MakeUpTests.TwoPlacesAlreadyHeldInOneClass_AreGivenBackOneByOne`, `MakeUpTests.Enrollment_InTheRoom_GivesBackTheRemoteSeatHeld`, `MakeUpTests.Enrollment_BesideAnOldProposalWithoutASeat_GivesNoPlaceBack`, `MakeUpTests.ANewProposal_AfterAMovedOneNobodyAnswered_CountsAgain`, `MakeUpTests.Silence_WhenTheClassChangesAtTheDeadline_CountsAsItStoodUntilThen`, `MakeUpTests.MovedClass_AroundNinetyDays_KeepsThePlaceAtThatInstant`, `MakeUpServiceTests.TheThirdSilence_ClosesTheRequest_BeforeTheSettlement`, `MakeUpHandlerTests.TheThirdSilence_ClosesTheRequest_BeforeTheSettlement`, `MakeUpServiceTests.Enrolling_WhereAPlaceIsHeldForThem_TakesTheSeatInItsPlace`, `MakeUpHandlerTests.Enrolling_WhereAPlaceIsHeldForThem_TakesTheSeatInItsPlace`, `MakeUpServiceTests.ARefusedEnrollment_LeavesTheProposalAndItsPlace`, `MakeUpHandlerTests.ARefusedEnrollment_LeavesTheProposalAndItsPlace`, `MakeUpServiceTests.EnrollingBesideAnotherMembersProposal_LeavesItAlone`, `MakeUpHandlerTests.EnrollingBesideAnotherMembersProposal_LeavesItAlone`, `MakeUpServiceTests.EnrollingInAnotherSession_LeavesTheProposalAlone`, `MakeUpHandlerTests.EnrollingInAnotherSession_LeavesTheProposalAlone`, `MakeUpReadTests.AProposal_IsFoundForItsParticipant_InItsSessionAlone`, `MakeUpScreenTests.TheClassOfAReopenedRequest_IsNoLongerAMakeUp_WhateverBecameOfIt`, `MakeUpPersistenceTests.AnEnrollmentAndTheirAnswer_OnlyOneDecides`, `HeldPlaceEnrollmentTests.TheirOwnHeldPlace_IsOfferedInsteadOfTheWaitingList`, `HeldPlaceEnrollmentTests.WithoutAPlaceHeldInThatRoom_TheSessionIsFull`, `HeldPlaceEnrollmentTests.AVisitor_ReadsAFullSession_AndNoEnrollmentIsAskedFor`, `HeldPlaceEnrollmentTests.ARefusal_SaysWhy_AndLeavesAConsistentPage`, `HeldPlaceEnrollmentTests.APlaceLostWhileThePageStayedOpen_IsNoLongerOffered`, `HeldPlaceEnrollmentTests.AnEarlierOfferArrivingLast_IsIgnored`, `HeldPlaceEnrollmentTests.ATransfer_ListsAFullSessionOnlyWhenItHoldsTheirPlace`, `AttendanceTest.AProposal_HoldsAPlace_AndThreeAreTheMost`, `MakeUpScreenTests.AMissedClass_SaysHowManyProposalsAreLeft`, `MakeUpRequestsTests.EveryRequest_IsReadWithWhatItWaitsFor`, `EnrollmentRules.AProposal_HoldsOnePlaceForThreeDays_AndTheThirdIsTheLast`, `MakeUpScreenTests.TheThirdLapse_SaysThatTimeRanOut` |
| ENR-104 | In a new session of the training, propose a make-up only once enrollment is open to everybody, after the priority of the waiting list (WAI-12). Before that instant the proposal is refused (`TrainingSession.EnrollmentNotOpen`) and the trainer’s dialog does not list the session. A place already held stays when the trainer then moves the opening later, and its participant may still confirm before that opening. The trainer still says which class is equivalent (ENR-76). | Implemented | ADR 0211, #389 | `MakeUpTests.Proposal_AroundTheOpeningOfEnrollment_WaitsForIt`, `MakeUpTests.Proposal_WhileWaitingMembersHoldEverySeat_WaitsForTheOpeningThatFreesThem`, `MakeUpTests.PlaceHeld_WhenTheOpeningMovesLater_StaysAndMayBeConfirmedBeforeIt`, `MakeUpRequestsTests.AProposal_ChoosesAmongTheTrainersOwnClassesInTime`, `MakeUpServiceTests.AClassThatCannotTakeAGuest_IsNotProposed`, `MakeUpHandlerTests.AClassThatCannotTakeAGuest_IsNotProposed` |
| ENR-106 | A make-up class the participant missed as well stays in My commitments (CAL-12), shown like any other class they missed, even once they ask for another make-up (ENR-82). It leaves with the enrollment it belongs to (RET-01). | Implemented | #422 | `PersonalCalendarQueryTests.AMissedMakeUpClass_StaysInTheHistory_OnceAnotherIsAskedFor`, `PersonalCalendarQueryTests.ASecondMakeUpClass_ShowsBesideTheMissedOne_UntilTheirEnrollmentExpires`, `PersonalCalendarQueryTests.AMakeUpClassNeverHeldOrLost_IsNotShown`, `PersonalCalendarExportTests.AMissedMakeUpClass_StaysHeldOnce_AsTheCalendarShows`, `AttendanceTest.AMissedMakeUpClass_StaysInMyCommitments_BesideTheNextOne` |

The existence of `Enrollment` does not mean that an enrollment can wait for a payment: ADR 0127 kept that state for a later decision, and no payment exists. The two other questions it left open have been answered since: an enrollment is canceled with its session (ENR-21, ADR 0135), and a participant changes the seat they hold for one occurrence without the enrollment changing state (ENR-13, ADR 0142).

#### Waiting list

Scheduling reserves onsite seats across all dates ([ADR 0172](../adr/0172-offer-a-place-in-a-full-room-to-the-next-waiting-member.md)).
A full room prevents direct onsite enrollment (ENR-06).
WAI-01 through WAI-06 describe ordinary offers while enrollment is open.
ENR-61 sets the authorization and deadline for a new invitation after closing.
WAI-12 through WAI-14 say who is served before the next session of the training opens, and WAI-16 what declining a seat or not answering costs ([ADR 0213](../adr/0213-serve-the-members-who-waited-before-the-next-session-opens.md)).

Moved to **Waiting lists, invitations and transfers**

- [`WAI-01`, `WAI-02`, `WAI-03`, `WAI-08`](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md#joining-the-waiting-list)
- [`WAI-04`, `WAI-05`, `WAI-06`, `WAI-07`, `WAI-15`](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md#offering-and-releasing-seats)
- [`WAI-09`, `WAI-10`, `WAI-11`](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md#private-invitations-and-email)
- [`WAI-12`, `WAI-13`, `WAI-14`, `WAI-16`](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md#priority-for-another-session)

#### Feedback after a session

Participants rate the trainer and the training of a completed session, and may comment on each. An answer
counts as soon as it is written. The platform keeps who wrote it and shows them to nobody
([ADR 0220](../adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)). Anybody reads the ratings and
comments on the public pages of the trainer and of the training
([ADR 0223](../adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md)).
Anybody reports an insulting or discriminatory comment. The administration removes the whole answer, which warns its author
([ADR 0222](../adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md)). A warning counts for 90 days, and the third
active one suspends stars and comments for 90 days ([ADR 0225](../adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)).
Each comment on those pages has a button that reports it
([ADR 0224](../adr/0224-give-each-public-comment-an-identifier-of-its-own.md)).

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ENR-95 | When a session becomes `Completed` (ATT-12), ask for the opinion of each participant whose enrollment is still confirmed and who is marked `Present` or `Late` at one class or more. A class declared `NotGiven` or interrupted counts for nobody. A class missed on break (ENR-67) is no presence either, and the other classes decide. A class made up in another session (ENR-74) counts for neither session: the guest is not enrolled where they catch up, and their absence stays recorded. Answers are accepted for 14 days from the completion and refused from that exact instant. The marks are read as they are now: a correction during the 14 days gives or removes the right to answer, and an answer already given stays, counts and can still be changed (ENR-110). A suspension (ENR-118) moves none of these dates: a survey that closes meanwhile is lost to the member, and one still open at the end can be answered. A session completed before this rule has no survey. | Implemented | ADR 0220, ADR 0199, ADR 0200, ADR 0225, #364, #471, #482 | `FeedbackSurveyTests.Answer_AroundTheDeadline_IsAcceptedOnlyBeforeIt`, `FeedbackSurveyTests.Answer_DependsOnOneAttendedClass`, `MakeUpTests.AttendedMakeUp_InvitesToNoSurvey`, `FeedbackSurveyTests.Answer_AfterABreak_DependsOnTheClassesAttended`, `FeedbackSurveyTests.Invites_AfterAnEarlyReturn_CountsTheClassGivenBack`, `FeedbackSurveyTests.Answer_WithoutAnAttestedPresence_IsRefused`, `FeedbackSurveyTests.Answer_FollowsTheMarkAsCorrected_AndKeepsWhatWasGiven`, `FeedbackSurveyTests.Answer_AfterLeavingTheSession_IsRefused`, `FeedbackApplicationServiceTests.AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange`, `FeedbackHandlerTests.AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange` |
| ENR-96 | An answer rates the trainer and the training separately, each from 1 to 5 whole stars. Both ratings are required and zero does not exist. The training is judged against its description, its prerequisites and its topics. An enrollment holds one answer at most. Of two first answers it sends at once, one is recorded and the other is refused, while two participants who answer at once are both recorded. An answer never changes attendance, a grade or an enrollment. | Implemented | ADR 0220, #471 | `FeedbackAnswerTests.Ratings_GoFromOneToFive`, `FeedbackSurveyPersistenceTests.TwoAnswersOfOneEnrollmentAtOnce_CountOnce`, `FeedbackApplicationServiceTests.AnAnswerThatLosesTheRace_IsAConflict`, `FeedbackHandlerTests.AnAnswerThatLosesTheRace_IsAConflict`, `FeedbackAnswerTests.Give_ByAnInvitedParticipant_KeepsBothReviewsAndTheAuthor_WithoutAnEvent`, `FeedbackSurveyPersistenceTests.TwoParticipantsAnsweringAtOnce_AreBothRecorded`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce` |
| ~~ENR-97~~ | No link was kept between an answer and its author: the ratings were added to totals and the answer was dropped. Reversed by the business: a comment that will be published has to be changed, moderated and erased. Replaced by ENR-111. | Withdrawn | ADR 0220, #471 | — |
| ENR-98 | An answer counts as soon as it is written. The trainer of the session and the administration read two averages, the trainer's and the training's, to one decimal, from the first answer, whether the survey is open or closed. Until somebody has answered they read that there is no answer yet, never 0. They always read when the survey closes. This reading holds no comment, nor how many answered, nor who did. The comments are on the public pages, for them as for anybody (ENR-127). | Implemented | ADR 0220, #471 | `FeedbackApplicationServiceTests.AnotherTrainerOrASessionWithoutASurvey_FindsNothing`, `FeedbackHandlerTests.AnotherTrainerOrASessionWithoutASurvey_FindsNothing`, `FeedbackApplicationServiceTests.TheAdministration_PagesEverySurvey_TheLatestToCloseFirst`, `FeedbackHandlerTests.TheAdministration_PagesEverySurvey_TheLatestToCloseFirst`, `FeedbackSurveyTests.Averages_ExistFromTheFirstAnswer`, `FeedbackSurveyTests.Averages_KeepEachSubjectToOneDecimal`, `FeedbackApplicationServiceTests.ASecondAnswer_MovesTheAverages_WhileTheSurveyIsOpen`, `FeedbackHandlerTests.ASecondAnswer_MovesTheAverages_WhileTheSurveyIsOpen`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce`, `SessionFeedbackTests.BothAverages_AreShownFromTheFirstAnswer`, `SessionFeedbackTests.WithoutAnAnswer_NoAverageIsShown`, `SessionFeedbackTests.TheClosing_IsSaidBeforeAndAfter` |
| ~~ENR-99~~ | An answer was final, and it stayed in the totals after its account was erased. Reversed by the business. Replaced by ENR-110 (change), ENR-112 (deletion) and ENR-113 (erasure). | Withdrawn | ADR 0220, #471 | — |
| ENR-109 | Each rating takes an optional comment. Spaces around it are removed, a blank one counts as none, and one longer than 1,000 characters is refused. It is published without the name of its author (ENR-127). The administration reads it with its report (ENR-116). | Implemented | ADR 0220, ADR 0223, #471 | `FeedbackAnswerTests.Comment_IsTrimmed_AndABlankOneIsNone`, `FeedbackAnswerTests.Comment_HasAThousandCharactersAtMost`, `FeedbackApplicationServiceTests.AnInvalidReview_IsRefusedWithoutASave`, `FeedbackHandlerTests.AnInvalidReview_IsRefusedWithoutASave`, `FeedbackSurveyStorageTests.AnAnswer_ComesBackAsItWasWritten_ToItsAuthorAlone` |
| ENR-110 | The author reads their own answer, and replaces it whole until the survey closes: both ratings and both comments. From that exact instant a change is refused. The averages follow at once. Of two changes sent at once, one is kept and the other is refused. A mark corrected to absent takes away neither the answer nor the right to change it. A suspension stops every change until its end (ENR-118), and a removal takes the answer away for good (ENR-120). | Implemented | ADR 0220, #471 | `FeedbackAnswerTests.Change_ReplacesTheWholeAnswer_UntilTheClosing`, `FeedbackApplicationServiceTests.APresentParticipant_Answers_ThenReplacesTheirAnswer`, `FeedbackHandlerTests.APresentParticipant_Answers_ThenReplacesTheirAnswer`, `FeedbackApplicationServiceTests.AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange`, `FeedbackHandlerTests.AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange`, `FeedbackSurveyPersistenceTests.AChange_AgainstAnotherChangeOrADeletion_IsRefused`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce`, `FeedbackTests.AnAnswerAlreadyGiven_IsPrefilledAndChanged`, `FeedbackTests.AfterTheClosing_TheAnswerIsReadOnly` |
| ENR-111 | Keep the member ID of whoever gave an answer and show it to nobody. No screen, response, notice or event says who answered or who wrote a comment, to the trainer, the administration, another participant or the public. Before sending, the form says that an administrator can look up who wrote an offensive comment, and that a trainer can guess who answered in a small group. That search is recorded, and only for a removed comment (ENR-121). [What remains possible](participant-retention.md#feedback-after-a-session) is written down. | Implemented | ADR 0220, #471 | `FeedbackRules.NoEvent_TellsThatSomebodyAnswered`, `FeedbackRules.OnlyTheAnswerAndItsRepository_ReadWhoGaveIt`, `FeedbackRules.NoReadOfASurvey_NamesAParticipant`, `FeedbackApplicationServiceTests.SomebodyElsesEnrollment_IsNotFound`, `FeedbackHandlerTests.SomebodyElsesEnrollment_IsNotFound`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce`, `FeedbackTests.BeforeSending_ThePageSaysWhatBecomesOfTheAnswer` |
| ENR-112 | The author deletes their answer whenever they want, also after the closing and during a suspension (ENR-118), unless the administration removed it first (ENR-120). Its stars leave the averages and its comments are erased at once. A report of one of them ends, and there is no warning. While the survey is open they may answer again. | Implemented | ADR 0220, #471 | `FeedbackApplicationServiceTests.ADeletedAnswer_LeavesTheAverages_AndMayBeGivenAgainWhileOpen`, `FeedbackHandlerTests.ADeletedAnswer_LeavesTheAverages_AndMayBeGivenAgainWhileOpen`, `FeedbackApplicationServiceTests.OnceClosed_TheAnswerIsReadAndDeleted_ButNotChanged`, `FeedbackHandlerTests.OnceClosed_TheAnswerIsReadAndDeleted_ButNotChanged`, `FeedbackSurveyStorageTests.ADeletedAnswer_LeavesNoRow`, `FeedbackApplicationServiceTests.ASuspendedMember_DeletesAnEarlierAnswer_AndChangesNothing`, `FeedbackHandlerTests.ASuspendedMember_DeletesAnEarlierAnswer_AndChangesNothing`, `FeedbackTests.AConfirmedDeletion_RemovesTheAnswer` |
| ENR-113 | Erasing an account deletes every answer it gave, also after the closing and whatever became of the enrollment (ERA-05). Those the administration removed go too (ENR-119). A second delivery of the fact changes nothing. | Implemented | ADR 0220, #471 | `FeedbackErasureConsumerTests.AnErasedAccount_TakesAllItsAnswersWithIt`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce` |
| ENR-114 | When an enrollment is unlinked from its participant (RET-04), its answer is unlinked from its author in the same save. The stars and the comments stay, and nobody can change or delete them any more. A session on hold and report-only mode leave both links in place. | Implemented | ADR 0220, ADR 0184, #471 | `FeedbackAnswerTests.UnlinkAuthor_LeavesTheReviews_AndNamesNobody`, `ParticipantRetentionWorkerTests.Unlinking_ForgetsWhoAnsweredTheSurvey_InTheSamePass` |
| ENR-115 | Anybody who reads a comment may report it as insulting or as discriminatory: a visitor without an account, the trainer it is about or another member. There is no other ground, and a low rating is none. Stars without a comment cannot be reported. The platform keeps no trace of who reported. One visitor reports ten comments at most in fifteen minutes. | Implemented | ADR 0222, #471 | `CommentReportTests.AnUnknownGround_IsRefused`, `CommentReportTests.ReportComment_WithoutAText_FindsNothing`, `CommentModerationChangeTests.AReportWithoutAGroundOrAComment_IsRefused`, `CommentModerationMigrationTests.ExistingComments_CanBeReported_EachOnItsOwn`, `BffTests.Only_the_report_of_a_comment_is_open_to_a_visitor`, `BffTests.A_visitors_eleventh_report_of_a_comment_is_refused_at_this_door`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| ENR-116 | A reported comment stays where it is until an administrator decides. Reporting it again meanwhile succeeds and changes nothing. If its author rewrites it, the report still waits and the administrator judges the new text. If its author takes the comment away or deletes the answer, the report ends. | Implemented | ADR 0222, #471 | `CommentReportTests.ReportComment_LeavesTheCommentReadable_UntilADecision`, `CommentReportTests.ReportComment_AlreadyWaiting_KeepsTheFirstReport`, `CommentReportTests.Change_OfAReportedComment_LeavesTheReportWaiting`, `CommentReportTests.Change_WithoutTheReportedComment_EndsItsReport`, `CommentModerationChangeTests.ASecondReport_WritesNothing`, `FeedbackSurveyPersistenceTests.TwoReportsAtOnce_CountOnce` |
| ENR-117 | An administrator keeps a reported comment or removes it. A removal is for insulting or discriminatory words, never for a negative opinion. It takes the whole answer: both ratings leave the averages, and both comments leave the pages. Outside a suspension it gives its author one warning, even when both comments are at fault, from the instant of the decision (ENR-118). A kept comment cannot be reported again until its author rewrites it. Of two administrators who decide at once, the second is refused. The decision keeps who took it and when, and every administrator reads it, as long as the removed answer is kept (ENR-119). | Implemented | ADR 0222, ADR 0225, #471, #482 | `CommentReportTests.Remove_KeepsTheWholeAnswerForTheAdministration`, `CommentModerationChangeTests.EachRemovedAnswer_IsOneWarning`, `CommentReportTests.KeepComment_HoldsForThatTextAlone`, `CommentReportTests.ASecondDecision_IsRefused`, `CommentReportTests.AnUnknownDecision_IsRefused`, `CommentModerationChangeTests.ARemoval_TakesTheWholeAnswer_AndKeepsItForTheAdministration`, `CommentModerationChangeTests.AKeptComment_ChangesNothingForItsAuthor`, `CommentModerationChangeTests.ADecisionOutOfTurn_IsRefused`, `CommentModerationChangeTests.ThePages_FollowTheWorkOfTheAdministration`, `FeedbackSurveyPersistenceTests.TwoDecisionsAtOnce_CountOnce`, `CommentReportsTests.ADecision_IsConfirmedOnTheLatestWords`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| ENR-118 | A warning is active for 90 × 24 hours from the decision that gave it, that last instant excluded. Then it no longer counts, nobody reads it any more, and it is erased (RET-07). The decision that brings a member to three active warnings suspends their right to answer surveys, at once and for 90 × 24 hours, whenever the earlier warnings end. During the suspension they give no answer, not even stars alone, and change none of their earlier ones. They still read or delete them, and the rest of their account does not change. The server decides at the instant it handles the answer. An answer removed meanwhile gives no warning, then or later, and does not move the end. At the exact end they may answer again and have no active warning, and nobody has to do anything. Nobody can contest a warning or a suspension, extend it or end it early. Of two removals decided at once for one member, the second is refused. | Implemented | ADR 0225, #471, #482 | `FeedbackRightTests.Warn_AThirdTime_SuspendsForNinetyDays_WhateverEndsMeanwhile`, `FeedbackRightTests.Warn_AtTheExactEndOfTheFirstWarning_SuspendsNothing`, `FeedbackRightTests.Warn_JustBeforeTheEndOfTheFirstWarning_Suspends`, `FeedbackRightTests.Warn_DuringASuspension_CostsNothingMore`, `FeedbackRightTests.Give_DuringASuspension_IsRefused_StarsIncluded`, `FeedbackRightTests.Change_DuringASuspension_IsRefused_AndLeavesTheAnswer`, `FeedbackApplicationServiceTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `FeedbackHandlerTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `FeedbackSurveyPersistenceTests.TwoRemovalsForOneMemberAtOnce_NeverReadTheSameWarnings`, `AttendanceTest.ASuspendedMember_ReadsUntilWhen_AndAnswersAgainAtTheEnd`, `FeedbackTests.ASuspendedMember_ReadsTheEnd_AndIsOfferedNoForm`, `FeedbackTests.ASuspendedMember_ReadsAndDeletesTheirAnswer_WithoutChangingIt` |
| ENR-119 | A removed answer forgets its author when its enrollment is unlinked (RET-04), like any other answer (ENR-114). If the warning it gave may still be active, the removed answer is deleted instead, with the trace of the decision, because the instant of the removal would lead to the warned member. That warning runs to its own end. Erasing an account deletes the answers of that account the administration removed, its warnings and its suspension (ERA-05). | Implemented | ADR 0225, ADR 0184, #471, #482 | `FeedbackErasureConsumerTests.AnErasedAccount_TakesItsRemovedAnswersAndWarningsWithIt`, `CommentReportTests.UnlinkAuthor_ForgetsWhoAnswered_AndRefusesTheSearch`, `ParticipantRetentionWorkerTests.Unlinking_DeletesARemovedAnswer_WhileItsWarningCounts`, `ParticipantRetentionWorkerTests.Unlinking_ForgetsWhoseAnswerWasRemoved_OnceItsWarningHasEnded`, `FeedbackRightTests.MayCount_StopsAtTheExactEndOfTheWarning`, `FeedbackRightStorageTests.TheRow_DoesNotSayWhenItWasWritten`, `FeedbackRightMigrationTests.ExistingRemovals_CountFromTheirOwnDecisions`, `CommentModerationChangeTests.ARemovedAnswerErasedWithItsAccount_LeavesNobodyToFind` |
| ENR-120 | Once the administration removed an answer, its author can neither read, change nor delete it, and gives no other answer for that session, not even stars. The end of a suspension changes nothing to that. Their page says so, and no reminder asks them for one. | Implemented | ADR 0222, #471 | `CommentReportTests.Give_AfterARemoval_IsRefusedForThatSessionAlone`, `FeedbackApplicationServiceTests.TheAuthorOfARemovedAnswer_CanNeitherDeleteNorReplaceIt`, `FeedbackHandlerTests.TheAuthorOfARemovedAnswer_CanNeitherDeleteNorReplaceIt`, `FeedbackSurveyPersistenceTests.ARemovalAgainstADeletion_LetsTheFirstWin`, `FeedbackRemindersTests.ARemovedAnswer_IsNotReminded`, `FeedbackTests.ARemovedAnswer_IsSaidAndNothingIsLeftToDo`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| ENR-121 | An administrator may look for the author of a removed comment, and of no other. They give a reason of 1 to 500 characters. The search is recorded with their name, the instant and the reason before it answers, and every administrator reads that record. Only the one who made the search reads what it answers, a member ID without a name. The record never holds it. | Implemented | ADR 0222, #471 | `CommentReportTests.ASearch_NamesTheRemovedAnswerAndWhoAsked`, `CommentReportTests.AReason_HasFrom1To500Characters`, `CommentModerationChangeTests.ASearch_IsRecorded_AndAnswersWhoeverMadeIt`, `CommentModerationChangeTests.ASearchWithoutAReasonOrARemoval_IsRefused`, `FeedbackRules.OnlyTheWarningAndTheRecordedSearch_ReadWhoWroteARemovedAnswer`, `FeedbackRules.TheAuthorOfARemovedAnswer_IsAskedForThroughASearchAndWhoeverMadeIt`, `CommentReportsTests.ASearch_ShowsTheMemberToWhoeverAsked`, `CommentReportsTests.ARemovedComment_SaysEverythingButItsAuthor`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| ENR-122 | A reported comment whose author was unlinked (ENR-114) is removed like the others, and nobody is warned. A search is refused for any removed answer whose author is forgotten (ENR-119), because the platform no longer knows who wrote it. | Implemented | ADR 0222, ADR 0225, #471, #482 | `CommentReportTests.Remove_WithoutAnAuthor_WarnsNobody`, `CommentModerationChangeTests.TheRemovalOfAForgottenAuthorsComment_BindsNobody`, `CommentReportTests.UnlinkAuthor_ForgetsWhoAnswered_AndRefusesTheSearch`, `CommentReportsTests.ASearchNotMade_FindsNobody` |
| ENR-123 | Each comment on a public page has a button that reports it, for a visitor as for anybody. The reader sees the comment again and chooses between insulting and discriminatory. They read that a bad opinion or few stars are no reason, that an administrator decides, that the comment stays until then, and that the platform does not keep who reported it. A comment that is gone, or that an administrator already kept, can no longer be reported: the reader is told, and the page is read again. After too many reports they are asked to wait. | Implemented | ENR-115, ENR-116, ADR 0222, ADR 0224, #471 | `ReportCommentDialogTests.Opened_TheDialogAsksForAGround`, `ReportCommentDialogTests.Sending_ReportsTheCommentForTheChosenGround`, `ReportCommentDialogTests.Leaving_ReportsNothing`, `ReportCommentDialogTests.ACommentThatCannotBeReportedAnyMore_LeavesOnlyTheWayOut`, `ReportCommentDialogTests.ARefusalThatPasses_LetsTheReaderTryAgain`, `ReviewsTests.Reporting_NamesTheChosenComment_AndLeavesItOnThePage`, `ReviewsTests.ReportingACommentThatIsGone_ReadsThePageAgain`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| ENR-125 | Anybody, signed in or not, reads on the public page of a training what its participants thought of it (`GET /Review/trainings/{trainingId}`), and on a trainer's what they thought of the trainer (`GET /Review/trainers/{trainerId}`). An answer is published as soon as it is written, even alone. A change or a deletion shows at the next read. The pages have no other source than the answers. | Implemented | ADR 0062, ADR 0223, #471 | `ReviewApplicationServiceTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `ReviewHandlerTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic`, `BffTests.The_reviews_of_a_public_page_are_read_without_a_session`, `CatalogTrainingTests.Renders_ShowsTheReviewsOfTheTraining_AndNoneOnceItIsNotOnOffer`, `TrainerProfileTests.Renders_ShowsTheReviewsOfTheTrainer_AndNoneOnceTheProfileIsGone` |
| ENR-126 | The average of the stars is read to one decimal, with the range the number of ratings falls in: fewer than 5, 5 or more, 20 or more, 100 or more. The exact number is never told. Before the first rating the page says that there are none yet, and shows no average. | Implemented | ADR 0223, #471 | `PublicRatingTests.Create_ForSomeRatings_TellsTheRangeTheyFallIn`, `PublicRatingTests.Create_ForSomeRatings_AveragesThemToOneDecimal`, `PublicRatingTests.Create_WithoutARating_IsRefused`, `ReviewApplicationServiceTests.WithoutAnAnswer_ThereIsNoRating`, `ReviewHandlerTests.WithoutAnAnswer_ThereIsNoRating`, `ReviewsTests.TheAverage_ComesWithItsRange`, `ReviewsTests.WithoutARating_ThePageSaysSo`, `ReviewsTests.AFailure_IsNotAnAbsenceOfRatings` |
| ENR-127 | Comments are read by numbered pages of five, the latest first, and a changed one keeps its place. Each comes with its text and an identifier of its own, which a report names. Nothing says who wrote it, when, about which session, with how many stars, or that the same participant also commented on the other page. The pages do say how many comments there are. The reviews are asked for once the page is open, so that no search engine keeps a comment its author has deleted. | Implemented | ADR 0223, ADR 0224, #471 | `PublishedReviewsTests.Comments_ArePagedLatestFirst_WithoutTheAnswersThatHaveNone`, `PublishedReviewsTests.AChangedComment_KeepsItsPlace_AndACommentTakenBackLeavesItsStars`, `ReviewApplicationServiceTests.TheSecondPage_HoldsTheOldestComments`, `ReviewHandlerTests.TheSecondPage_HoldsTheOldestComments`, `FeedbackSurveyPersistenceTests.ThePublicReviews_AreAddedUpAndPagedByTheServer`, `FeedbackRules.ThePublicReviews_TellNothingAboutAnAnswerButItsText`, `FeedbackRules.ThePublicReviews_AreDefinedOnce_ForBothStacks`, `ReviewsTests.TwelveComments_AreReadFiveAtATime`, `ReviewsTests.AComment_IsShownAsItWasTyped`, `ReviewsTests.AFailedPage_LeavesTheCommentsOnScreen_UntilAnotherOneAnswers`, `ReviewsTests.AnEarlierPageAnsweringLast_IsDropped`, `ReviewsTests.APageThatNoLongerExists_LeadsToTheLastOne`, `BffTests.A_prerendered_page_leaves_the_reviews_to_the_browser` |
| ENR-128 | Reviews are read as long as the page they are on is public. Those of a training that is not on offer, or of a trainer with no public page, are not found, and they come back with the page. A review follows the session it is about: a training that moves to another trainer keeps its ratings and comments (XFR-01), and its former trainer keeps theirs. | Implemented | ADR 0223, #471 | `ReviewApplicationServiceTests.WithoutItsPublicPage_NothingIsFound`, `ReviewHandlerTests.WithoutItsPublicPage_NothingIsFound`, `PublishedReviewsTests.Ratings_FollowTheTrainingAndTheTrainerOfTheirSession`, `AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic`, `ReviewsTests.OnceTheSubjectIsNotFound_TheSectionLeavesThePage` |
| ENR-129 | A signed-in member reads whether they may answer surveys, until when they may not, and each active warning with the instant of the decision, its end and its ground (`GET /FeedbackRight`). Nothing there gives the removed words, the session, the administrator or whoever reported, nor a warning or a suspension that has ended. Their enrollments give the end of the suspension beside each survey. Nobody reads the situation of another member, the administration included. | Implemented | ADR 0225, #482 | `FeedbackApplicationServiceTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `FeedbackHandlerTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `FeedbackRightStorageTests.AnInvitation_SaysUntilWhenItsParticipantIsSuspended`, `FeedbackRules.WhatCountsAgainstAMember_IsReadForThemAlone`, `AttendanceTest.ASuspendedMember_ReadsUntilWhen_AndAnswersAgainAtTheEnd`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone`, `FeedbackRightTests.ASuspendedMember_ReadsTheEndFirst_ThenEachActiveWarning`, `FeedbackRightTests.AMemberWithoutAWarning_ReadsOnlyThatTheyMayAnswer`, `EnrollmentsTests.ASuspendedMember_IsOfferedNoSurvey_AndReadsWhichOnesTheyCanStillAnswer` |

### 9. Price and refunds

The price belongs to the session (ADR 0124); the training can only suggest one (ADR 0125). Scheduling determines full and partial refunds from each agreed price. No money changes hands.

Moved to **Pricing, refunds and departure**

- [`FIN-01`, `FIN-02`, `FIN-03`, `FIN-17`, `FIN-18`](../Scheduling/business-rules/pricing-refunds-and-departure.md#session-price-and-vat)
- [`FIN-05`, `FIN-06`, `FIN-19`, `FIN-20`, `FIN-21`](../Scheduling/business-rules/pricing-refunds-and-departure.md#indicative-and-agreed-prices)
- [`FIN-07`, `FIN-08`, `FIN-09`, `FIN-10`, `FIN-11`, `FIN-12`, `FIN-13`, `FIN-16`, `FIN-25`](../Scheduling/business-rules/pricing-refunds-and-departure.md#refund-calculation-and-delivery-evidence)
- [`FIN-14`, `FIN-26`, `FIN-27`, `FIN-29`](../Scheduling/business-rules/pricing-refunds-and-departure.md#withdrawal-deadline-and-confirmation)
- [`FIN-22`, `FIN-28`](../Scheduling/business-rules/pricing-refunds-and-departure.md#transfers-and-declined-occurrences)
- [`FIN-23`, `FIN-24`](../Scheduling/business-rules/pricing-refunds-and-departure.md#refusal-and-exclusion)
- [`FIN-04`, `FIN-15`](../Scheduling/business-rules/pricing-refunds-and-departure.md#withdrawn-pricing-rules)

### 10. Rescheduling an occurrence

Moved to **Rescheduling and pending dates**

- [`RES-01`, `RES-02`, `RES-03`, `RES-04`, `RES-11`, `RES-12`, `RES-13`, `RES-15`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#when-an-occurrence-can-move)
- [`RES-05`, `RES-06`, `RES-07`, `RES-10`, `RES-16`, `RES-17`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#validating-the-new-slot)
- [`RES-08`, `RES-09`, `RES-14`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#history-and-confidential-notes)

### 11. Minimum of participants and settlement

Moved to **Minimum enrollment and confirmation**

- [`MIN-01`, `MIN-02`](../Scheduling/business-rules/minimum-enrollment-and-confirmation.md#setting-the-minimum)
- [`MIN-03`, `MIN-04`, `MIN-05`, `MIN-06`, `MIN-07`, `MIN-08`](../Scheduling/business-rules/minimum-enrollment-and-confirmation.md#decision-at-closing)
- [`MIN-09`, `MIN-10`, `MIN-12`](../Scheduling/business-rules/minimum-enrollment-and-confirmation.md#delayed-settlement)
- [`MIN-11`, `MIN-13`](../Scheduling/business-rules/minimum-enrollment-and-confirmation.md#notices-and-the-recorded-verdict)

### 12. Attendance

The trainer takes an **attendance sheet** at the start of each occurrence. Closing it after the occurrence confirms that the occurrence was delivered. The governing decisions include [ADR 0145](../adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md) for what proves an occurrence, [ADR 0149](../adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md) for how a sheet comes to exist, and [ADR 0146](../adr/0146-let-only-the-trainer-take-the-attendance-sheet.md), as amended by [ADR 0169](../adr/0169-correct-recorded-attendance-from-administration.md), for who takes it and who corrects it. The trainer uses the same screen with either host.

**Attendance for one occurrence**

| Stage | What it is | What changes the state |
|---|---|---|
| Not started | No sheet can be taken. | Time alone. |
| Being taken | The marks are recorded, and corrected by the trainer, from the start of the occurrence. | The occurrence starts. |
| Given (`Given`) | The trainer confirms delivery. | The trainer closes the sheet once the occurrence has ended (ATT-09). |
| Not given (`NotGiven`) | The occurrence was not delivered. | The trainer says so, with a cause (ATT-09). |
| Interrupted (`Interrupted`) | The session was canceled during the occurrence. | Cancellation settles the sheet and keeps the marks (ATT-23). |
| Presumed given (`PresumedGiven`) | Nobody attested the occurrence. | A worker, seven days after the occurrence ended (ATT-10). |

Some sessions were canceled before attendance sheets existed. A missing sheet for a started
occurrence leaves its outcome unknown, even after seven days (ATT-17). The absence of a sheet
does not establish that the occurrence was never delivered (FIN-11).

The worker completes a published session once each occurrence has an outcome (ATT-12). A canceled session never completes. The trainer's evaluation of a participant is separate (EVA-01).

Moved to **Attendance and completion**

- [`ATT-04`, `ATT-08`, `ATT-14`, `ATT-15`, `ATT-16`, `ATT-19`, `ATT-22`, `ATT-24`](../Scheduling/business-rules/attendance-and-completion.md#opening-a-sheet)
- [`ATT-01`, `ATT-02`, `ATT-03`, `ATT-05`, `ATT-06`, `ATT-26`, `ATT-32`](../Scheduling/business-rules/attendance-and-completion.md#marks-and-recorded-time)
- [`ATT-13`, `ATT-27`, `ATT-28`, `ATT-31`](../Scheduling/business-rules/attendance-and-completion.md#corrections-and-observations)
- [`ATT-29`, `ATT-30`](../Scheduling/business-rules/attendance-and-completion.md#absence-reports-and-justification)
- [`ATT-09`, `ATT-11`, `ATT-20`, `ATT-21`, `ATT-25`](../Scheduling/business-rules/attendance-and-completion.md#delivery-and-closure)
- [`ATT-07`, `ATT-10`, `ATT-12`, `ATT-18`](../Scheduling/business-rules/attendance-and-completion.md#presumption-and-completion)
- [`ATT-17`, `ATT-23`](../Scheduling/business-rules/attendance-and-completion.md#cancellation-and-interruption)
- [`ATT-33`, `ATT-34`, `ATT-35`, `ATT-36`, `ATT-37`](../Scheduling/business-rules/attendance-and-completion.md#breaks-and-guest-attendance)

#### Evaluation

The session trainer records assessments on the Evaluations tab. The [per-occurrence decision](../adr/0167-evaluate-each-attendee-per-occurrence.md) amends ADR 0148 and resolves OPEN-24. The attendance sheet in Planning determines who appears on the Evaluations tab (ATT-24). The cross-trainer history and notifications belong to ENR-38 and ENR-39.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| EVA-01 | The active trainer assigned to the occurrence must grade each attendee marked Present or Late on each occurrence. A submission requires a score. A comment and conduct motives belong to that occurrence. Each trainer sees only the grades from their own sheets, including while suspended. Participants and administrators have no access. | Implemented | ADR 0148, ADR 0167, #245 | `AttendanceSheetTests.Evaluation_RequiresAttendanceAndAnExplanationBelowSix`, `AttendanceTest.TheTrainerEvaluatesAnAttendeeAndAmendsTheGrade`, `SessionEvaluationsTests.SuspensionKeepsTheReadOnly` |
| EVA-02 | From the scheduled start inclusive until seven days after the scheduled end exclusive, the trainer can amend a provisional assessment. Each change keeps a dated revision. Completion leaves the window intact. At the deadline the assessment becomes final and nobody can change it. Missing grades expire without blocking completion. | Implemented | ADR 0148, ADR 0167, #245 | `AttendanceSheetTests.Evaluation_ClosesExactlySevenDaysAfterTheEnd`, `AttendanceSheetRepositoryTests.Evaluations_RoundTripEveryRevision`, `AttendanceServiceTests.Evaluate_RefusesInvalidChangesAndReadsTheLatestGrade`, `AttendanceSheetHandlerTests.Evaluate_RefusesInvalidChangesAndReadsTheLatestGrade`, `SessionEvaluationsTests.AnExpiredMissingGradeIsExcluded` |
| EVA-03 | Eligibility follows the sheet for that enrollment, independently of enrollment activity. Absent and unmarked entries, interrupted occurrences and occurrences not given are excluded. Cancellation stops evaluation writes and preserves earlier revisions. A correction to absent excludes every score for that occurrence from all calculations, including the divisor and negative assessments. Restoring eligibility restores the latest unexpired grade. Observations never count. A missing or unowned sheet cannot be graded. | Implemented | ADR 0148, ADR 0167, #245 | `AttendanceSheetTests.Evaluation_RequiresAttendanceAndAnExplanationBelowSix`, `AttendanceSheetTests.Evaluation_ClosesExactlySevenDaysAfterTheEnd`, `AttendancePersistenceTests.AGradeBasedOnAStaleMark_LosesTheSheetRace`, `AttendanceTest.TheTrainerEvaluatesAnAttendeeAndAmendsTheGrade`, `AttendanceTest.AnExclusionKeepsTheParticipantOnTheSheetAndInTheEvaluations` |
| EVA-04 | Scores are integers from 0 to 10. Below 6 a nonblank comment is mandatory. The motives of ENR-35 are optional and Other requires a comment. Report independent score, motive and comment errors together. A score below 3 or any conduct motive makes the entry negative. Evaluation grants no certificate and does not change billing. | Implemented | ADR 0148, ADR 0167, #245 | `AttendanceServiceTests.Evaluate_ReportsBothInvalidScoreAndMotive`, `AttendanceSheetTests.Evaluation_SeparatesTheGradeFromConduct`, `AttendanceRules.EvaluationUsesTheOccurrenceClockAndDistinctThresholds`, `SessionEvaluationsTests.ALowGradeRequiresAnExplanationAndRefreshesTheAverage` |
| EVA-05 | The session average per enrollment uses the latest eligible unexpired score per occurrence, including zero and excluding missing grades. Show the count and round the mean to two decimal places, ties away from zero. With no grades the average is null. | Implemented | ADR 0148, ADR 0167, #245 | `EvaluationProjectionTests.TheMeanCountsOnlyTheLatestRecordedGradeForEachDay` |

#### Participant retention

[Deadlines](participant-retention.md) use calendar months in UTC. Each limit applies at the
exact anniversary, even before cleanup. A correction never restarts the clock.

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| RET-01 | Hide operational enrollment history 24 months after withdrawal, voluntary departure, refusal, exclusion, cancellation or the last occurrence end for a confirmed seat. Keep the agreed price and linked enrollment. | Implemented | ADR 0170, #259 | `EnrollmentRepositoryTests.ExpiryPrecedesPagingAndKeepsTheOriginalPrice`, `ParticipantRetentionRules.EveryEnrollmentPage_IsFilteredBeforeItIsCounted`, `EnrollmentRepositoryTests.AnExpiredRefusal_DoesNotReappearOnLeapDay`, `EnrollmentApplicationServiceTests.RefusalExpiresOnBothMemberReadsExactlyTwoYearsAfterTheDecision` |
| RET-02 | After 12 months from occurrence end or interruption, exclude all evaluation revisions, observations and outcome text. Recalculate EVA-05 without expired grades. Never archive averages. | Implemented | ADR 0170, #259 | `EvaluationProjectionTests.ExpiryExcludesGradesAndPrivateDetailsBeforeCleanup`, `AttendanceSheetTests.Retention_UsesUtcAndTheActualInterruption`, `AttendanceSheetTests.Retention_RemovesPrivateOutcomeText`, `AttendanceRules.RetentionSeparatesGradesFromCorrections`, `ParticipantRetentionRules.NoStoredShape_KeepsAnAverage` |
| RET-03 | After 24 months from that same instant, exclude marks and corrections from reads and changes. | Implemented | ADR 0170, #259 | `AttendanceLookupApplicationServiceTests.ExpiryHidesNamesakesAndDirectLookupsBeforeCleanup`, `AttendanceSheetTests.Retention_RemovesRevisionsAndNotesBeforeMarksAndCorrections` |
| RET-04 | Preview cleanup by default. When enabled, remove expired sheet details and linked reminders outside held sessions. Clear refusal motives and explanations 12 months after refusal, retaining the decision and agreed price. At the first cleanup at or after 31 days after the end of the 24 calendar months that follow the known enrollment end (UTC), replace the participant key with the enrollment key and clear disciplinary details and the prerequisites declaration (ENR-93) unless held. The same save unlinks the feedback answer of that enrollment from its author (ENR-114). During those 31 days the enrollment is hidden (RET-01) and still linked. Keep every enrollment, its agreed title (ENR-49), its seat changes and the amount an exclusion refunds. Holds never extend visibility. When a batch fails, retry its rows one at a time. Only a row that fails again waits for the next pass, without stopping the rest of the review. | Implemented | ADR 0170, ADR 0184, ADR 0185, ADR 0220, #259 | `AttendanceSheetRepositoryTests.Retention_RespectsHoldsAndRemovesPrivateDataInStages`, `ParticipantRetentionWorkerTests.ReportOnly_IsTheDefaultAndRemovesNothing`, `ParticipantRetentionWorkerTests.Cleanup_ReachesEveryPageWhenThereIsMoreThanOneBatch`, `ParticipantRetentionWorkerTests.AnUnreadableSheet_HoldsBackOnlyItself`, `ParticipantRetentionWorkerTests.ACleanupPass_KeepsEnrollmentsPricesSeatChangesAndExclusionRefunds`, `ParticipantRetentionRules.TheNightlyReview_OnlyReportsUntilCleanupIsTurnedOn`, `EnrollmentRefusalTests.RemoveExpiredRefusalMotive_AtTheCutoff_KeepsTheRefusalAndRefund`, `ParticipantHistoryQueryTests.RefusalExpiresUnderHoldAndCleanupRemovesOnlyTheMotiveOnce`, `EnrollmentUnlinkingTests.UnlinkingDue_Is31DaysAfterTheOperationalWindowInUtc`, `EnrollmentUnlinkingTests.UnlinkExpiredParticipant_BeforeTheGraceEnds_ChangesNothing`, `EnrollmentUnlinkingTests.UnlinkExpiredParticipant_WhenTheGraceEnds_UnlinksAndKeepsWhatTotalsRead`, `ParticipantRetentionWorkerTests.Unlinking_Waits31DaysAfterTheWindowCloses`, `ParticipantRetentionWorkerTests.Unlinking_AtItsDeadline_WaitsForCleanupAndForAHold`, `ParticipantRetentionWorkerTests.AHoldDelaysUnlinkingAndAnotherPassKeepsTheSameKey`, `EnrollmentRepositoryTests.UnlinkingDue_Waits31DaysAfterTheLeapDayAnniversary`, `SchedulingPersistenceTests.UnlinkingDue_UsesTheLastOccurrenceAndWaits31DaysAfterTheWindow`, `ParticipantRetentionRules.UnlinkingWaits31DaysAfterTheWindowCloses`, `ParticipantRetentionWorkerTests.ASheetThatTimesOut_WhileTheHostRuns_WaitsForTheNextPassAlone`, `ParticipantRetentionWorkerTests.APassThatTimesOutThroughout_LogsEachStep_AndTheNextPassStillRuns`, `ParticipantRetentionWorkerTests.StoppingTheHost_DuringAPass_EndsTheWorker_WithoutAnError`, `ParticipantRetentionWorkerTests.Unlinking_ForgetsWhoAnsweredTheSurvey_InTheSamePass` |
| RET-05 | At each nightly review, count retained enrollments whose 24-month operational window has ended, including those on hold. Count each enrollment once at its UTC cutoff or later, in either mode. Among them, count those 31 days or more past the end of their 24 months that still name their participant, before the pass unlinks any: those outside held sessions are due for unlinking, which is what cleanup unlinks in that pass or would unlink in report-only (RET-04), and those in held sessions form a separate total. An enrollment already unlinked is in neither. Keep unknown deadlines out of every total and report them as a separate total for review. Report the totals without identifiers, names, prices or case details, at the configured UTC hour, even when a cleanup row fails. Keep the enrollment and its linked evidence (ENR-15, FIN-05, RET-04). | Implemented | #259, ADR 0170, ADR 0184 | `EnrollmentRepositoryTests.RetentionReport_CountsEachEnrollmentOnceAndKeepsItsEvidence`, `EnrollmentRepositoryTests.RetentionReport_RespectsTheLeapDayAnniversary`, `SchedulingPersistenceTests.RetentionReport_UsesTheLastOccurrenceAndCountsTheEnrollmentOnlyOnce`, `ParticipantRetentionWorkerTests.TheNightlyCount_ReportsAnonymousTotalsOnly`, `ParticipantRetentionWorkerTests.TheFirstPass_WaitsForTheConfiguredUtcHour`, `ParticipantRetentionWorkerTests.APass_RunsAtTheHourAndTheNextWaitsADay`, `ParticipantRetentionWorkerTests.AnUnreadableSheet_HoldsBackOnlyItself`, `SchedulingPersistenceTests.RetentionReport_CountsAnEnrollmentWithNoKnownEndApart`, `ParticipantRetentionWorkerTests.Unlinking_AtItsDeadline_WaitsForCleanupAndForAHold`, `ParticipantRetentionWorkerTests.Unlinking_TheNightAfterCleanup_ReportsNoneDue` |
| RET-06 | The administrative discipline list and trainer roster stop showing a participant’s case when the account is erased or RET-01 closes. A saved participant link returns an empty page on erasure. A retained roster row without an account name carries no discipline details. The agreed price remains after RET-04 removes discipline details. | Implemented | #259, ADR 0170, ADR 0181 | `EnrollmentApplicationServiceTests.DisciplineReads_StopAtAccountErasureOrEnrollmentExpiry`, `EnrollmentHandlerTests.DisciplineReads_StopAtAccountErasureOrEnrollmentExpiry`, `AttendanceTest.Exclusion_ClosesDisciplinaryAccessOnErasureOrExpiry` |
| RET-07 | Each nightly review erases the warnings and the suspensions that have ended (ENR-118), and everything kept about a member once nothing counts against them. It does so in report-only mode too, and a session on hold keeps none of it. Until then no page, answer or decision uses them. | Implemented | ADR 0225, #482 | `FeedbackRightTests.EraseEnded_KeepsWhatStillCounts`, `ParticipantRetentionWorkerTests.EndedWarnings_AreErased_EvenWhenCleanupOnlyReports` |

### 13. Notices to participants and the trainer

Scheduling publishes facts from its own outbox (ADR 0132). A cancellation uses
`TrainingSessionCanceledIntegrationEvent`. A move to a known date uses
`TrainingOccurrenceRescheduledIntegrationEvent`. For a confirmed postponement with
no new date, the consumers handle `TrainingOccurrencePostponedIntegrationEvent`.
The replacement workflow (#256, PR #303) supplies the decision to these consumers
(PR #302). When a training is unpublished or withheld and its session continues for
existing participants, Scheduling stages `TrainingSessionMaintainedIntegrationEvent`
with only the session ID. Scheduling also publishes seat changes, remote access updates
and reminders. Completion stages only the session ID (ADR 0180). The attendance
sheet stays private.

An alert about a future occurrence gives participants time to change their plans.
The trainer records an outcome after the occurrence ends (ATT-09). The two decisions
have different timing and consequences. For example, a confirmed move to Friday
calls for the old and new schedules (NOT-05). It leaves the occurrence open for Friday.

Moved to **Delivery, capacity, rooms and closures**

- [`NOT-19`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#remote-access-changes)
- [`NOT-30`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)
- [`NOT-51`](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#room-closures)

Moved to **Cancellation and shared notifications**

- [`NOT-36`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#canceling-one-occurrence)
- [`NOT-01`, `NOT-03`, `NOT-04`, `NOT-06`, `NOT-08`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#recipients-and-confidentiality)
- [`NOT-02`, `NOT-09`, `NOT-10`, `NOT-13`, `NOT-14`, `NOT-18`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#notice-content)
- [`NOT-11`, `NOT-07`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#commit-and-retry)
- [`NOT-27`, `NOT-28`](../Scheduling/business-rules/cancellation-and-shared-notifications.md#postponement-and-interruption)

Moved to **Withdrawals triggered by Catalog**

- [`NOT-12`](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#notice-of-continued-delivery)

Moved to **Trainer replacement and continuity**

- [`NOT-31`, `NOT-33`](../Scheduling/business-rules/trainer-replacement-and-continuity.md#participant-notices-and-teaching-autonomy)
- [`NOT-52`, `NOT-53`, `NOT-54`, `NOT-55`](../Scheduling/business-rules/trainer-replacement-and-continuity.md#notices-to-trainers)

Moved to **Enrollment, withdrawal and history**

- [`NOT-15`, `NOT-16`, `NOT-17`](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#enrollment-and-withdrawal-notices)

Moved to **Seats, prerequisites and accommodations**

- [`NOT-24`, `NOT-25`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#seat-information-and-notices)
- [`NOT-45`, `NOT-46`](../Scheduling/business-rules/seats-prerequisites-and-accommodations.md#room-changes-and-confidentiality)

Moved to **Rescheduling and pending dates**

- [`NOT-05`, `NOT-32`, `NOT-35`, `NOT-37`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#notices-for-dated-moves)
- [`NOT-38`](../Scheduling/business-rules/rescheduling-and-pending-dates.md#tracking-unresolved-dates)

Moved to **Reminders and reconfirmation**

- [`NOT-20`, `NOT-21`, `NOT-22`, `NOT-23`](../Scheduling/business-rules/reminders-and-reconfirmation.md#occurrence-reminders)
- [`NOT-26`](../Scheduling/business-rules/reminders-and-reconfirmation.md#reminder-delivery)
- [`NOT-34`](../Scheduling/business-rules/reminders-and-reconfirmation.md#requesting-and-recording-reconfirmation)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NOT-29 | Thank confirmed participants by email in their own language at administrative completion (ATT-12), even when every occurrence was declared `NotGiven`. The email makes no claim about attendance, grades or delivery. Skip withdrawn, refused and excluded enrollments and accounts no longer reachable (NOT-08). A canceled session never completes (ATT-07). | Implemented | #258, ADR 0180 | `AttendanceSettlementTests.EveryOccurrenceNotGiven_StillCompletesTheSessionOnce`, `ParticipantNoticeTests.Completion_ThanksEachParticipantWithoutCertifyingAttendance`, `ParticipantNoticeTests.Completion_NoRemainingAccount_SendsNothing`, `NotificationComposerTests.Completion_ThanksWithoutCertifyingAttendance`, `SchedulingFactTranslationTests.Completion_StagesOnlyTheSessionIdentifier`, `IntegrationEventRules.Completion_CarriesOnlyTheSessionIdentifier` |
| NOT-39 | A request for a break is written to the responsible trainer, the answer to the participant and an early return to the trainer, once each, by email in the reader’s language. Each gives how many classes are concerned and their dates in Brussels time. A request taken back, and a break closed with its enrollment, send nothing of their own. | Implemented | ADR 0199, #329 | `EnrollmentFactTranslationTests.ABreak_IsPublishedAtEachOfItsSteps`, `EnrollmentNoticeConsumerTests.ABreak_IsToldToWhoeverMustKnowOfIt`, `NotificationComposerTests.ABreak_IsAskedAnsweredAndEnded_InTheReadersLanguage` |
| NOT-40 | For a class missed on break, the participant still reads that it moved, was postponed or was canceled. They receive neither its reminder nor the notices that only say how to reach it, a changed place or remote room. A reminder already queued is not sent, and none is recorded as settled: after an early return the class is reminded as usual, even inside the last twenty-four hours. | Implemented | ADR 0199, #329, NOT-20 | `ParticipationBreakReadTests.AReminder_SkipsTheBreakWithoutSettlingIt_AndFollowsAnEarlyReturn`, `ParticipationBreakReadTests.AReminder_CountsTheClassesAttended`, `ParticipationBreakReadTests.TheMissedClass_StaysACommitment_AndItsDatesAreStillAnnounced`, `ParticipationBreakReadTests.TheRemoteRoom_IsForWhoeverIsExpectedInIt`, `ParticipationBreakReadTests.TheReconfirmation_IsNotAskedOfWhoeverMissesTheFirstClass` |
| NOT-41 | The participant reads, by email and in their language, that a class is proposed, that a place is held for it, in the room or remotely, and until when, and what refusing it or leaving it unanswered costs, that the request is refused, that their place is booked, that the class moved and asks for a new confirmation with the same place still held, or that it is lost and the request open again. Nothing is written about their own request, their own cancellation, a place given back because they did not answer, nor a make-up closed with its absence or its enrollment. | Implemented | ADR 0200, ADR 0211, #322, #389 | `EnrollmentNoticeConsumerTests.AMakeUp_IsToldToWhoeverDidNotDecideIt`, `NotificationComposerTests.AMakeUp_IsToldAtEveryStep_InTheReadersLanguage`, `MakeUpReadTests.EveryStep_IsStagedForTheTrainerWhoAnswers`, `NotificationComposerTests.AMakeUp_SaysWhichSeatIsHeld_WhileItWaitsForAnAnswer`, `IntegrationEventSerializerTests.AMakeUpFactStoredWithoutItsSeat_IsStillRead` |
| NOT-42 | The trainer reads that a participant asks for a make-up, has booked a class, gave a proposal or a booking up, or has to be offered another one. Before a class is named, the notice goes to the trainer who gives the training now, and afterward to the trainer of the host session. When an answer is expected, the notice links to the make-up requests, where every trainer of ENR-76 reads them. A request taken back before any answer writes nothing. | Implemented | ADR 0200, #322 | `EnrollmentNoticeConsumerTests.AMakeUp_IsToldToWhoeverDidNotDecideIt`, `NotificationComposerTests.AMakeUp_IsToldAtEveryStep_InTheReadersLanguage`, `MakeUpTests.Cancellation_BeforeAnyPlace_TellsTheTrainerOnlyOnceTheyAnswered` |
| NOT-43 | A guest who confirmed is reminded of the class twenty-four hours before, once, with the way in from their seat, and of no other class of the host session. As for an enrollment (NOT-20), a booking made inside that delay serves as the reminder. | Implemented | ADR 0200, #322, NOT-20 | `MakeUpReadTests.ABookedClass_IsRemindedOfOnce` |
| NOT-44 | A guest who confirmed also reads that the class is held elsewhere (NOT-30), is postponed without a date (NOT-27), or that its remote room changed when they follow it remotely (NOT-19). A new date and a cancellation reach them through NOT-41 alone. | Implemented | ADR 0200, #322 | `MakeUpReadTests.AChangeOfPlace_ReachesTheGuest`, `MakeUpReadTests.TheRemoteRoom_ReachesARemoteGuest` |
| NOT-49 | The thank-you (NOT-29) also asks each participant invited by ENR-95 for their opinion, with a link and the deadline, in their language. The others receive the same thanks without the invitation. A thank-you delivered after the deadline, again after the participant answered, or while their right to answer is suspended (ENR-118), leaves it out. | Implemented | ADR 0220, ADR 0225, #364, #482 | `ParticipantNoticeTests.Completion_AddsTheInvitationForInvitedParticipantsAlone`, `NotificationComposerTests.Completion_ForAnInvitedParticipant_AsksForTheirOpinionInTheSameNotice`, `FeedbackSurveyStorageTests.Invitations_ReachThosePresent_UntilTheSurveyCloses` |
| NOT-50 | The survey opens in the same save as the completion, so the thank-you always finds it. Only the reminder of NOT-56 speaks of the survey again, and no notice follows a correction of attendance. My enrollments shows an open survey to whoever may answer it, and an answer to its author for as long as it exists. | Implemented | ADR 0220, #364 | `FeedbackSurveyStorageTests.TheCompletionOfASession_OpensItsSurveyInTheSameSave`, `EnrollmentsTests.ASurvey_LeadsToTheFormAndThenToTheAnswer`, `EnrollmentsTests.WithoutASurvey_NoLinkIsShown`, `FeedbackSurveyStorageTests.AnAnsweredSurvey_IsShownToItsAuthor_EvenOnceItHasClosed` |
| NOT-56 | Twenty-four hours before a survey closes, email each participant it invites (ENR-95) who has not answered, once, in their language. Name the training when its title is available, and give the deadline in Brussels time and the link to the form. Whoever has answered, or whose marks no longer give the right to answer, receives nothing. Whoever deleted their answer before the reminders left is reminded like anybody who gave none. The reminders of a survey leave together and once: an answer deleted later, or a mark corrected to present later, brings no email. Whoever may not answer because of a suspension (ENR-118) receives nothing either, and is reminded like the others once it has ended. The invitation is read again at delivery. A reminder delayed by an outage leaves late, and never from the closing on. | Implemented | ADR 0221, ADR 0225, #471, #482 | `FeedbackRemindersTests.ADayBeforeTheClosing_WhoeverHasNotAnswered_IsRemindedOnce`, `FeedbackRemindersTests.ASuspendedParticipant_IsRemindedOnceTheyMayAnswerAgain`, `FeedbackRemindersTests.AMarkCorrectedToAbsent_IsNotReminded`, `FeedbackRemindersTests.ADeletedAnswer_IsRemindedLikeNone`, `FeedbackRemindersTests.AnAnswerDeletedOnceTheRemindersLeft_BringsNoneBack`, `FeedbackRemindersTests.AfterAnOutage_TheReminderLeaves_OnlyWhileTheSurveyIsOpen`, `FeedbackRemindersTests.ABatch_SettlesNoMoreSurveysThanItIsAskedTo`, `FeedbackRemindersTests.ADeliveredReminder_IsWrittenInTheParticipantsLanguage`, `FeedbackRemindersTests.OnceThereIsNothingLeftToAsk_NothingIsDelivered`, `FeedbackReminderPersistenceTests.TwoHostsOwedTheSameSurvey_TheSecondIsRefused_AndEachParticipantIsRemindedOnce`, `NotificationComposerTests.FeedbackReminder_NamesTheTrainingTheDeadlineAndThePage`, `NotificationComposerTests.FeedbackReminder_WithoutATitle_LeavesNoHole` |
| NOT-57 | When the administration removes an answer, email its author once, in their language. Say which comment was removed, about the trainer or the training, and give the title of the training when it is available. Say that the whole answer went with it, that they can no longer answer for that session, how many warnings were active at the decision out of three, and when this one ends. The third one says that stars and comments are suspended and until when, and that the account stays open. A removal during a suspension says that it adds no warning and recalls the same end. An end that falls between two minutes is written as the next one, in Brussels time. Do not quote the comment, and name neither the administrator nor whoever reported it. An erased account and an author the platform no longer knows receive nothing. | Implemented | ADR 0222, ADR 0225, #471, #482 | `RemovedAnswerWarningTests.TheFact_NamesTheRemovedAnswerAlone`, `RemovedAnswerWarningTests.TheAuthor_IsWarnedInTheirLanguage`, `RemovedAnswerWarningTests.AnErasedAuthor_IsNotWritten`, `ParticipantAccountQueryTests.ARemovedAnswer_NamesItsAuthorToTheNoticeAlone`, `ParticipantAccountQueryTests.ARemovedAnswer_TellsWhatItCostAtTheDecision`, `NotificationComposerTests.CommentRemoved_SaysWhatWasRemoved`, `NotificationComposerTests.CommentRemoved_SaysWhatItCosts_AndUntilWhen`, `NotificationComposerTests.CommentRemoved_NeverAnnouncesAnEndTooEarly`, `NotificationComposerTests.CommentRemoved_WhenNothingCountsAnyMore_AnnouncesNoEnd`, `NotificationComposerTests.CommentRemoved_WithoutATitle_LeavesNoHole`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |

## Acceptance scenarios

Each scenario is written as the business would check it. Its status says whether master realizes it.

### 1. Identity and responsibility

Moved to **Actors, roles and access**

- [AC-USR-01](../Scheduling/acceptance-criteria/actors-roles-and-access.md#ac-usr-01)
- [AC-USR-02](../Scheduling/acceptance-criteria/actors-roles-and-access.md#ac-usr-02)

Moved to **Availability, travel and calendars**

- [`AC-USR-09`, `AC-USR-10`](../Scheduling/acceptance-criteria/availability-travel-and-calendars.md#attendance-and-teaching)

Moved to **Trainer replacement and continuity**

- [`AC-USR-03`, `AC-USR-04`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#accepting-future-occurrences)
- [`AC-USR-05`, `AC-USR-07`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#gaps-in-cover)
- [`AC-USR-08`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#access-during-an-assignment)
- [`AC-USR-06`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#participant-notices-and-teaching-methods)

### 2. Creation, occurrences and calendar

Moved to **Occurrences and recurrence**

- [`AC-SES-01`, `AC-SES-02`](../Scheduling/acceptance-criteria/occurrences-and-recurrence.md#creation-and-overlap)
- [`AC-SES-03`, `AC-SES-04`, `AC-SES-05`](../Scheduling/acceptance-criteria/occurrences-and-recurrence.md#calendar-conflicts)
- [`AC-SES-08`, `AC-SES-11`](../Scheduling/acceptance-criteria/occurrences-and-recurrence.md#eligible-dates)
- [`AC-SES-09`, `AC-SES-10`, `AC-SES-13`](../Scheduling/acceptance-criteria/occurrences-and-recurrence.md#local-time-and-midnight)
- [`AC-SES-12`](../Scheduling/acceptance-criteria/occurrences-and-recurrence.md#confirmation-after-preview)

Moved to **Availability, travel and calendars**

- [`AC-CAL-01`, `AC-CAL-02`](../Scheduling/acceptance-criteria/availability-travel-and-calendars.md#trainer-travel-and-unavailability)
- [`AC-CAL-03`, `AC-CAL-04`](../Scheduling/acceptance-criteria/availability-travel-and-calendars.md#my-commitments)
- [`AC-CAL-05`, `AC-CAL-06`, `AC-CAL-07`, `AC-CAL-08`, `AC-CAL-09`](../Scheduling/acceptance-criteria/availability-travel-and-calendars.md#calendar-downloads)

Moved to **Delivery, capacity, rooms and closures**

- [`AC-SES-14`, `AC-SES-15`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)
- [`AC-SES-16`, `AC-SES-17`, `AC-SES-18`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#room-closures)
- [`AC-SES-19`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#return-to-draft-after-a-replacement-request)

Moved to **Trainer replacement and continuity**

- [`AC-SES-20`, `AC-SES-21`, `AC-SES-22`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#withdrawing-an-absence-and-returning-a-class)

### 3. Publication and freeze

Moved to **Session lifecycle, publication and freeze**

- [`AC-PUB-01`, `AC-PUB-02`, `AC-PUB-03`](../Scheduling/acceptance-criteria/session-lifecycle-publication-and-freeze.md#publishing-a-draft)
- [`AC-PUB-09`, `AC-PUB-10`, `AC-PUB-11`](../Scheduling/acceptance-criteria/session-lifecycle-publication-and-freeze.md#enrollment-timing)
- [`AC-PUB-04`, `AC-PUB-05`, `AC-PUB-07`](../Scheduling/acceptance-criteria/session-lifecycle-publication-and-freeze.md#first-enrollment-and-withdrawal)
- [`AC-PUB-06`, `AC-PUB-08`](../Scheduling/acceptance-criteria/session-lifecycle-publication-and-freeze.md#unpublishing-and-cancellation)

### 4. Cancellation, discarding and access

Moved to **Actors, roles and access**

- [AC-ACC-01](../Scheduling/acceptance-criteria/actors-roles-and-access.md#ac-acc-01)

Moved to **Cancellation and shared notifications**

- [`AC-CAN-01`, `AC-CAN-02`, `AC-CAN-03`, `AC-CAN-04`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#canceling-a-session-or-discarding-a-draft)

### 5. Delivery and capacity

Moved to **Delivery, capacity, rooms and closures**

- [`AC-DEL-01`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#delivery-modes)
- [`AC-DEL-02`, `AC-DEL-03`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#capacity-and-occupancy)

### 6. Enrollment and finance

Moved to **Enrollment, withdrawal and history**

- [`AC-ENR-01`, `AC-ENR-02`, `AC-ENR-06`, `AC-ENR-10`, `AC-ENR-11`, `AC-ENR-12`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#admission-and-enrollment-deadlines)
- [`AC-ENR-03`, `AC-ENR-13`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#room-capacity-and-concurrent-requests)
- [`AC-ENR-04`, `AC-ENR-07`, `AC-ENR-08`, `AC-ENR-09`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#withdrawal-and-a-new-episode)
- [`AC-ENR-14`, `AC-ENR-15`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#account-erasure-and-cancellation)
- [`AC-ENR-16`, `AC-ENR-17`, `AC-ENR-18`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#public-offers-and-private-lists)

Moved to **Seats, prerequisites and accommodations**

- [`AC-ENR-05`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#seat-availability-and-deadlines)

Moved to **Pricing, refunds and departure**

- [`AC-FIN-01`, `AC-FIN-03`, `AC-FIN-04`, `AC-FIN-05`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#setting-and-freezing-a-price)
- [`AC-FIN-02`, `AC-FIN-07`, `AC-FIN-08`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#delivered-time-and-rounding)
- [`AC-FIN-10`, `AC-FIN-11`, `AC-FIN-12`, `AC-FIN-13`, `AC-FIN-15`, `AC-FIN-16`, `AC-FIN-17`, `AC-FIN-18`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#withdrawal-at-the-deadline)
- [`AC-FIN-14`, `AC-FIN-19`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#transfers-between-sessions)

#### Waiting list scenarios

Moved to **Waiting lists, invitations and transfers**

- [`AC-WAI-01`, `AC-WAI-03`, `AC-WAI-04`, `AC-WAI-05`](../Scheduling/acceptance-criteria/waiting-lists-invitations-and-transfers.md#queue-order-and-reserved-capacity)
- [`AC-WAI-02`, `AC-WAI-06`, `AC-WAI-09`](../Scheduling/acceptance-criteria/waiting-lists-invitations-and-transfers.md#deadlines-and-invitations)
- [`AC-WAI-07`, `AC-WAI-08`, `AC-WAI-10`, `AC-WAI-11`, `AC-WAI-12`, `AC-WAI-13`, `AC-WAI-14`](../Scheduling/acceptance-criteria/waiting-lists-invitations-and-transfers.md#priority-across-sessions)

### 7. Rescheduling

Moved to **Rescheduling and pending dates**

- [`AC-RES-01`, `AC-RES-02`, `AC-RES-03`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#notice-periods-and-the-new-slot)
- [`AC-RES-04`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#reading-the-history)

### 8. Settlement of the minimum

Moved to **Minimum enrollment and confirmation**

- [`AC-MIN-01`, `AC-MIN-02`, `AC-MIN-03`, `AC-MIN-05`](../Scheduling/acceptance-criteria/minimum-enrollment-and-confirmation.md#settlement-at-closing)
- [`AC-MIN-04`, `AC-MIN-10`](../Scheduling/acceptance-criteria/minimum-enrollment-and-confirmation.md#departures-and-repeat-checks)
- [`AC-MIN-06`, `AC-MIN-08`, `AC-MIN-11`, `AC-MIN-12`](../Scheduling/acceptance-criteria/minimum-enrollment-and-confirmation.md#settlement-after-the-first-start)
- [`AC-MIN-07`, `AC-MIN-09`](../Scheduling/acceptance-criteria/minimum-enrollment-and-confirmation.md#cancellation-and-the-trainer-view)

### 9. Facts from the Catalog

Moved to **Withdrawals triggered by Catalog**

- [`AC-INT-01`, `AC-INT-02`](../Scheduling/acceptance-criteria/withdrawals-triggered-by-catalog.md#training-deletion-and-transfer)
- [`AC-INT-03`](../Scheduling/acceptance-criteria/withdrawals-triggered-by-catalog.md#unpublishing-and-withholding)
- [`AC-INT-04`, `AC-INT-05`](../Scheduling/acceptance-criteria/withdrawals-triggered-by-catalog.md#trainer-deletion-and-suspension)
- [`AC-INT-06`](../Scheduling/acceptance-criteria/withdrawals-triggered-by-catalog.md#trainer-reinstatement)

### 10. Attendance and retention

Moved to **Attendance and completion**

- [`AC-ATT-01`, `AC-ATT-03`](../Scheduling/acceptance-criteria/attendance-and-completion.md#taking-attendance)
- [`AC-ATT-02`, `AC-ATT-07`, `AC-ATT-14`, `AC-ATT-16`](../Scheduling/acceptance-criteria/attendance-and-completion.md#changing-a-mark)
- [`AC-ATT-11`, `AC-ATT-12`](../Scheduling/acceptance-criteria/attendance-and-completion.md#support-and-reported-absences)
- [`AC-ATT-15`](../Scheduling/acceptance-criteria/attendance-and-completion.md#time-on-site)
- [`AC-ATT-04`, `AC-ATT-05`, `AC-ATT-06`](../Scheduling/acceptance-criteria/attendance-and-completion.md#closing-and-completing)
- [`AC-ATT-09`, `AC-ATT-10`](../Scheduling/acceptance-criteria/attendance-and-completion.md#interrupted-and-missing-sheets)
- [`AC-ATT-08`](../Scheduling/acceptance-criteria/attendance-and-completion.md#personal-evidence-and-statements)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ATT-17 | **Given** a participant on break for Tuesday’s class, **when** its trainer opens the sheet, **then** the participant is named on break and has no mark to take. Their record counts one class on break and no absence. | Implemented | ADR 0199, ATT-33 | `ParticipationBreakServiceTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakHandlerTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `AttendanceSheetPageTests.ParticipantsOnBreak_AreNamedWithoutAMarkToTake` |
| AC-ATT-18 | **Given** a guest on the sheet of a class, **when** its trainer marks them present and closes the sheet, **then** the participant’s record shows one absence and one class made up, and a second make-up of that class is refused. | Implemented | ADR 0200, ATT-34, ATT-35 | `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession` |
| AC-ATT-19 | **Given** a guest who does not come, **when** the trainer marks them absent and closes the sheet, **then** their record still shows one absence and none made up, and they may ask again. | Implemented | ADR 0200, ATT-36, ENR-82 | `MakeUpServiceTests.AMissedMakeUp_LeavesRoomForAnotherRequest`, `MakeUpHandlerTests.AMissedMakeUp_LeavesRoomForAnotherRequest` |
| AC-RET-01 | **Given** a session that was published and then canceled, **when** anything later happens to it, **then** the data of the session and of its occurrences is not physically deleted; only a draft without enrollment history can be discarded. | Implemented | — | `TrainingSessionPlanningDomainServiceTests.Discard_APublishedOrACanceledSession_IsRefusedAndKeepsTheTrainerCommitted`, `SessionCancellationStorageTests.ATrainersCancellation_IsReadBackWhole` |
| AC-RET-02 | **Given** two enrollments for the same participant with different end times, **when** each reaches its own 24-month anniversary, **then** the nightly count increases once for each, regardless of occurrences and seat changes. A repeat at the same instant returns the same total and preserves both records. | Implemented | RET-05 | `EnrollmentRepositoryTests.RetentionReport_CountsEachEnrollmentOnceAndKeepsItsEvidence` |
| AC-RET-03 | **Given** an exclusion with a confidential explanation, **when** the member erases their account before the enrollment expires, **then** administration cannot reopen the case by ID and the trainer still sees the seat without the explanation or any other case details. At expiry the roster row also disappears. | Implemented | RET-01, RET-06 | `AttendanceTest.Exclusion_ClosesDisciplinaryAccessOnErasureOrExpiry`, `EnrollmentHandlerTests.DisciplineReads_StopAtAccountErasureOrEnrollmentExpiry` |
| AC-RET-04 | **Given** a warning that ended before the night, another still active and cleanup in report-only mode, **when** the nightly review runs, **then** the first is erased and the second stays. A member whose warnings have all ended leaves nothing behind. | Implemented | RET-07, ADR 0225 | `ParticipantRetentionWorkerTests.EndedWarnings_AreErased_EvenWhenCleanupOnlyReports` |

### 11. Notices to participants and the trainer

Moved to **Delivery, capacity, rooms and closures**

- [`AC-NOT-13`, `AC-NOT-14`, `AC-NOT-15`, `AC-NOT-16`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#remote-access-changes)
- [`AC-NOT-27`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)
- [`AC-NOT-51`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#room-closures)

Moved to **Cancellation and shared notifications**

- [`AC-NOT-01`, `AC-NOT-02`, `AC-NOT-03`, `AC-NOT-05`, `AC-NOT-07`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#recipients-and-confidentiality)
- [`AC-NOT-06`, `AC-NOT-08`, `AC-NOT-31`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#notice-content)
- [`AC-NOT-09`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#retry-after-partial-delivery)
- [`AC-NOT-24`, `AC-NOT-25`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#postponement-and-interruption)

Moved to **Withdrawals triggered by Catalog**

- [`AC-NOT-32`, `AC-NOT-33`](../Scheduling/acceptance-criteria/withdrawals-triggered-by-catalog.md#notice-of-continued-delivery)

Moved to **Trainer replacement and continuity**

- [`AC-NOT-28`, `AC-NOT-30`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#participant-notices-and-teaching-methods)
- [`AC-NOT-54`, `AC-NOT-55`](../Scheduling/acceptance-criteria/trainer-replacement-and-continuity.md#postponement-and-cancellation)

Moved to **Enrollment, withdrawal and history**

- [`AC-NOT-10`, `AC-NOT-11`, `AC-NOT-12`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#who-receives-a-notice)

Moved to **Seats, prerequisites and accommodations**

- [`AC-NOT-22`, `AC-NOT-23`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#seat-display-and-notifications)
- [`AC-NOT-45`, `AC-NOT-46`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#moving-to-another-room)

Moved to **Rescheduling and pending dates**

- [`AC-NOT-04`, `AC-NOT-29`, `AC-NOT-35`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#schedule-and-travel-notices)
- [`AC-NOT-36`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#following-up-on-missing-dates)

Moved to **Reminders and reconfirmation**

- [`AC-NOT-17`, `AC-NOT-18`, `AC-NOT-19`, `AC-NOT-21`](../Scheduling/acceptance-criteria/reminders-and-reconfirmation.md#recipients-and-timing)
- [`AC-NOT-20`](../Scheduling/acceptance-criteria/reminders-and-reconfirmation.md#retry-after-failure)
- [`AC-NOT-34`](../Scheduling/acceptance-criteria/reminders-and-reconfirmation.md#invitation-and-replies)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-NOT-26 | **Given** a confirmed participant with no recorded attendance, **when** the worker completes the session, even if every occurrence was declared `NotGiven`, **then** the participant receives a thank-you email in their language without a statement of attendance. No thank-you goes to a withdrawn or excluded member. | Implemented | #258, ADR 0180 | `AttendanceSettlementTests.EveryOccurrenceNotGiven_StillCompletesTheSessionOnce`, `ParticipantNoticeTests.Completion_ThanksEachParticipantWithoutCertifyingAttendance`, `ParticipantAccountQueryTests.AWithdrawnSeat_AnotherSessionAndAnAccountWithNoAddress_AreLeftOut`, `ParticipantAccountQueryTests.Exclusion_RemovesOnlyTheExcludedParticipantFromBothRecipientLists`, `NotificationComposerTests.Completion_ThanksWithoutCertifyingAttendance` |
| AC-NOT-37 | **Given** two participants of one class, one of them on break, **when** the class is a day away, **then** only the other is reminded. **When** the first returns that evening, **then** they are reminded too. | Implemented | ADR 0199, NOT-40 | `ParticipationBreakReadTests.AReminder_SkipsTheBreakWithoutSettlingIt_AndFollowsAnEarlyReturn` |
| AC-NOT-38 | **Given** a make-up proposed at 10:00, **when** the notice is delivered, **then** the participant reads the class, the kind of seat held and that they have until 10:00 three days later, in their language, and the trainer who proposed it reads nothing. | Implemented | ADR 0200, ADR 0211, NOT-41 | `EnrollmentNoticeConsumerTests.AMakeUp_IsToldToWhoeverDidNotDecideIt`, `NotificationComposerTests.AMakeUp_IsToldAtEveryStep_InTheReadersLanguage`, `NotificationComposerTests.AMakeUp_SaysWhichSeatIsHeld_WhileItWaitsForAnAnswer` |
| AC-NOT-39 | **Given** a guest of Thursday’s class, **when** it is a day away, **then** they are reminded once, with its address, and are told nothing of the next class of that session. | Implemented | ADR 0200, NOT-43 | `MakeUpReadTests.ABookedClass_IsRemindedOfOnce` |
| AC-NOT-49 | **Given** a completed session with a participant who attended and reads French and one who attended nothing, **when** the thank-you is delivered, **then** each receives one email. The first one's asks for their opinion in French with the deadline, and the second one's does not mention a survey. | Implemented | ADR 0220, #364 | `ParticipantNoticeTests.Completion_AddsTheInvitationForInvitedParticipantsAlone`, `FeedbackSurveyStorageTests.Invitations_ReachThosePresent_UntilTheSurveyCloses` |
| AC-NOT-50 | **Given** a session whose last class is presumed given, **when** the worker completes it, **then** the same save opens its survey for 14 days from that instant. | Implemented | ADR 0220, #364 | `FeedbackSurveyStorageTests.TheCompletionOfASession_OpensItsSurveyInTheSameSave` |
| AC-NOT-56 | **Given** a survey that closes on June 22 at 10:00 and three participants, one who answered, one who attended no class and one who attended and has not answered, **when** it is June 21 at 10:00, **then** the third alone receives one email. **When** the hosts look again, **then** nobody receives a second one. | Implemented | ADR 0221, NOT-56 | `FeedbackRemindersTests.ADayBeforeTheClosing_WhoeverHasNotAnswered_IsRemindedOnce` |
| AC-NOT-57 | **Given** a participant who answered and deleted their answer, **when** the reminders leave, **then** they receive one like anybody who has not answered. **When** they delete it after the reminders left, **then** they receive nothing. | Implemented | ADR 0221, NOT-56 | `FeedbackRemindersTests.ADeletedAnswer_IsRemindedLikeNone`, `FeedbackRemindersTests.AnAnswerDeletedOnceTheRemindersLeft_BringsNoneBack` |
| AC-NOT-58 | **Given** two hosts that find the same survey due, **when** both save, **then** each participant receives one reminder. | Implemented | ADR 0221, NOT-56 | `FeedbackRemindersTests.TwoHostsReadingTheSameSurvey_StageItOnce`, `FeedbackReminderPersistenceTests.TwoHostsOwedTheSameSurvey_TheSecondIsRefused_AndEachParticipantIsRemindedOnce` |
| AC-NOT-59 | **Given** a reminder that could not leave at once, **when** it is due to be sent again after the participant answered, lost the right to answer or erased their account, or after the survey closed, **then** nothing is sent. | Implemented | ADR 0221, NOT-56 | `FeedbackRemindersTests.OnceThereIsNothingLeftToAsk_NothingIsDelivered` |
| AC-NOT-60 | **Given** answers of Ana removed on January 1, February 1, March 1 and April 15, 2027, each at 10:00 UTC, **when** their emails arrive, **then** the second says that two warnings are active and that this one ends on May 2 at 12:00 in Brussels, the third that stars and comments are suspended until May 30 at 12:00, and the fourth that it adds no warning and recalls that same end. **Given** an end at 10:00:37 UTC, **then** the email says 12:01. | Implemented | ADR 0225, NOT-57, #482 | `ParticipantAccountQueryTests.ARemovedAnswer_TellsWhatItCostAtTheDecision`, `NotificationComposerTests.CommentRemoved_SaysWhatItCosts_AndUntilWhen`, `NotificationComposerTests.CommentRemoved_NeverAnnouncesAnEndTooEarly` |
| AC-NOT-61 | **Given** a participant whose right to answer is suspended, **when** a session they attended is completed, **then** they are thanked without an invitation, no reminder follows, and the others receive both. **Given** a suspension that ends at the instant the reminders leave, **then** they receive theirs. | Implemented | ADR 0225, NOT-49, NOT-56, #482 | `ParticipantNoticeTests.Completion_AddsTheInvitationForInvitedParticipantsAlone`, `FeedbackRemindersTests.ASuspendedParticipant_IsRemindedOnceTheyMayAnswerAgain` |

### 12. Complementary scenarios

Moved to **Availability, travel and calendars**

- [`AC-SES-06`, `AC-SES-07`](../Scheduling/acceptance-criteria/availability-travel-and-calendars.md#calendar-reservations)
- [`AC-ENR-55`](../Scheduling/acceptance-criteria/availability-travel-and-calendars.md#participant-travel)

Moved to **Delivery, capacity, rooms and closures**

- [`AC-DEL-05`, `AC-DEL-06`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#capacity-and-occupancy)
- [`AC-DEL-07`, `AC-DEL-08`, `AC-DEL-09`, `AC-DEL-10`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#joining-details)
- [`AC-DEL-04`](../Scheduling/acceptance-criteria/delivery-capacity-rooms-and-closures.md#remote-access-changes)

Moved to **Session lifecycle, publication and freeze**

- [`AC-PUB-12`](../Scheduling/acceptance-criteria/session-lifecycle-publication-and-freeze.md#enrollment-timing)
- [`AC-PUB-13`, `AC-PUB-14`](../Scheduling/acceptance-criteria/session-lifecycle-publication-and-freeze.md#unpublishing-and-cancellation)

Moved to **Cancellation and shared notifications**

- [`AC-CAN-05`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#enrollment-after-cancellation)
- [`AC-CAN-06`](../Scheduling/acceptance-criteria/cancellation-and-shared-notifications.md#canceling-one-occurrence)

Moved to **Enrollment, withdrawal and history**

- [`AC-ENR-19`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#admission-and-enrollment-deadlines)
- [`AC-ENR-20`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#withdrawal-and-a-new-episode)
- [`AC-ENR-30`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#reading-a-completed-session)
- [`AC-ENR-41`, `AC-ENR-42`, `AC-ENR-43`](../Scheduling/acceptance-criteria/enrollment-withdrawal-and-history.md#training-title-in-my-enrollments)

Moved to **Seats, prerequisites and accommodations**

- [`AC-ENR-70`, `AC-ENR-71`, `AC-ENR-72`, `AC-ENR-73`, `AC-ENR-74`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#confirming-the-current-prerequisites)
- [`AC-ENR-21`, `AC-ENR-22`, `AC-ENR-23`, `AC-ENR-24`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#seat-availability-and-deadlines)
- [`AC-ENR-25`, `AC-ENR-26`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#seat-display-and-notifications)
- [`AC-ENR-65`, `AC-ENR-66`, `AC-ENR-67`, `AC-ENR-68`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#sharing-and-deleting-requests)
- [`AC-ENR-69`](../Scheduling/acceptance-criteria/seats-prerequisites-and-accommodations.md#moving-to-another-room)

Moved to **Waiting lists, invitations and transfers**

- [`AC-ENR-56`](../Scheduling/acceptance-criteria/waiting-lists-invitations-and-transfers.md#inviting-a-member-after-closing)
- [`AC-ENR-57`](../Scheduling/acceptance-criteria/waiting-lists-invitations-and-transfers.md#moving-an-enrollment)

Moved to **Pricing, refunds and departure**

- [`AC-FIN-06`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#setting-and-freezing-a-price)
- [`AC-FIN-09`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#delivered-time-and-rounding)
- [`AC-ENR-53`](../Scheduling/acceptance-criteria/pricing-refunds-and-departure.md#leaving-after-teaching-begins)

Moved to **Rescheduling and pending dates**

- [`AC-RES-05`, `AC-RES-06`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#notice-periods-and-the-new-slot)
- [`AC-ENR-38`, `AC-ENR-39`, `AC-ENR-40`, `AC-ENR-46`, `AC-ENR-80`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#withdrawal-and-refusal-before-teaching-starts)
- [`AC-ENR-45`, `AC-ENR-47`, `AC-ENR-48`, `AC-ENR-49`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#access-and-activity-while-dates-are-pending)
- [`AC-ENR-50`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#following-up-on-missing-dates)
- [`AC-ENR-58`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#declining-one-class)
- [`AC-ENR-51`](../Scheduling/acceptance-criteria/rescheduling-and-pending-dates.md#withheld-training-in-my-enrollments)

Moved to **Refusals, discipline and exclusions**

- [`AC-ENR-27`, `AC-ENR-88`](../Scheduling/acceptance-criteria/refusals-discipline-and-exclusions.md#refusal-and-notice)
- [`AC-ENR-28`, `AC-ENR-29`, `AC-ENR-36`](../Scheduling/acceptance-criteria/refusals-discipline-and-exclusions.md#access-to-prior-decisions)
- [`AC-ENR-31`, `AC-ENR-32`, `AC-ENR-33`, `AC-ENR-34`](../Scheduling/acceptance-criteria/refusals-discipline-and-exclusions.md#reprimands-and-exclusion)
- [`AC-ENR-35`, `AC-ENR-86`](../Scheduling/acceptance-criteria/refusals-discipline-and-exclusions.md#signature-and-decision-dates)
- [`AC-ENR-37`](../Scheduling/acceptance-criteria/refusals-discipline-and-exclusions.md#restoring-an-omitted-entry)

Moved to **Reminders and reconfirmation**

- [`AC-ENR-54`](../Scheduling/acceptance-criteria/reminders-and-reconfirmation.md#invitation-and-replies)
- [`AC-ENR-89`](../Scheduling/acceptance-criteria/reminders-and-reconfirmation.md#concurrent-withdrawal)

Moved to **Attendance and completion**

- [`AC-ENR-44`, `AC-ENR-52`](../Scheduling/acceptance-criteria/attendance-and-completion.md#personal-evidence-and-statements)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-ENR-59 | **Given** a participant enrolled in five weekly classes, **when** they ask to miss the second and third and return for the fourth, **then** nothing changes until the trainer approves. **When** the second class moves before the answer, **then** the approval is refused, nothing is saved, and the participant asks again with the new date. | Implemented | ADR 0199, ENR-67, ENR-68 | `AttendanceTest.ABreak_IsAskedAnsweredAndEndedEarly_WithTheSeatsKept`, `ParticipationBreakTests.AMovedClass_MakesTheRequestAndItsApprovalStale`, `ParticipationBreakScreenTests.AskingForABreak_ShowsEveryDate_ThenSendsTheStartsShown`, `SessionParticipantBreaksTests.AStaleAnswer_Explains_AndRefreshesTheRoster` |
| AC-ENR-60 | **Given** an approved break over two classes, **when** the participant returns after the first one began, **then** the first stays on break, the second is theirs again with the seat they had, and a second click changes nothing. | Implemented | ADR 0199, ENR-70, ENR-72 | `AttendanceTest.ABreak_IsAskedAnsweredAndEndedEarly_WithTheSeatsKept`, `ParticipationBreakServiceTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakHandlerTests.ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest`, `ParticipationBreakScreenTests.ReturningEarly_NamesTheClassesGivenBack` |
| AC-ENR-61 | **Given** a participant who reported their absence from yesterday’s class and is marked absent, **when** they ask for the same training’s class of tomorrow, its trainer proposes it and they confirm, **then** they hold a place and read the way in for that date alone, pay nothing, and still have one enrollment. | Implemented | ADR 0200, ENR-74 to ENR-78, ENR-81 | `AttendanceTest.AMissedClass_IsMadeUpInAnotherSession` |
| AC-ENR-82 | **Given** a participant who stayed away from yesterday’s class without a word, **when** they ask to make it up, **then** the request is refused and says that only an absence reported beforehand can be made up. **Given** they reported it the evening before and administration refused to excuse it, **then** they may ask. | Implemented | ADR 0207, ENR-74, ATT-29 | `MakeUpTests.Request_OfAnAbsenceNobodyReported_IsRefused`, `MakeUpTests.Request_OfAReportedAbsence_IsAcceptedWhateverItsJustification`, `AttendanceTest.AnAbsenceNobodyReported_CannotBeMadeUp` |
| AC-ENR-62 | **Given** one seat left in the room on that date and an offer of the waiting list holding it, **when** the trainer proposes that class, **then** the proposal is refused, nothing is saved, and the member who was waiting keeps the offer. | Implemented | ADR 0200, ADR 0211, ENR-79 | `MakeUpTests.Proposal_NeverTakesAPlaceReservedForTheWaitingList`, `MakeUpPersistenceTests.AGuestAndAWaitingOffer_OnlyOneTakesTheLastPlace` |
| AC-ENR-63 | **Given** a proposal made on Monday at 10:00 for a class on Tuesday at 09:00, **when** the participant confirms on Tuesday at 08:59, **then** the place is theirs. **When** they confirm at 09:00, **then** it is refused. | Implemented | ADR 0200, ADR 0211, ENR-77 | `MakeUpTests.Proposal_HoldsThePlaceForThreeDays_AndNeverPastTheStart`, `MakeUpTests.Confirmation_AtTheStartOrForAnotherDate_ChangesNothing` |
| AC-ENR-64 | **Given** a make-up booked for Thursday, **when** the trainer moves that class to the next Thursday, **then** the place stays held and the participant has three days to confirm the new date. **When** the trainer cancels it instead, **then** the request is open again and both are told. | Implemented | ADR 0200, ADR 0211, ENR-83 | `MakeUpReadTests.AMovedHost_AsksForAFreshConfirmation`, `MakeUpReadTests.ACanceledHost_ReopensTheRequest` |
| AC-ENR-83 | **Given** a room of ten, a minimum of five and three participants, **when** the trainer proposes a class to an absent participant, **then** one place is held for three days and six are left. **When** they do not answer in time, **then** seven are left and one of their three proposals is used. | Implemented | ADR 0211, #389, ENR-100, ENR-101, ENR-103 | `MakeUpTests.Proposal_HoldsOnePlaceOfTheRoom_UntilNobodyAnswered` |
| AC-ENR-84 | **Given** a session in a room of ten that needs ten participants, **when** the trainer proposes one of its classes as a make-up, **then** the proposal is refused, whether three or seven people are enrolled. **Given** a minimum of nine, **then** it is accepted. | Implemented | ADR 0211, #389, ENR-101 | `MakeUpTests.Proposal_InARoomAlone_LeavesTheMinimumReachable` |
| AC-ENR-85 | **Given** a hybrid session whose room is full on that date, **when** a make-up is proposed, **then** the participant follows the class remotely and no participant loses a seat. | Implemented | ADR 0211, #389, ENR-102 | `MakeUpTests.Proposal_InAFullHybridRoom_HoldsARemoteSeat` |
| AC-ENR-90 | **Given** a room of ten that needs ten participants, where ten enrolled and two left after the session was confirmed, **when** the trainer proposes one of the two free places to Toto for a make-up class, **then** the place is held for him. **Given** the same room between the close and that confirmation, **then** the proposal is refused. | Implemented | ADR 0211, #389, ENR-101 | `MakeUpTests.Proposal_AroundTheSettlement_IsHeldToTheMinimumUntilThen` |
| AC-ENR-87 | **Given** a participant who missed a class on 1 February and its make-up class on 8 February, **when** they ask for another make-up, **then** both classes stay in My commitments. | Implemented | #422, ENR-106 | `PersonalCalendarQueryTests.AMissedMakeUpClass_StaysInTheHistory_OnceAnotherIsAskedFor`, `AttendanceTest.AMissedMakeUpClass_StaysInMyCommitments_BesideTheNextOne` |
| AC-ENR-75 | **Given** a session completed on March 1 at 10:00, a participant late at one class and absent from the other, and a participant absent from both, **when** they answer on March 15 at 9:59, **then** the first is recorded and the second is refused. **When** the first had waited until 10:00, **then** the survey is closed. **Given** two participants who missed the second of three classes on break and did not come to the third, **when** only one of them attended the first, **then** that one may answer and the other may not. | Implemented | ADR 0220, #364, #471 | `FeedbackSurveyTests.Answer_AroundTheDeadline_IsAcceptedOnlyBeforeIt`, `FeedbackSurveyTests.Answer_DependsOnOneAttendedClass`, `FeedbackApplicationServiceTests.AnAbsentParticipantOrALateAnswer_IsRefusedWithoutASave`, `FeedbackHandlerTests.AnAbsentParticipantOrALateAnswer_IsRefusedWithoutASave`, `FeedbackApplicationServiceTests.AfterABreak_OnlyWhoeverAttendedAClass_MayAnswer`, `FeedbackHandlerTests.AfterABreak_OnlyWhoeverAttendedAClass_MayAnswer` |
| AC-ENR-76 | **Given** a participant with the survey open in two tabs, **when** they send a first answer from both at the same time, **then** one is recorded and the other is refused, and nothing mixes the two. **When** they send the second one later, **then** it replaces the first. | Implemented | ADR 0220, #471 | `FeedbackApplicationServiceTests.AnAnswerThatLosesTheRace_IsAConflict`, `FeedbackHandlerTests.AnAnswerThatLosesTheRace_IsAConflict`, `FeedbackSurveyPersistenceTests.TwoAnswersOfOneEnrollmentAtOnce_CountOnce`, `FeedbackApplicationServiceTests.APresentParticipant_Answers_ThenReplacesTheirAnswer`, `FeedbackHandlerTests.APresentParticipant_Answers_ThenReplacesTheirAnswer` |
| ~~AC-ENR-77~~ | Two answers left one row of totals and the list of the enrollments that answered. Each answer is now a row of its own. Replaced by AC-ENR-94. | Withdrawn | ADR 0220, #471 | — |
| AC-ENR-78 | **Given** a survey open for thirteen more days that nobody has answered, **when** its trainer opens the session, **then** they read that there is no answer yet, never 0, and when it closes. **When** a first participant gives 5 stars to the trainer and 3 to the training, **then** the trainer reads 5.0 and 3.0 at once. **When** a second one gives 4 and 4, **then** they read 4.5 and 3.5. They are not told how many answered. Another trainer finds nothing. | Implemented | ADR 0220, #471 | `FeedbackApplicationServiceTests.AnotherTrainerOrASessionWithoutASurvey_FindsNothing`, `FeedbackHandlerTests.AnotherTrainerOrASessionWithoutASurvey_FindsNothing`, `FeedbackSurveyTests.Averages_ExistFromTheFirstAnswer`, `FeedbackApplicationServiceTests.ASecondAnswer_MovesTheAverages_WhileTheSurveyIsOpen`, `FeedbackHandlerTests.ASecondAnswer_MovesTheAverages_WhileTheSurveyIsOpen`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce` |
| AC-ENR-79 | **Given** an invited participant who reads Russian, **when** they open the survey, **then** the page says in Russian, before the button, that the answer counts and is visible at once, and may appear on public pages without their name. It says that the trainer never sees their name but may guess it in a small group, and that an administrator can look up who wrote an offensive comment. It says until when the answer can be changed, and that it can be deleted at any time. | Implemented | ADR 0220, #471 | `FeedbackTests.BeforeSending_ThePageSaysWhatBecomesOfTheAnswer` |
| AC-ENR-91 | **Given** an open survey, **when** a participant sends an answer with a rating missing, 0, 6 or 3.5, **then** it is refused and nothing is saved. **When** a comment has 1,000 characters, **then** it is recorded. With 1,001 it is refused. | Implemented | ADR 0220, #471 | `FeedbackAnswerTests.Ratings_GoFromOneToFive`, `FeedbackAnswerTests.Comment_HasAThousandCharactersAtMost`, `FeedbackApplicationServiceTests.AnInvalidReview_IsRefusedWithoutASave`, `FeedbackHandlerTests.AnInvalidReview_IsRefusedWithoutASave`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce` |
| AC-ENR-92 | **Given** Zoé, who gave the trainer 5 stars and wrote “Attentive, answers every question.”, in a survey that closes on June 22 at 10:00, **when** she sends 4 stars without a comment at 9:59, **then** that is her answer and the comment is gone. **When** she sends another one at exactly 10:00, **then** it is refused. **When** she deletes her answer the next day, **then** it no longer counts in the average. | Implemented | ADR 0220, #471 | `FeedbackAnswerTests.Change_ReplacesTheWholeAnswer_UntilTheClosing`, `FeedbackApplicationServiceTests.APresentParticipant_Answers_ThenReplacesTheirAnswer`, `FeedbackHandlerTests.APresentParticipant_Answers_ThenReplacesTheirAnswer`, `FeedbackApplicationServiceTests.OnceClosed_TheAnswerIsReadAndDeleted_ButNotChanged`, `FeedbackHandlerTests.OnceClosed_TheAnswerIsReadAndDeleted_ButNotChanged` |
| AC-ENR-93 | **Given** a participant who answered, **when** their only mark is corrected to absent while the survey is open, **then** their answer stays and they can still change it. A participant who had not answered no longer can. | Implemented | ADR 0220, #471 | `FeedbackSurveyTests.Answer_FollowsTheMarkAsCorrected_AndKeepsWhatWasGiven`, `FeedbackApplicationServiceTests.AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange`, `FeedbackHandlerTests.AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange` |
| AC-ENR-94 | **Given** a session with an answer, **when** its trainer, an administrator and another participant read the survey, the roster and their own enrollments on either host, **then** no response says who answered, by member ID, by name or by enrollment. The author alone reads their own answer. | Implemented | ADR 0220, #471 | `FeedbackRules.NoEvent_TellsThatSomebodyAnswered`, `FeedbackRules.OnlyTheAnswerAndItsRepository_ReadWhoGaveIt`, `FeedbackRules.NoReadOfASurvey_NamesAParticipant`, `FeedbackApplicationServiceTests.SomebodyElsesEnrollment_IsNotFound`, `FeedbackHandlerTests.SomebodyElsesEnrollment_IsNotFound`, `FeedbackSurveyStorageTests.AnAnswer_ComesBackAsItWasWritten_ToItsAuthorAlone`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce` |
| AC-ENR-95 | **Given** a participant who answered the surveys of two sessions, **when** they erase their account, **then** both answers are deleted and count in no average. **When** the fact is delivered again, **then** nothing changes. The answers of the others stay. | Implemented | ADR 0220, #471 | `FeedbackErasureConsumerTests.AnErasedAccount_TakesAllItsAnswersWithIt`, `AttendanceTest.TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce` |
| AC-ENR-96 | **Given** an answer about a session that ended on March 1, 2027, **when** the nightly cleanup runs on April 1, 2029, **then** the enrollment and the answer lose the participant in the same save, and the stars and the comments stay. In report-only mode, or for a session on hold, both keep them. | Implemented | ADR 0220, ADR 0184, RET-04 | `ParticipantRetentionWorkerTests.Unlinking_ForgetsWhoAnsweredTheSurvey_InTheSamePass`, `ParticipantRetentionWorkerTests.Unlinking_Waits31DaysAfterTheWindowCloses` |
| AC-ENR-97 | **Given** a comment that calls a trainer an idiot, **when** a visitor without an account reports it as insulting, **then** the administration finds it among the comments that wait, with its text and its ground, and visitors and its author still read it. **When** somebody reports it as a low rating, **then** the report is refused. | Implemented | ENR-115, ENR-116, #471 | `CommentReportTests.ReportComment_LeavesTheCommentReadable_UntilADecision`, `CommentModerationChangeTests.AReport_Waits_AndLeavesTheComment`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-98 | **Given** an answer with 1 star and an insult for the trainer, and 3 stars and a comment for the training, **when** an administrator removes the insult, **then** both comments and all the stars are gone and the averages follow at once. The administration still reads both comments, with who removed them and when. | Implemented | ENR-117, #471 | `CommentReportTests.Remove_KeepsTheWholeAnswerForTheAdministration`, `CommentModerationChangeTests.ARemoval_TakesTheWholeAnswer_AndKeepsItForTheAdministration`, `CommentReportsTests.ADecision_IsConfirmedOnTheLatestWords`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-99 | **Given** two administrators who read the same report, **when** one removes the comment and the other then keeps it, **then** the second decision is refused, the comment stays removed and its author has one warning. | Implemented | ENR-117, #471 | `CommentReportTests.ASecondDecision_IsRefused`, `CommentModerationChangeTests.ALostRace_IsAConflict`, `CommentModerationChangeTests.ADecisionOutOfTurn_IsRefused`, `FeedbackSurveyPersistenceTests.TwoDecisionsAtOnce_CountOnce`, `CommentReportsTests.ADecisionNotTaken_IsSaid`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-100 | **Given** Ana, whose answers were removed on January 1 and February 1, 2027, at 10:00 UTC, **when** she answers for another session, **then** it is accepted. **Given** a third removal on March 1 at 10:00 UTC, **when** she reads her right to answer, **then** she finds three active warnings and a suspension until May 30 at 10:00 UTC, 2,160 hours later. On April 1 at 10:00 UTC two warnings are left, and the end has not moved. | Implemented | ENR-118, ENR-129, #471, #482 | `FeedbackRightTests.Warn_AThirdTime_SuspendsForNinetyDays_WhateverEndsMeanwhile`, `FeedbackApplicationServiceTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `FeedbackHandlerTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd` |
| AC-ENR-101 | **Given** a removed comment, **when** an administrator looks for its author without a reason, **then** the search is refused and nothing is recorded. **When** they write “Complaint 12.”, **then** the search is recorded with their name and that reason, and they alone read the member ID. **When** another administrator opens the report, **then** they read who searched and why, and no member ID. | Implemented | ENR-121, #471 | `CommentReportTests.ASearch_NamesTheRemovedAnswerAndWhoAsked`, `CommentModerationChangeTests.ASearch_IsRecorded_AndAnswersWhoeverMadeIt`, `CommentModerationChangeTests.ASearchWithoutAReasonOrARemoval_IsRefused`, `CommentReportsTests.ASearch_ShowsTheMemberToWhoeverAsked`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-102 | **Given** a comment that was reported, then removed, **when** its trainer, a visitor or an administrator reads any page, the reports included, **then** nothing gives the name, the member ID or the enrollment of its author. No fact of the outbox quotes the comment. | Implemented | ENR-111, ENR-121, #471 | `FeedbackRules.NoReadOfASurvey_NamesAParticipant`, `FeedbackRules.TheRemovalOfAnAnswer_IsAnnouncedWithoutItsAuthor`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-103 | **Given** a reported comment, **when** its author deletes the answer before anybody decides, **then** the report is gone, no search can find who wrote it, and the author has no warning. | Implemented | ENR-112, ENR-116, #471 | `CommentModerationChangeTests.AnAnswerDeletedByItsAuthor_LeavesNothingToDecideOrFind`, `CommentReportTests.Change_WithoutTheReportedComment_EndsItsReport`, `FeedbackSurveyPersistenceTests.ARemovalAgainstADeletion_LetsTheFirstWin`, `CommentReportsTests.AReportThatMovedOn_AsksNothing` |
| AC-ENR-104 | **Given** a member whose answer was removed while the survey is open, **when** they open the survey again, **then** it says that an administrator removed their answer. They have nothing to change or delete, and a new answer is refused, even with stars alone. | Implemented | ENR-120, #471 | `FeedbackApplicationServiceTests.TheAuthorOfARemovedAnswer_CanNeitherDeleteNorReplaceIt`, `FeedbackHandlerTests.TheAuthorOfARemovedAnswer_CanNeitherDeleteNorReplaceIt`, `FeedbackTests.ARemovedAnswer_IsSaidAndNothingIsLeftToDo`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-105 | **Given** a public page with three comments, **when** a visitor without an account reports the second one as insulting, **then** that comment alone is reported, they read that an administrator will read it, and it stays on the page. | Implemented | ENR-123, #471 | `ReviewsTests.Reporting_NamesTheChosenComment_AndLeavesItOnThePage`, `ReportCommentDialogTests.Sending_ReportsTheCommentForTheChosenGround`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone` |
| AC-ENR-106 | **Given** a visitor who starts to report a comment, **when** they have not chosen between insulting and discriminatory, **then** they cannot send the report. Before sending they read the comment again, that a bad opinion is no reason, and that an administrator decides. | Implemented | ENR-123, #471 | `ReportCommentDialogTests.Opened_TheDialogAsksForAGround` |
| AC-ENR-107 | **Given** a comment removed or kept by an administrator since the page was read, **when** a visitor reports it, **then** they are told, nothing is left to send, and the page shows its present comments. | Implemented | ENR-123, #471 | `ReportCommentDialogTests.ACommentThatCannotBeReportedAnyMore_LeavesOnlyTheWayOut`, `ReviewsTests.ReportingACommentThatIsGone_ReadsThePageAgain` |
| AC-ENR-108 | **Given** a visitor who reported ten comments in fifteen minutes, **when** they report another, **then** they are asked to wait fifteen minutes, and their choice stays on screen. | Implemented | ENR-123, #471 | `ReportCommentDialogTests.ARefusalThatPasses_LetsTheReaderTryAgain`, `BffTests.A_visitors_eleventh_report_of_a_comment_is_refused_at_this_door` |
| AC-ENR-110 | **Given** a trainer and a training nobody has rated, in a survey still open, **when** a participant gives 5 stars to the trainer with “Attentive, answers every question.” and 3 to the training with “Too short.”, **then** a visitor who is not signed in reads 5.0 and that comment on the trainer's page, and 3.0 and the other one on the training's, at once. **When** the participant sends 2 stars and “Much too short.” for the training, **then** the visitor reads those instead. | Implemented | ENR-125, ADR 0223, #471 | `ReviewApplicationServiceTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `ReviewHandlerTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic` |
| AC-ENR-111 | **Given** a published answer, **when** anybody reads the reviews on either host, **then** the response holds the average, its range, and each comment with its text and its own identifier. It names nobody, no date, no session, no stars of a comment and no identifier of the answer, and the two comments of one answer have different ones. | Implemented | ENR-127, ADR 0223, ADR 0224, #471 | `ReviewApplicationServiceTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `ReviewHandlerTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic`, `AttendanceTest.AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone`, `FeedbackRules.ThePublicReviews_TellNothingAboutAnAnswerButItsText` |
| AC-ENR-112 | **Given** a trainer on offer whom nobody has rated, **when** a visitor opens their page, **then** it says that there are no ratings yet. It shows neither 0 nor a list of comments. | Implemented | ENR-126, ADR 0223, #471 | `PublicRatingTests.Create_WithoutARating_IsRefused`, `PublishedReviewsTests.WithoutAnAnswer_ThereIsNoRatingAndNoComment`, `ReviewApplicationServiceTests.WithoutAnAnswer_ThereIsNoRating`, `ReviewHandlerTests.WithoutAnAnswer_ThereIsNoRating`, `AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic`, `ReviewsTests.WithoutARating_ThePageSaysSo` |
| AC-ENR-113 | **Given** a training with four ratings, **when** a visitor reads its average, **then** they read “Fewer than 5 ratings”. **When** a fifth arrives, **then** they read “5 ratings or more”, up to the nineteenth. The words change again at 20 and at 100. | Implemented | ENR-126, ADR 0223, #471 | `PublicRatingTests.Create_ForSomeRatings_TellsTheRangeTheyFallIn`, `ReviewApplicationServiceTests.TheSecondPage_HoldsTheOldestComments`, `ReviewHandlerTests.TheSecondPage_HoldsTheOldestComments`, `ReviewsTests.TheAverage_ComesWithItsRange` |
| AC-ENR-114 | **Given** a rated training, **when** the administration withholds it or suspends its trainer, **then** its reviews are not found, as if it did not exist. **When** the training is on offer again, **then** the same reviews are back. A trainer's reviews leave and return with their page. | Implemented | ENR-128, ADR 0223, #471 | `ReviewApplicationServiceTests.WithoutItsPublicPage_NothingIsFound`, `ReviewHandlerTests.WithoutItsPublicPage_NothingIsFound`, `AttendanceTest.TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic`, `ReviewsTests.OnceTheSubjectIsNotFound_TheSectionLeavesThePage` |
| AC-ENR-115 | **Given** Alice, whose session of a training received 5 stars for her and 4 for the training, **when** the training moves to Bob and his session receives 3 and 2, **then** the training reads 3.0, Alice's page 5.0 and Bob's 3.0. | Implemented | ENR-128, XFR-01, ADR 0223, #471 | `PublishedReviewsTests.Ratings_FollowTheTrainingAndTheTrainerOfTheirSession` |
| AC-ENR-116 | **Given** a training with twelve comments, **when** a visitor opens its page, **then** they read the five latest and buttons for pages 1 to 3. **When** they choose page 3, **then** they read the two oldest. | Implemented | ENR-127, ADR 0223, #471 | `PublishedReviewsTests.Comments_ArePagedLatestFirst_WithoutTheAnswersThatHaveNone`, `ReviewApplicationServiceTests.TheSecondPage_HoldsTheOldestComments`, `ReviewHandlerTests.TheSecondPage_HoldsTheOldestComments`, `FeedbackSurveyPersistenceTests.ThePublicReviews_AreAddedUpAndPagedByTheServer`, `ReviewsTests.TwelveComments_AreReadFiveAtATime` |
| AC-ENR-117 | **Given** a training with five comments, **when** a visitor opens its page, **then** they read all five and there is no page button. | Implemented | ENR-127, ADR 0223, #471 | `ReviewsTests.FiveComments_AreAllShown_WithoutAPageButton` |
| AC-ENR-118 | **Given** three comments, **when** the author of the oldest changes it, **then** the new text stays in third place. **When** they take the comment back and keep their stars, **then** two comments are left and the average still counts the stars. | Implemented | ENR-127, ADR 0223, #471 | `PublishedReviewsTests.AChangedComment_KeepsItsPlace_AndACommentTakenBackLeavesItsStars` |
| AC-ENR-119 | **Given** a participant who comments on the trainer and only gives stars to the training, **when** a visitor reads both pages, **then** the stars count on both, and the comment is on the trainer's alone. | Implemented | ENR-125, ENR-127, ADR 0223, #471 | `PublishedReviewsTests.Comments_ArePagedLatestFirst_WithoutTheAnswersThatHaveNone`, `ReviewApplicationServiceTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `ReviewHandlerTests.ASingleAnswer_IsReadAtOnce_OnBothPages`, `FeedbackSurveyPersistenceTests.ThePublicReviews_AreAddedUpAndPagedByTheServer`, `ReviewsTests.ATrainersPage_AsksAboutTheTrainer`, `ReviewsTests.RatingsWithoutAComment_SaySo` |
| AC-ENR-120 | **Given** warnings of January 1 and February 1, 2027, at 10:00 UTC, **when** another answer is removed on April 1 at exactly 10:00 UTC, **then** two warnings are active and nothing is suspended. **When** it is removed just before, **then** the right to answer is suspended. | Implemented | ENR-118, #482 | `FeedbackRightTests.Warn_AtTheExactEndOfTheFirstWarning_SuspendsNothing`, `FeedbackRightTests.Warn_JustBeforeTheEndOfTheFirstWarning_Suspends`, `CommentModerationChangeTests.ARemovalAtTheEndOfAWarning_IsSaved_AndSuspendsNothing` |
| AC-ENR-121 | **Given** a member suspended until May 30 at 10:00 UTC, **when** a fourth answer of theirs is removed on April 15, **then** its ratings and comments are gone, it gives no warning and the end does not move. **When** one is removed on May 30 at exactly 10:00 UTC, **then** they have one active warning, until August 28, and may answer. | Implemented | ENR-117, ENR-118, #482 | `FeedbackRightTests.Warn_DuringASuspension_CostsNothingMore`, `CommentModerationChangeTests.ARemovalDuringASuspension_GivesNoWarning` |
| AC-ENR-122 | **Given** a suspended member and a survey still open, **when** they send stars alone just before the end, **then** the answer is refused with `FeedbackAnswer.Suspended` and nothing is recorded. **When** they send it at the exact end, without signing in again, **then** it is accepted. | Implemented | ENR-118, #482 | `FeedbackRightTests.Give_DuringASuspension_IsRefused_StarsIncluded`, `FeedbackApplicationServiceTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `FeedbackHandlerTests.TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd`, `AttendanceTest.ASuspendedMember_ReadsUntilWhen_AndAnswersAgainAtTheEnd`, `FeedbackTests.AFormOpenedBeforeTheSuspension_SaysThatNothingWasRecorded` |
| AC-ENR-123 | **Given** a suspended member who answered before, **when** they send other stars or take their comment back, **then** the change is refused and the answer stays as it was. **When** they delete it, **then** its stars and comments are gone. | Implemented | ENR-112, ENR-118, #482 | `FeedbackRightTests.Change_DuringASuspension_IsRefused_AndLeavesTheAnswer`, `FeedbackApplicationServiceTests.ASuspendedMember_DeletesAnEarlierAnswer_AndChangesNothing`, `FeedbackHandlerTests.ASuspendedMember_DeletesAnEarlierAnswer_AndChangesNothing`, `AttendanceTest.ASuspendedMember_ReadsUntilWhen_AndAnswersAgainAtTheEnd`, `FeedbackTests.ASuspendedMember_ReadsAndDeletesTheirAnswer_WithoutChangingIt` |
| AC-ENR-124 | **Given** an answer removed the day before cleanup unlinks its enrollment, **when** an administrator then looks for its author, **then** the answer is gone, the search is refused, and the warning still runs to its end. **When** the warning had already ended, **then** the administration keeps the answer without its author. In a session on hold the answer keeps its author. | Implemented | ENR-119, ENR-122, RET-04, #482 | `ParticipantRetentionWorkerTests.Unlinking_DeletesARemovedAnswer_WhileItsWarningCounts`, `ParticipantRetentionWorkerTests.Unlinking_ForgetsWhoseAnswerWasRemoved_OnceItsWarningHasEnded`, `CommentReportTests.UnlinkAuthor_ForgetsWhoAnswered_AndRefusesTheSearch` |
| AC-ENR-125 | **Given** a warned member, **when** they erase their account, **then** their removed answers, their warnings and their suspension are deleted. | Implemented | ENR-119, ERA-05, #482 | `FeedbackErasureConsumerTests.AnErasedAccount_TakesItsRemovedAnswersAndWarningsWithIt` |
| AC-ENR-126 | **Given** a member with two active warnings and two other reported answers, **when** two administrators remove one each at the same moment, **then** one removal is recorded and starts the suspension, and the other is refused as a conflict. **When** it is sent again, **then** the answer is removed without a warning and the end does not move. | Implemented | ENR-118, #482 | `FeedbackSurveyPersistenceTests.TwoRemovalsForOneMemberAtOnce_NeverReadTheSameWarnings`, `CommentModerationChangeTests.ALostRace_IsAConflict` |
| AC-ENR-127 | **Given** four answers of one member removed before warnings expired, on January 5, 10, 20 and 25, 2027, at 10:00 UTC, **when** the change is deployed on February 1, **then** they are suspended until April 20 at 10:00 UTC, and the fourth removal gave no warning. No period starts at the deployment. | Implemented | ENR-118, ADR 0225, #482 | `FeedbackRightMigrationTests.ExistingRemovals_CountFromTheirOwnDecisions` |

## Open questions

Each question waits for a business decision. Until one is taken, the code does what the middle
column says, which is not a decision. The last column names the rules the answer may change. A rule
with nothing built yet keeps the status *Open*. A rule already built keeps the status of what master
does, as the implemented rules under OPEN-50 do, and the decision may still change it.

| ID | Question | What master does today | Rules it holds back |
|---|---|---|---|
| OPEN-06 | Which fields of a session stay editable once it is published and before its first seat is taken? | The rules of section 2 (Freeze details) hold for what the domain refuses today; the price is frozen by the first enrollment (FIN-18), and an occurrence that has begun is neither moved nor removed by an ordinary edit (RES-12, RES-13). | PUB and FIN rules on the freeze |
| OPEN-13 | How are the refunds of a session canceled for its minimum carried out? | Scheduling sends notices and determines the amount owed (MIN-11, FIN-11). No money moves. | MIN-11 |
| OPEN-50 | What additional safeguards apply to financial evidence and copies outside Scheduling? What may participants access, rectify or contest, on what legal basis are assessments shared across trainers, and is a data protection impact assessment required (ADR 0148)? | Erasure removes the account name. RET-01 through RET-06 limit access, report retained enrollments and, once a deployment turns cleanup on, remove expired sheet details and refusal motives and unlink each enrollment 31 days after its operational window. Participants cannot read or contest an assessment on the platform. See the [retention policy](participant-retention.md) and its [legal review](participant-retention.md#approval-and-legal-review). | ENR-38, ATT-05, EVA-02, RET-01–06 |
| OPEN-53 | May a participant change the seat they hold for an occurrence that awaits a new date, and until when? | `TrainingSession.MoveSeat` still judges the occurrence by its former slot: a change is taken until forty-eight hours before it and refused from then on (ENR-26). My enrollments offers no change and announces no deadline for such an occurrence (ENR-34). | ENR-26, ENR-34 |
| OPEN-54 | From when does the retention window of a confirmed enrollment run while an occurrence awaits a new date? | From the latest slot on record, a former slot included (`EnrollmentVisibility`): an enrollment that awaits new dates for 24 months leaves the operational views like one whose session ended then (RET-01), and is unlinked 31 days later when cleanup is on (RET-04). | RET-01, RET-04 |
| OPEN-56 | Does a seat that awaits new dates count as active in reporting, apart from the access it gives? | Nothing counts active enrollments: activity is read by the member's own reads and by the way in alone. Such a seat reads `isActive` false and `awaitsNewDates` true, and stays counted in the room and on the roster like any confirmed seat. | ENR-42, ENR-52 |
| OPEN-57 | May a participant decline a class that was interrupted while under way and moved to another date (#312)? | No. They followed part of it, and the refund owed for the other half is not defined. They can leave the session (ENR-58) or report an absence (ATT-30). | ENR-64 |
| OPEN-60 | Should the calendar file leave out the classes that are over (#361)? | No. It covers everything My commitments keeps, 24 months of history included, so that a class corrected late is corrected in the copy too. | CAL-13 |
| OPEN-61 | May the calendar file name the city of a class held in a room (#361)? | Yes, the city alone, as My commitments shows it. The address and the access instructions stay out. | CAL-14, CAL-17 |
| OPEN-62 | Should a trainer be told by email when a participant asks for accommodations or changes the request (#362)? | No. The schedule of the trainer’s classes and that of the administration show how many requests are open. An email that names no need still tells that somebody has one. | ENR-87, NOT-46 |
| OPEN-63 | On which legal basis are practical needs processed, is an impact assessment required, and how long may a backup keep a deleted request (#362)? | The platform records an explicit consent and deletes from the live database. The repository defines no backup expiry. See the [privacy review](participant-retention.md#practical-accommodations). | ENR-85, ENR-88 |
| OPEN-64 | May a trainer state that a training has no prerequisites, so that its members are asked nothing (#363)? | No. The Catalog requires a text (TRG-05). A trainer who asks for nothing writes so, and the member confirms that sentence (ENR-90). | TRG-05, ENR-90 |
| OPEN-65 | May the trainer or the administration read what a participant declared, and should it outlive the link to its participant (#363)? | The participant alone reads it (ENR-94), and unlinking clears it with the discipline details (RET-04). | ENR-93, ENR-94, RET-04 |
| OPEN-66 | Should somebody who attended a class and then left or was excluded be asked for their opinion? May a replacement trainer read the averages of a session they partly taught? | No to both. Only a confirmed enrollment is invited, and only the session's own trainer and the administration read the averages. | ENR-95, ENR-98 |
| OPEN-72 | Is a session that went on below its minimum, because it had already begun (MIN-12), rated like the others (#471)? | Yes. Every completed session has a survey, and nothing reads its minimum. | ENR-95 |

### Settled questions

Kept so that an identifier met elsewhere still leads somewhere.

| ID | Question | Settled by |
|---|---|---|
| ~~OPEN-52~~ | After how long must a postponement without a date be reviewed, who is reminded then, and who takes over an occurrence that still has no date (#320)? | The responsible trainer is reminded after fourteen days and the administration alerted seven days later, for one occurrence or all of them. Nothing is canceled automatically (ADR 0197, NOT-38, #310). |
| ~~OPEN-51~~ | What is a participant told when the administration withholds the training of a session they hold a seat in? | That it is withheld, and never why. ADR 0187: confirmed participants of a session the withholding first keeps receive the notice of a kept session, whose words name neither the administration nor a reason (INT-04, NOT-12, AC-NOT-33), and My enrollments reads "Withheld" beside the title until the training is released (ENR-50, AC-ENR-51, #314). |
| ~~OPEN-10~~ | Which data of a training stays readable in Scheduling's history? | The title alone. ADR 0185: each enrollment keeps the title its training carried when the seat was taken, and its participant reads it beside the present one, struck through with "Canceled" once the training is deleted (ENR-49, ENR-50, #314). Every other read and every notice still names the present title or none (NOT-09). |
| ~~OPEN-15~~ | When must Scheduling stop keeping identifiable participant data for each purpose, including financial evidence and linked enrollment identifiers? | 31 days after the 24-month window, unlink. ADR 0184: RET-01 still hides the enrollment at 24 months, and cleanup unlinks its participant 31 days later, keeping the seat, agreed price and refunds (RET-04). The remaining questions moved to OPEN-50. |
| ~~OPEN-49~~ | Should participants hear about a training leaving the public catalog when their session continues unchanged? | Yes. When the trainer unpublishes the training and the session is kept, email confirmed participants to reassure them that their enrollment remains valid. Send no SMS (INT-03, NOT-12, AC-NOT-32, #258). |
| ~~OPEN-48~~ | When is the thank-you due, including when every occurrence was declared not given? | Always at administrative completion, even if every outcome is `NotGiven`. The last scheduled end alone does not trigger the email (ATT-10, ATT-12, NOT-29, AC-NOT-26, #258). |
| ~~OPEN-47~~ | Should participants get a preliminary warning while a replacement could still cover the original time? | No. A pending proposal stays private. If nobody accepts by the scheduled start, warn participants then. If the original time becomes impossible earlier, warn them as soon as that is certain. An accepted replacement at the original time alone triggers no notice (NOT-27, NOT-31, #256, #258). |
| ~~OPEN-14~~ | Should the interface offer a recurring schedule? | Yes. A trainer chooses consecutive days or weekly repetition with a total count. Each occurrence remains explicit (SES-08, SES-22–27, #255). |
| ~~OPEN-25~~ | How long does a negative entry count? | 12 calendar months, matching the [history deadline](participant-retention.md#what-a-trainer-can-learn) for the source refusal or evaluation, and from its effective instant for an exclusion (ENR-39, #247). |
| ~~OPEN-01~~ | How does a member become a trainer? | ADR 0126: registration opens a member, who becomes a trainer by choice (USR-08). |
| ~~OPEN-02~~ | Where does the current price of a session live? | ADR 0124 and ADR 0125: on the session, started once from the training's suggested price; an enrollment keeps a copy (FIN-05, FIN-18, FIN-19). |
| ~~OPEN-03~~ | Does enrolling again revive an enrollment or open a new one? | ADR 0127: a new episode, the old one kept (ENR-14). |
| ~~OPEN-04~~ | How are the cents of a price split between occurrences? | Round the final prorated amount up to the cent, after combining all undelivered durations (FIN-08–09, FIN-12, FIN-16, ADR 0182). |
| ~~OPEN-07~~ | Is the trainer in charge the only one who records attendance? | Only the trainer records attendance (ATT-04, ATT-14, ADR 0122, ADR 0145). An administrator may correct a recorded mark (ATT-13, ADR 0169) and, after the trainer’s window, supply a missing one by accepting the participant’s request (ATT-31, ADR 0198). |
| ~~OPEN-08~~ | Which corrections to attendance are allowed, and until when? | The trainer can change an unlocked mark within the occurrence window. Administrative corrections follow ATT-13. The trainer has seven days after the end even after completion. See ATT-05, ATT-26–27 and [ADR 0168](../adr/0168-keep-attendance-corrections-for-each-occurrence.md). |
| ~~OPEN-09~~ | Which changes to a session's remote access are announced to its participants? | ADR 0139: any change to its address or instructions once a seat is taken, to whoever follows at least one occurrence remotely (ADR 0142), one email per change carrying the new way in, until the session's last occurrence ends (DEL-12, NOT-19). |
| ~~OPEN-12~~ | What proves that an occurrence was given, and that a session is finished? | ADR 0145: the attendance sheet its trainer closes, an occurrence presumed given seven days after it ends, and `Completed` once every occurrence has an outcome (ATT-07 to ATT-12, LIF-13). Accepted and built, with ADR 0149. |
| ~~OPEN-16~~ | May a session be published once its enrollment period has closed? | #170: an open period is accepted, a closed one refused (PUB-08 to PUB-10). |
| ~~OPEN-17~~ | Which of the domain's decisions about a session reach the trainer? | #171 to #173: all of them (sections 3 and 10). |
| ~~OPEN-18~~ | Is there a shortest enrollment period? | No; the minimum is judged when enrollment closes (PUB-11). |
| ~~OPEN-19~~ | May a session that has started be canceled for its minimum? | ADR 0123: never (MIN-12). |
| ~~OPEN-20~~ | What does the cancellation notice say? | NOT-01 through NOT-04 define the message. NOT-10 covers delivery and refund details. NOT-13 settles the participant greeting and the first start in Brussels time (#251). |
| ~~OPEN-21~~ | Should canceling a session end its enrollments? | ADR 0135: yes, in the same save, as `Canceled`, the seats kept counted (ENR-21). |
| ~~OPEN-22~~ | Should the trainer be told when a participant enrolls or withdraws? | ADR 0136: yes, one email per change, naming the participant and the seats now taken; the member is sent a confirmation too; an erased account's seat is announced to nobody (ENR-25, NOT-15 to NOT-17). |
| ~~OPEN-23~~ | Should a notice link to the training, which needs a public address? | ADR 0137: one public address, `PublicSite:BaseAddress`, for every emailed link; the cancellation notice links to the training's page, or to the catalog when the training is withdrawn or gone (NOT-18). |
| ~~OPEN-68~~ | Until when does a member who never got a seat keep their priority for the next session of the training? | #420: twelve months from the start of the session they waited for (WAI-14). |
| ~~OPEN-69~~ | What happens to the priority of the waiting list when a session is published less than ten days before its enrollment opens? | #420: it is reduced to the time that is left, and the opening does not move. With less than twenty-four hours left, nobody is offered a seat before the opening (WAI-12). |
| ~~OPEN-67~~ | How long are the totals of a survey and the list of enrollments that answered kept? | ADR 0220: neither exists any more. The totals collected before it are dropped, because those participants were promised that only averages would be read. Each answer now follows its author (ENR-112 to ENR-114, OPEN-70). |
| ~~OPEN-70~~ | How long may the platform keep who wrote an answer, on which legal basis, and does publishing comments call for an impact assessment (#471)? | #471: no legal review holds anything back, because this project is a showcase that is not meant for production. The author is kept until they delete the answer or erase their account. Otherwise it is kept until their enrollment is unlinked (RET-04, ENR-114). The stars and the comments have no expiry. |
| ~~OPEN-71~~ | How long may a comment be, for how long is an answer given or changed, and when may it be deleted (#471)? | #471: 1,000 characters (ENR-109), fourteen days to give or change an answer (ENR-95, ENR-110), and its deletion at any time (ENR-112). |
| ~~OPEN-73~~ | Does a warning expire, and can the administration give the right to comment back (#471)? | #482: a warning counts for 90 days, and the third active one suspends stars and comments for 90 days. The right comes back by itself, and nobody can give it back earlier (ENR-118, ADR 0225). |
| ~~OPEN-55~~ | Is a participant who withdraws while new dates are pending owed a refund or a compensation? | #502: the full agreed price including VAT, because no refund deadline can be counted (FIN-27, ADR 0227). |
| ~~OPEN-74~~ | May a member contest the removal of their answer (#471)? | #482: no. Nobody contests a removal, a warning or a suspension, and a removed answer never comes back (ENR-118, ENR-120). |

## Decisions reversed since the first register

The first registers, written in French before this page (version 1.5 of 17 December 2026 and
earlier), decided some rules that later decisions reversed. A row above that kept its identifier
states the rule as it stands; this table says what it replaced, so that an older document or a
conversation quoting the former rule can be read against the current one.

| ID | Was | Is now | Record |
|---|---|---|---|
| DEL-03, DEL-04, DEL-05, AC-DEL-01 to 03 | A remote capacity, with the room and the remote room as independent compartments | Only the room has a capacity; a remote room seats whoever joins it | ADR 0141 |
| DEL-08 | The room's capacity never fell below the session's occupancy | It never falls below the seats taken in the room at the occurrence with the highest onsite occupancy | ADR 0142 |
| DEL-09, MIN-02 | The minimum never exceeded the session's total capacity | The minimum is bounded only for a session held in a room alone | ADR 0141 |
| ENR-22, AC-ENR-16 | The offer read seats left on site and remotely | It reads the seats left in the room alone | ADR 0141 |
| ENR-15 | An enrollment went from `Confirmed` to `Withdrawn` only | It may also end `Canceled` with its session | ADR 0135, ADR 0166 |
| ENR-21, AC-ENR-15 | A canceled session left its enrollments `Confirmed`, and refused their withdrawal | They become `Canceled` in the save that canceled the session | ADR 0135 |
| ENR-24, NOT-08 | Only confirmed participants were counted and told | Those canceled with their session are too | ADR 0135 |
| ENR-25, NOT-12 | An enrollment raised no domain event and caused no notice | A seat taken, given back or changed raises an event, and the member and the trainer are told | ADR 0136, ADR 0143 |
| AC-ENR-12 | A member enrolling in a draft was answered 404 | 400 carrying the `NotFound` code, the session being named in the body | ADR 0127 |
| SES-03 | A session had one or more occurrences | A draft may hold none; publication needs one | — |
| LIF-08 | Four statuses | Five, `Completed` added | ADR 0145 |
| LIF-10 | There was no `Completed` status | Withdrawn; see LIF-13 and LIF-18 | ADR 0145 |
| ENR-28 | An occurrence was never canceled alone | It can be, while another was given or is still to come (CAN-07) | ADR 0194 |
| FIN-22 | A participant could not refuse a rescheduled occurrence | They can decline it until its new start (ENR-64) | ADR 0196 |
| DEL-11 | No read gave a participant the way in | A participant reads the way in from the seat they hold | ADR 0138, ADR 0166 |
| DEL-12 | Whether a changed remote room was announced was open | It is announced to the participants who follow an occurrence remotely | ADR 0139 |
| AC-NOT-08 | A cancellation notice carried no link and no sentence about the enrollment | It carries both | ADR 0135, ADR 0137 |
| ENR-23, AC-ENR-17 | A member read each training under its present title alone, and nothing of a training was copied onto an enrollment | The enrollment keeps the title it was taken under, read beside the present one | ADR 0185 |
| ENR-77, ENR-79, ENR-83, AC-ENR-62, AC-ENR-64 | A make-up proposal gave twenty-four hours and held no place, and a class that moved released the place of its guest | It holds a place for three days, and a class that moves keeps it | ADR 0211 |
| WAI-07 | The first class, a cancellation or a closure to newcomers ended every request | The requests keep a priority for the next session of the training | ADR 0213 |
| ENR-61, WAI-15 | Declining an onsite offer, or not answering it, ended the request made in that session alone | It ends every request of the member for the training (WAI-16) | ADR 0213 |
| ENR-96 to ENR-99, AC-ENR-76 to AC-ENR-79 | Four ratings were added to totals, anonymously and for good, and averages were read after the closing from 5 answers | Two ratings with comments are kept with their author, who can change or delete them, and averages are read at once from one answer | ADR 0220 |
| ENR-98, ENR-109 | Nobody but its author read a comment, and the averages stayed with the trainer and the administration | Anybody reads both on the public pages, without the name of an author (ENR-125 to ENR-128) | ADR 0223 |
| ENR-118, ENR-119, AC-ENR-100 | A warning lasted as long as the account, the third one ended the right to comment for good and left the stars, and a removed answer kept its author as long as the account | A warning counts for 90 days, the third active one suspends stars and comments for 90 days, and a removed answer forgets its author with its enrollment, or is deleted while its warning counts | ADR 0225 |
| FIN-14, ENR-10, AC-ENR-04 | A voluntary withdrawal gave no refund, however early | A withdrawal made at least seven days before the first class is owed the full agreed price (FIN-26 to FIN-29) | ADR 0227 |

## Architectural context

These are decisions about how Scheduling is built, not business rules. They are listed so that a
rule above can be read against them; the records are the reference. ARC-01 to ARC-20 keep the
identifiers of the first register.

| ID | Decision | Record |
|---|---|---|
| ARC-01 | Two stacks, layered and CQRS, share one domain model, and every use case exists in both. | ADR 0110, ADR 0111 |
| ARC-02 | `TrainingHub.Shared.Scheduling.Domain` holds the shared model; a stack's own `*.Domain` project stays empty and only relays it. | ADR 0110, ADR 0111 |
| ARC-03 | The domain is pure: it references the kernel alone. | — |
| ARC-04 | No Scheduling project references the Catalog; a question to the Catalog goes through a port no context owns. | ADR 0109, ADR 0116 |
| ARC-05 | An account is the kernel's `UserId`; a trainer is Scheduling's own `TrainerId`, whose value is the Catalog's. | ADR 0112, ADR 0120 |
| ARC-06 | The facts crossing contexts and the ports no context owns are declared in `TrainingHub.Shared.Application`. | ADR 0116, ADR 0119, ADR 0120 |
| ARC-07 | `ITrainingOwnerQuery` answers the training's owning trainer, `ITrainingOfferQuery` whether it is on offer, and the session asks the latter through `ITrainingOffer`, a port beside the aggregate. | ADR 0119, ADR 0120 |
| ARC-08 | A change to a session and to its trainer's calendar goes through `TrainingSessionPlanningDomainService`. | ADR 0117 |
| ARC-09 | Scheduling has its own `DbContext`, unit of work and `scheduling` schema, in the shared database. | ADR 0114 |
| ARC-10 | The domain is handed the present instant and never reads a clock. | ADR 0113 |
| ARC-11 | A repository returns whole aggregates and answers named questions, never arbitrary criteria. | ADR 0028 |
| ARC-12 | A domain event comes with its first real handler. Scheduling raises twenty-four, about a session, an enrollment, an attendance sheet, a make-up, a room closure or a removed answer. | ADR 0132 |
| ARC-13 | `EnrollmentSettlementWorker` settles each session once, at the close of its enrollment, in every host; it decides nothing itself. It first gives back the places of the make-up proposals nobody answered in time, and last offers the seats of the sessions that open soon to the members who waited. | ADR 0121, ADR 0211, ADR 0213 |
| ARC-14 | The consumers, the settlements and the reminders commit through `ISchedulingUnitOfWork`, under optimistic concurrency. | ADR 0114, ADR 0118, ADR 0121 |
| ARC-15 | Every use case that targets a session by its identifier finds it through one guard, which answers somebody else's session as not found. | ADR 0122 |
| ARC-16 | The settlement never cancels for its minimum a session that has already begun. | ADR 0123 |
| ARC-17 | `Enrollment` is an aggregate of its own; the session keeps the count of seats, and only `EnrollmentDomainService` takes or gives one back; a filtered unique index allows one confirmed enrollment per member and session. | ADR 0127 |
| ARC-18 | The price is Scheduling's value object, held by the session; the Catalog holds only a suggested price, read once when a session is created. | ADR 0124, ADR 0125 |
| ARC-19 | The offered sessions are read anonymously, through one definition both stacks share. | ADR 0128 |
| ARC-20 | Scheduling stages its facts in an outbox of its own; a fact carries a cause, never a note, and the recipients are read when it is delivered. | ADR 0132 |
| ARC-21 | A canceled session ends its enrollments in the save that cancels it, through a domain event handler. | ADR 0135 |
| ARC-22 | `OccurrenceReminderWorker` stages each reminder once, from a ledger, in every host. | ADR 0140 |
| ARC-23 | Only the room has a capacity, and it is judged per occurrence; a participant holds one seat per occurrence. | ADR 0141, ADR 0142 |
| ARC-24 | One `AttendanceSheet` per occurrence, an aggregate of its own; `AttendanceSettlementWorker` presumes an occurrence seven days after it ends and completes a session, in every host. | ADR 0145 |
| ARC-25 | A sheet is opened by its trainer, by a cancellation for each occurrence its session held, or by the settlement, and by nothing else. | ADR 0149 |
| ARC-26 | A sheet keeps its occurrence's schedule, and moves with the occurrence when the occurrence is rescheduled, in the same save. | ADR 0150 |
| ARC-27 | An enrollment keeps the title its training carried when the seat was taken: one value set by `Enrollment.Start`, read from the Catalog once by the step both stacks enroll through, and carried by the member's own reads alone. | ADR 0185 |
| ARC-28 | An occurrence says whether it awaits a new date (`TrainingOccurrence.AwaitsNewDate`), and its session says what is still scheduled (`TrainingSession.FirstScheduledStart`, `TrainingSession.LastScheduledEnd`). Every read of activity, of the way in and of a seat fact's start leaves the former slots out through one or the other. That a seat awaits new dates is derived at each read and stored nowhere. | ADR 0186 |
| ARC-29 | A canceled occurrence leaves `TrainingSession.Occurrences` for `TrainingSession.CanceledOccurrences`, so no reader of the schedule has to exclude it. | ADR 0194 |
| ARC-30 | `PendingDates` stages each follow-up once, from a ledger of its own, on the timer of `OccurrenceReminderWorker`. | ADR 0197 |
| ARC-31 | One `FeedbackSurvey` per completed session says who may answer and until when. Each answer is a `FeedbackAnswer`, an aggregate of its own that names its author and shows them to nobody. | ADR 0220 |
| ARC-32 | `FeedbackReminders` stages the reminders of a survey once, from a ledger that names nobody, on the timer of `OccurrenceReminderWorker`. | ADR 0221 |
| ARC-33 | Reports are entities of the `FeedbackAnswer`. A removal deletes that answer and leaves a `RemovedAnswer`, an aggregate of its own. An `AuthorSearch` records who looked for an author and why, never whom they found. | ADR 0222 |
| ARC-34 | Scheduling serves the public ratings and comments itself, beside the sessions it offers, and asks the Catalog whether their page is public. Which ones are read, and in which order, is defined once for both stacks. | ADR 0223 |
| ARC-35 | One `FeedbackRight` per warned member holds their active warnings and the end of their suspension. Its version settles two removals at once, time alone ends what it holds, and the nightly review erases what has ended. | ADR 0225 |
