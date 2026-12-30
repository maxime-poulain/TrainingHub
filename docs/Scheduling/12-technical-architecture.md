# Scheduling technical architecture

Classic DDD and DDD with CQRS use the same Scheduling model. The entries below
retain the identifiers and decision summaries of the [original register](../functional/scheduling-rules.md#architectural-context).
Each linked ADR records the rationale and any amendments. ARC-03 has no cited record.

Use the [rule index](05-business-rules.md) for business conditions and the
[contracts](11-integration-contracts.md) for exchanges across contexts.
The [decision index](adr/README.md) explains where to record future decisions.

## Shared model and dependency boundaries

| ID | Decision | Record |
|---|---|---|
| ARC-01 | Two stacks, layered and CQRS, share one domain model, and every use case exists in both. | [ADR 0110](../adr/0110-start-each-stack-from-a-host-that-assembles-its-modules.md), [ADR 0111](../adr/0111-let-each-layer-register-what-it-declares.md) |
| ARC-02 | `TrainingHub.Shared.Scheduling.Domain` holds the shared model; a stack's own `*.Domain` project stays empty and only relays it. | [ADR 0110](../adr/0110-start-each-stack-from-a-host-that-assembles-its-modules.md), [ADR 0111](../adr/0111-let-each-layer-register-what-it-declares.md) |
| ARC-03 | The domain is pure: it references the kernel alone. | — |
| ARC-04 | No Scheduling project references the Catalog; a question to the Catalog goes through a port no context owns. | [ADR 0109](../adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md), [ADR 0116](../adr/0116-ask-another-context-through-a-port-no-context-owns.md) |
| ARC-05 | An account is the kernel's `UserId`; a trainer is Scheduling's own `TrainerId`, whose value is the Catalog's. | [ADR 0112](../adr/0112-keep-the-identifier-of-an-account-in-the-kernel.md), [ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md) |
| ARC-06 | The facts crossing contexts and the ports no context owns are declared in `TrainingHub.Shared.Application`. | [ADR 0116](../adr/0116-ask-another-context-through-a-port-no-context-owns.md), [ADR 0119](../adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md), [ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md) |

## Catalog queries and public reads

| ID | Decision | Record |
|---|---|---|
| ARC-07 | `ITrainingOwnerQuery` answers the training's owning trainer, `ITrainingOfferQuery` whether it is on offer, and the session asks the latter through `ITrainingOffer`, a port beside the aggregate. | [ADR 0119](../adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md), [ADR 0120](../adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md) |
| ARC-18 | The price is Scheduling's value object, held by the session; the Catalog holds only a suggested price, read once when a session is created. | [ADR 0124](../adr/0124-price-a-session-not-a-training.md), [ADR 0125](../adr/0125-start-a-session-from-the-price-its-training-suggests.md) |
| ARC-19 | The offered sessions are read anonymously, through one definition both stacks share. | [ADR 0128](../adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md) |
| ARC-27 | An enrollment keeps the title its training carried when the seat was taken: one value set by `Enrollment.Start`, read from the Catalog once by the step both stacks enroll through, and carried by the member's own reads alone. | [ADR 0185](../adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md) |
| ARC-34 | Scheduling serves the public ratings and comments itself, beside the sessions it offers, and asks the Catalog whether their page is public. Which ones are read, and in which order, is defined once for both stacks. | [ADR 0223](../adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md) |

## Planning and persistence

| ID | Decision | Record |
|---|---|---|
| ARC-08 | A change to a session and to its trainer's calendar goes through `TrainingSessionPlanningDomainService`. | [ADR 0117](../adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md) |
| ARC-09 | Scheduling has its own `DbContext`, unit of work and `scheduling` schema, in the shared database. | [ADR 0114](../adr/0114-give-each-bounded-context-a-persistence-of-its-own.md) |
| ARC-10 | The domain is handed the present instant and never reads a clock. | [ADR 0113](../adr/0113-hand-the-domain-the-present-instant-never-a-clock.md) |
| ARC-11 | A repository returns whole aggregates and answers named questions, never arbitrary criteria. | [ADR 0028](../adr/0028-a-specification-names-a-business-rule-or-it-does-not-exist.md) |
| ARC-14 | The consumers, the settlements and the reminders commit through `ISchedulingUnitOfWork`, under optimistic concurrency. | [ADR 0114](../adr/0114-give-each-bounded-context-a-persistence-of-its-own.md), [ADR 0118](../adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md), [ADR 0121](../adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md) |
| ARC-15 | Every use case that targets a session by its identifier finds it through one guard, which answers somebody else's session as not found. | [ADR 0122](../adr/0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md) |

## Domain events and the outbox

| ID | Decision | Record |
|---|---|---|
| ARC-12 | A domain event comes with its first real handler. Scheduling raises twenty-four, about a session, an enrollment, an attendance sheet, a make-up, a room closure or a removed answer. | [ADR 0132](../adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md) |
| ARC-20 | Scheduling stages its facts in an outbox of its own; a fact carries a cause, never a note, and the recipients are read when it is delivered. | [ADR 0132](../adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md) |
| ARC-21 | A canceled session ends its enrollments in the save that cancels it, through a domain event handler. | [ADR 0135](../adr/0135-cancel-the-enrollments-with-their-session.md) |

## Enrollment and settlement

| ID | Decision | Record |
|---|---|---|
| ARC-13 | `EnrollmentSettlementWorker` settles each session once, at the close of its enrollment, in every host; it decides nothing itself. It first gives back the places of the make-up proposals nobody answered in time, and last offers the seats of the sessions that open soon to the members who waited. | [ADR 0121](../adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md), [ADR 0211](../adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md), [ADR 0213](../adr/0213-serve-the-members-who-waited-before-the-next-session-opens.md) |
| ARC-16 | The settlement never cancels for its minimum a session that has already begun. | [ADR 0123](../adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md) |
| ARC-17 | `Enrollment` is an aggregate of its own; the session keeps the count of seats, and only `EnrollmentDomainService` takes or gives one back; a filtered unique index allows one confirmed enrollment per member and session. | [ADR 0127](../adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md) |
| ARC-23 | Only the room has a capacity, and it is judged per occurrence; a participant holds one seat per occurrence. | [ADR 0141](../adr/0141-give-only-the-room-a-capacity.md), [ADR 0142](../adr/0142-let-a-participant-change-seat-for-one-occurrence.md) |

## Attendance and schedule changes

| ID | Decision | Record |
|---|---|---|
| ARC-24 | One `AttendanceSheet` per occurrence, an aggregate of its own; `AttendanceSettlementWorker` presumes an occurrence seven days after it ends and completes a session, in every host. | [ADR 0145](../adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md) |
| ARC-25 | A sheet is opened by its trainer, by a cancellation for each occurrence its session held, or by the settlement, and by nothing else. | [ADR 0149](../adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md) |
| ARC-26 | A sheet keeps its occurrence's schedule, and moves with the occurrence when the occurrence is rescheduled, in the same save. | [ADR 0150](../adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md) |
| ARC-28 | An occurrence says whether it awaits a new date (`TrainingOccurrence.AwaitsNewDate`), and its session says what is still scheduled (`TrainingSession.FirstScheduledStart`, `TrainingSession.LastScheduledEnd`). Every read of activity, of the way in and of a seat fact's start leaves the former slots out through one or the other. That a seat awaits new dates is derived at each read and stored nowhere. | [ADR 0186](../adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md) |
| ARC-29 | A canceled occurrence leaves `TrainingSession.Occurrences` for `TrainingSession.CanceledOccurrences`, so no reader of the schedule has to exclude it. | [ADR 0194](../adr/0194-cancel-one-occurrence-and-go-on-with-the-others.md) |

## Reminder delivery

| ID | Decision | Record |
|---|---|---|
| ARC-22 | `OccurrenceReminderWorker` stages each reminder once, from a ledger, in every host. | [ADR 0140](../adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md) |
| ARC-30 | `PendingDates` stages each follow-up once, from a ledger of its own, on the timer of `OccurrenceReminderWorker`. | [ADR 0197](../adr/0197-follow-up-on-a-postponed-occurrence-until-it-has-a-date.md) |
| ARC-32 | `FeedbackReminders` stages the reminders of a survey once, from a ledger that names nobody, on the timer of `OccurrenceReminderWorker`. | [ADR 0221](../adr/0221-remind-of-a-survey-once-the-day-before-it-closes.md) |

## Feedback and moderation

| ID | Decision | Record |
|---|---|---|
| ARC-31 | One `FeedbackSurvey` per completed session says who may answer and until when. Each answer is a `FeedbackAnswer`, an aggregate of its own that names its author and shows them to nobody. | [ADR 0220](../adr/0220-keep-the-author-of-every-answer-and-never-show-them.md) |
| ARC-33 | Reports are entities of the `FeedbackAnswer`. A removal deletes that answer and leaves a `RemovedAnswer`, an aggregate of its own. An `AuthorSearch` records who looked for an author and why, never whom they found. | [ADR 0222](../adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md) |
| ARC-35 | One `FeedbackRight` per warned member holds their active warnings and the end of their suspension. Its version settles two removals at once, time alone ends what it holds, and the nightly review erases what has ended. | [ADR 0225](../adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md) |
