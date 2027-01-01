# TrainingHub

[![CI](https://github.com/maxime-poulain/TrainingHub/actions/workflows/ci.yml/badge.svg)](https://github.com/maxime-poulain/TrainingHub/actions/workflows/ci.yml)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=maxime-poulain_BLRefactoring&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=maxime-poulain_BLRefactoring)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=maxime-poulain_BLRefactoring&metric=coverage)](https://sonarcloud.io/component_measures?id=maxime-poulain_BLRefactoring&metric=coverage)

A .NET 11 reference implementation that runs **two application styles over one shared domain
model**: a classic layered DDD stack and a CQRS stack. Both expose the same business capabilities
(the Catalog's trainers and trainings, Scheduling's sessions, enrollments and attendance sheets), persist through the
same EF Core models, one per bounded context in one SQL Server database, and react to the same
domain events — so the two styles can be compared on identical ground rather than on two different
problems.

---

## Table of contents

- [What this project is](#what-this-project-is)
- [Strategic design](#strategic-design)
- [Architecture](#architecture)
- [Domain model](#domain-model)
- [How it works](#how-it-works)
- [Persistence](#persistence)
- [Security](#security)
- [API reference](#api-reference)
- [Observability](#observability)
- [Tech stack](#tech-stack)
- [Getting started](#getting-started)
- [Testing](#testing)
- [Continuous integration](#continuous-integration)
- [Repository conventions](#repository-conventions)
- [License](#license)

---

## What this project is

TrainingHub is an open platform, not a training center: anyone can become a trainer and give their
own trainings.

The domain is deliberately small — trainers publish trainings and plan sessions of them, members
enroll in those sessions, trainers attest each occurrence they give — so that the architecture stays the subject. What the repository actually
demonstrates:

- **One domain, two application styles.** Each bounded context's domain model,
  `TrainingHub.Shared.Catalog.Domain` and `TrainingHub.Shared.Scheduling.Domain`, is consumed
  unchanged by an application-service stack (`src/DDD`) and a command/query stack
  (`src/DDDWithCqrs`). Every use case exists in both, which makes the trade-offs of each style
  directly observable.
- **A domain that speaks only in business concepts.** Aggregates accept value objects and typed
  identifiers — never a `string`, a `Guid` or a parameter object shaped like an HTTP request.
  Turning raw input into those concepts is the application layer's job.
- **Invariants that cannot be bypassed.** Constructors are private, collections are exposed
  read-only, and every state transition goes through a behavior method that either succeeds
  entirely or changes nothing.
- **Failure as a value, not an exception.** A railway-oriented `Result` carries accumulated
  business errors from the domain up to the HTTP status code.
- **Domain events dispatched inside the unit of work**, before persistence, so a handler's own
  writes join the same transaction.
- **End-to-end optimistic concurrency**, from a SQL Server `rowversion` up to HTTP `ETag` /
  `If-Match`, so two users cannot silently overwrite each other.

---

## Strategic design

The [strategic design](docs/strategic-design/README.md) explains what each bounded context owns
and how the contexts work together. Start with the
[business glossary](docs/strategic-design/ubiquitous-language.md) to distinguish a training,
a session and an occurrence. Then follow the links to the context map, the event storming
boards and the functional rules.

Six architecture rules keep those
documents answerable to the model — an aggregate nobody placed in a context fails the build, and so
does a term the document and the code spell differently. See
[ADR 0023](docs/adr/0023-document-the-strategic-design-and-hold-it-to-the-model.md); what those
documents *list* is derived from the code as well, by
[ADR 0041](docs/adr/0041-derive-every-named-list-from-the-code.md).

Use the [Catalog directory](docs/Catalog/05-business-rules.md) for all 114 Catalog
entries. The [functional guide](docs/functional/README.md) walks through the platform
and links to the Identity & Access and Scheduling rules. Earlier Catalog links
still resolve through the [original sections](docs/functional/catalog-rules.md#rules).

Each entry keeps its identifier, delivery status and available evidence. The
architecture suite flags missing test and global ADR references on the functional
pages and in guide chapters 05, 11, 12 and 13
([ADR 0134](docs/adr/0134-hold-the-functional-rules-to-the-code.md)).

[Participant retention](docs/functional/participant-retention.md) limits access to grades and
private observations to 12 months and to attendance and operational enrollment history to
24 months. Thirty-one days later, cleanup unlinks each enrollment from its participant and
keeps its seat, agreed price and refunds
([ADR 0184](docs/adr/0184-unlink-a-participant-31-days-after-the-operational-window.md)). After account erasure,
administrative links and trainer rosters stop showing the participant’s disciplinary case.

Both APIs run a nightly review at 02:00 UTC in batches of 50 sheets. Configure
`ParticipantRetention:HourUtc`, `BatchSize` and `HeldSessionIds` in the same section on each host.
Keep `ParticipantRetention:ReportOnly` at its default of `true` until the deployment owner
has reviewed overdue counts, backups and holds, and the treatment of existing records. Setting it
to `false` enables irreversible removal of expired sheet details and linked reminders, and the
unlinking of enrollments 31 days after their window. Holds protect storage only. When a batch fails, its rows are retried one at a time. Only a row that
fails again is skipped: it is logged by step, position and exception type, never its content,
and waits for the next pass.
Each host reports `RetainedEnrollments` as a single count of enrollments past the
operational deadline, including held sessions, and `UndatedEnrollments` for those with no
known end. Among the retained, `UnlinkingDueEnrollments` counts those past the 31 days that
still name their participant outside held sessions, which is what cleanup unlinks in that pass,
and `HeldUnlinkingDueEnrollments` those a hold keeps linked. Unlinked enrollments are in neither,
so the night after a cleanup reports none due. Both modes preserve these enrollments.
Compare successive counts on one host. Adding totals across hosts would double count them.

---

## Architecture

### The dependency rule

Dependencies point inward. The domain knows nothing of persistence, HTTP or the shape of the
messages the API receives; infrastructure depends on the domain and the application layer to
implement their ports.

```mermaid
flowchart TB
    A["API — the hosts and each context's API library: controllers, authentication, HTTP concerns"]
    B["Application — use cases, DTOs, value-object factories"]
    C["Domain — aggregates, value objects, domain events, ports"]
    D["Shared kernel — Entity, Result, Specification, cross-cutting ports"]
    E["Infrastructure — EF Core, Identity, repositories, adapters"]

    A --> B
    B --> C
    C --> D
    E --> B
    E --> C
    E --> D
    A -. composition root only .-> E
```

Each context's domain, `TrainingHub.Shared.Catalog.Domain` and `TrainingHub.Shared.Scheduling.Domain`,
references exactly one project — the shared kernel — and nothing else.

The two API hosts are thin, and each belongs to no bounded context: `TrainingHub.DDD.Host` and
`TrainingHub.DDDWithCqrs.Host` start the process of their stack and assemble its modules. The API
project of a bounded context is a class library holding the controllers, and it publishes one call
— `AddCatalogModule`, `AddSchedulingModule` — through which the host takes the module in without
naming what it is made of
([ADR 0110](docs/adr/0110-start-each-stack-from-a-host-that-assembles-its-modules.md)). That call registers nothing of another layer: each layer
publishes the registration of what it declares, and the module calls them
([ADR 0111](docs/adr/0111-let-each-layer-register-what-it-declares.md)). What the hosts have in common — controller bases, the `TrainingOwner`
policy, CORS, Identity and JWT wiring, the logging pipeline, the HTTP side of optimistic
concurrency — lives in the shared API libraries, so a rule can only be written once. Duplicating it across two
`Program.cs` is how the CQRS host ended up with no CORS policy at all while the layered one had
one, and how it kept relying on an `IHttpContextAccessor` it never registered. Persistence stayed
in the shared infrastructure, which carries no ASP.NET Core framework reference.

**Each shared layer is split by owner, and the line is one the compiler draws.** What
no bounded context owns — the outbox, the interceptors, the mail relay, the object store, the
Identity store, the controller bases, the problem funnel, the probes — lives in
`TrainingHub.Shared.Application`, `TrainingHub.Shared.Infrastructure` and `TrainingHub.Shared.Api`,
beside the kernel. What a context owns stays in its own projects, `TrainingHub.Shared.Catalog.*` and
`TrainingHub.Shared.Scheduling.*`. A file belongs to the first group when it compiles without a type
of any context, so Scheduling loads the outbox without loading the Catalog — and one context never
references another
([ADR 0109](docs/adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md)).

**HTTP is a boundary, not a window.** The contracts the API publishes — `*HttpRequest` and
`*HttpResponse`, under the `Contracts/` folder of the API library that owns them — belong to the API and to nothing else. Commands,
queries and application DTOs stop at that line: no controller names one, and each stack's API
libraries map the shared contracts onto its own vocabulary — the layered one to its application
services, the CQRS one to its commands and queries. Before that, the CQRS controllers bound an `EditTrainingCommand`
straight from the request body and then assigned its route identifier and expected version onto
it, which is why those commands carried `[JsonIgnore]`: a serialization concern lodged inside an
application message. The published API and the internals can now change without each other's
permission, and the two hosts cannot drift on it, since the contract they serve is one object.

**A list leaves as one page, on either host.** `PageRequest` and `PagedResult<T>` are kernel
vocabulary beside `Result`, and both hosts answer every list endpoint with the same envelope and
its metadata. It was not always so: for a while only the CQRS host paged, deliberately — until the
asymmetry falsified two of this repository's own promises, that the stacks are compared on
identical ground and that the client generated from either host fits both. What the parity shows
instead is the honest difference: the layered service asks the repository a named question
(`GetPageByTrainerIdAsync`) and gets a page of whole aggregates to map, while the CQRS handler
projects only the columns its DTO names before the page is fetched. Same contract on the wire,
different bill underneath.

Pages also need an order no two rows can tie on, or `OFFSET`/`FETCH` lets the server put a row on
two pages and another on none. `ToPagedResultAsync` therefore takes an `IOrderedQueryable`, which
only an explicit order produces — `NewestFirst` for an aggregate's list, or an order argued in a
record of its own, as the search index's (ADR 0071), the sessions on offer's (ADR 0128) and a trainer's
own trainings' (ADR 0226) are — so nobody can page without ordering first: the mistake is
unwritable rather than discouraged. The order, the bounds and the envelope are recorded in
[ADR 0001](docs/adr/0001-paginate-on-the-query-side-over-a-total-order.md); the parity, and what
it displaced, in [ADR 0029](docs/adr/0029-answer-a-list-the-same-way-on-both-hosts.md).

The request contracts declare their constraints as **data annotations**, so `[ApiController]`
rejects a malformed body at model binding with a `ValidationProblemDetails` keyed by field name,
before any command or application service sees it. The shape matters as much as the check: a form
on the other end can mark each offending input rather than show one message for the whole
submission, and the annotations reach the OpenAPI document, so generated clients inherit the same
constraints. They mirror the bounds the value objects enforce — the domain stays the judge and
rejects on its own terms anything that reaches it another way. What they deliberately do not
check is the shape of an email address: .NET's `[EmailAddress]` and the domain's validator
disagree, and an API refusing what the domain accepts would be worse than one asking later.

**Every failure leaves in the same shape**, an RFC 7807 `ProblemDetails`, whether it came from a
data annotation, a FluentValidation rule, a business rule or an unhandled exception — with the
domain error codes carried in the `domainErrors` extension, so a client can still branch on
`Training.DuplicateTitle`. The API used to answer four different bodies depending on how far a request got,
one of them a bare JSON string. The handlers live in `Shared.Api`, so the two hosts cannot differ on
them — the layered one had none at all. See
[ADR 0004](docs/adr/0004-publish-every-error-as-rfc-7807-problem-details.md).

### Solution layout

Fifty-four projects: thirty-four under `src/`, twenty under `tests/`. Every one of them targets
**net11.0** ([ADR 0076](docs/adr/0076-target-one-framework-across-the-solution.md), moved there by
[ADR 0098](docs/adr/0098-move-the-solution-to-dotnet-11.md)).

| Project | Responsibility |
|---|---|
| `TrainingHub.Shared` | Shared kernel: `Entity`, `AggregateRoot`, `ValueObject`, `EntityId`, `Result`/`ErrorCollection`, `Specification`, `PageRequest`/`PagedResult`, `UserId` — the identifier every context names an account with ([ADR 0112](docs/adr/0112-keep-the-identifier-of-an-account-in-the-kernel.md)) — and the cross-cutting ports `IUnitOfWork`, `ICurrentUserService`, `IObjectStore` and `IDomainEventDispatcher`, plus the CQS marker interfaces and their dispatchers |
| `TrainingHub.Shared.Catalog.Domain` | The domain model: `Trainer` and `Training` aggregates, `TrainingTransferDomainService`, value objects, domain events, specifications, repository interfaces, and the fact ports `IUniquenessTitleChecker`, `ITrainingCounter`, `ITrainerStanding`, `ITrainerVerification` and `ITrainerPhotoStore` |
| `TrainingHub.Shared.Application` | What no bounded context owns of the application layer: the integration events with their stable-name registry and both ports (publisher and consumer), the account ports, the notification ports, the outbox's operator surface, the consumers of the account's facts, and under `Queries/` the questions one context asks another, each answered by exactly one adapter ([ADR 0116](docs/adr/0116-ask-another-context-through-a-port-no-context-owns.md)) |
| `TrainingHub.Shared.Infrastructure` | What no bounded context owns of the infrastructure: the transactional outbox — publisher, delivery worker, dispatcher —, the interceptors and the domain-event dispatcher, the mapping base and the paged-read extensions (`NewestFirst`, `ToPagedResultAsync`), the mail relay, the object store, the identity store and `AccountVerificationQuery`, which answers whether an account proved its address |
| `TrainingHub.Shared.Api` | The HTTP boundary no bounded context owns: the controller bases — the open one, `AnonymousControllerBase`, among them — the contracts for accounts, errors, pagination and the outbox, the problem funnel, CORS, Identity, JWT wiring, the five authorization policies (`Member`, `Account`, `Trainer`, `VerifiedTrainer`, `Administrator`) and the name of `ActiveTrainer`, token issuance, concurrency helpers, the probes, logging and telemetry |
| `TrainingHub.Shared.Catalog.Application` | Value-object factories, DTOs, the aggregate-to-DTO projections, the search ports, eighteen of the fifty-two domain event handlers, and the Catalog's share of the sixty-nine post-commit consumers — all shared by both stacks |
| `TrainingHub.Shared.Catalog.Infrastructure` | The Catalog's persistence: EF Core `TrainingContext`, mappings, migrations, `UnitOfWork`, repositories, the read ports' adapters, the search index, the portrait store and the development dataset |
| `TrainingHub.Shared.Catalog.Api` | The Catalog's side of the HTTP boundary: the `*HttpRequest` and `*HttpResponse` contracts both hosts publish for it, their mappings to the application layer, `CatalogControllerBase`, the `TrainingOwner` policy and the handler that decides `ActiveTrainer` — a policy named in `Shared.Api`, so Scheduling's writes can carry it ([ADR 0116](docs/adr/0116-ask-another-context-through-a-port-no-context-owns.md)) |
| `TrainingHub.Shared.Scheduling.Domain` | The Scheduling context's domain model, written once for both stacks: the `TrainingSession` aggregate with its occurrences, and the `TrainerCalendar` aggregate that keeps a trainer out of two occurrences at once, and `TrainingSessionPlanningDomainService`, through which every change that concerns both is made ([ADR 0117](docs/adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)); the `Enrollment` aggregate, one member's seat in one session, and `EnrollmentDomainService`, the one way a seat is taken, changed for one occurrence or given back ([ADR 0127](docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)); and the `AttendanceSheet` aggregate, what was recorded of one occurrence, whose outcome is what proves the occurrence was given ([ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)); and the `MakeUp` aggregate, one absence followed up in another session ([ADR 0200](docs/adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)); and the `FeedbackSurvey` aggregate, who may give an opinion of a completed session and until when, with the `FeedbackAnswer` aggregate, what one of them thinks of its trainer and its training ([ADR 0220](docs/adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)), the `RemovedAnswer` aggregate, an answer the administration removed, the `FeedbackRight` aggregate, the warnings that still count against a member and their suspension ([ADR 0225](docs/adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)), and the `AuthorSearch` aggregate, who looked for its author and why ([ADR 0222](docs/adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md)); and the `RoomClosure` aggregate, the rooms nobody can book for a period ([ADR 0205](docs/adr/0205-close-a-room-without-moving-the-classes-already-booked-in-it.md)). It declares the ports its persistence answers — a repository per aggregate and `ISchedulingUnitOfWork` — `IParticipantVerification`, and `ITrainingOffer`, through which a session asks whether its training is on offer ([ADR 0119](docs/adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)), and the twenty-four [domain events](#domain-events) its aggregates raise ([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md), ADR 0136, ADR 0139, ADR 0143, ADR 0145) — and references the kernel alone |
| `TrainingHub.Shared.Scheduling.Infrastructure` | The Scheduling context's persistence, written once for both stacks: EF Core `SchedulingDbContext` in the `scheduling` schema, with Scheduling's own outbox ([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)), mappings, migrations, `SchedulingUnitOfWork`, the repositories, `ParticipantHistoryQuery` for enrolled members and their eligible evaluations, `ParticipantAccountQuery`, which reads the accounts holding a seat in a session for its notices, `EnrollmentAccessQuery`, which reads how the holder of an enrollment gets in ([ADR 0138](docs/adr/0138-give-each-participant-the-way-in-from-their-own-seat.md)), `RemoteRoomQuery`, which reads a session's remote room as it is when a notice is written ([ADR 0139](docs/adr/0139-announce-a-changed-remote-room-to-the-participants-who-join-it.md)), `ParticipantVerification`, `TrainingOffer` — the adapter that passes a session's question to the Catalog ([ADR 0119](docs/adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)) — `OfferedSessions`, the one definition of which sessions are on offer and in which order ([ADR 0128](docs/adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)), `PublishedReviews`, the one definition of which ratings and comments are public and in which order ([ADR 0223](docs/adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md)), the registration of Scheduling's post-commit consumers, `EnrollmentSettlementWorker`, the hosted service each host runs to settle the enrollments that have closed ([ADR 0121](docs/adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)) and to give back the places of the make-up proposals nobody answered ([ADR 0211](docs/adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)), and the reminders: the `OccurrenceReminder` ledger and its table, the adapter that answers which reminders are owed, the read of what a reminder says, and `OccurrenceReminderWorker`, the hosted service each host runs to stage them ([ADR 0140](docs/adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)) and to follow up on the occurrences still without a date, from the `PendingDateFollowUp` ledger ([ADR 0197](docs/adr/0197-follow-up-on-a-postponed-occurrence-until-it-has-a-date.md)), and the attendance sheet: its table, its repository, the questions the settlement asks of the sessions and the enrollments, and `AttendanceSettlementWorker`, the hosted service each host runs to presume the occurrences nobody attested and to complete the sessions whose occurrences all have an outcome ([ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)) ([ADR 0114](docs/adr/0114-give-each-bounded-context-a-persistence-of-its-own.md), [ADR 0115](docs/adr/0115-store-a-value-object-made-of-value-objects-as-a-document.md)) |
| `TrainingHub.Shared.Scheduling.Application` | What both stacks share of Scheduling's application layer: the `TrainingSessionDto`, its delivery, place and remote room, and the `TrainingOccurrenceDto` either stack answers, the `*Request`s the layered services take, `DeliveryConfigurationFactory`, which builds a delivery from the `TrainingLocationParts` and `RemoteAccessParts` both stacks hand it and gathers every refusal, `SessionCancellationFactory`, `StartingPriceFactory`, `AgreedTitleFactory` and `RequestedReschedule`, which build a cancellation, a draft's starting price, the title an enrollment keeps ([ADR 0185](docs/adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)) and a reschedule, `StatedPrerequisitesFactory`, which reads the prerequisites a member confirms ([ADR 0203](docs/adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)), `OwnTrainingSessionChange`, the one guard both stacks change a session through — the caller's own session, at the version they read for an edit of what it says, saved or refused as a conflict — the aggregate-to-DTO projections, the post-commit consumers through which Scheduling answers what the catalog does to a training and to a trainer ([ADR 0118](docs/adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)), `EnrollmentChange`, the enrollment, the withdrawal and the change of seat for one occurrence both stacks run, the projections of an enrollment, a roster and participant history named from the accounts, the consumer that gives back an erased account's seats ([ADR 0127](docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)), the one that deletes its answers to surveys ([ADR 0220](docs/adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)), `EnrollmentSettlement`, the batch that holds the sessions whose enrollment has closed to their minimum ([ADR 0121](docs/adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)), `MakeUpSettlement`, which gives back the places of the make-up proposals nobody answered in time ([ADR 0211](docs/adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)), the `AttendanceSheetDto` with its entries and its outcome, and the `AttendanceMarkRequest` and `OccurrenceNotGivenRequest` the layered service takes, `AttendanceChange`, the opening, the marking, the closing and the declaring of a sheet both stacks run behind the same ownership guard, the projection of a sheet named from the accounts, `AttendanceSettlement`, the batch that presumes the days nobody attested and completes the sessions ([ADR 0149](docs/adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)), and Scheduling's facts: the handlers that stage in its outbox a session canceled or completed, an occurrence rescheduled, canceled or held elsewhere, a changed trainer or remote room, a seat offered, taken, refused, changed or given back, a break asked for, decided or ended, and a make-up ([ADR 0136](docs/adr/0136-tell-the-trainer-and-the-member-of-every-seat-taken-or-given-back.md), [ADR 0139](docs/adr/0139-announce-a-changed-remote-room-to-the-participants-who-join-it.md), [ADR 0143](docs/adr/0143-tell-the-trainer-and-the-participant-of-a-seat-changed-for-one-occurrence.md)), the two that end a canceled session's enrollments and open the sheets of the occurrences it held in its transaction ([ADR 0135](docs/adr/0135-cancel-the-enrollments-with-their-session.md), ADR 0149), the one that writes the audit line of a completed session (ADR 0145), those that reopen, move or close a make-up when its host class, its absence or its enrollment changes ([ADR 0200](docs/adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)), the one that deletes its accommodation requests ([ADR 0202](docs/adr/0202-keep-a-participants-practical-needs-on-their-enrollment-alone.md)), the one that ends a member's waiting priority once they get a seat in the training (ADR 0213), the one that moves a day's sheet with the day when it is rescheduled ([ADR 0150](docs/adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md)), `OccurrenceReminders`, the batch that stages a reminder per confirmed enrollment a day before each occurrence, with its `IOccurrenceReminderLedger` ([ADR 0140](docs/adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)), and the consumers that invite waiting members, thank participants on completion (ADR 0180), announce cancellations, changes of schedule, remote access and seat changes, and send reminders, with the read ports they ask, `IParticipantAccountQuery`, `IFreedColleagueQuery`, `IEnrollmentAccessQuery`, `IRemoteRoomQuery` and `IOccurrenceReminderQuery` ([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)). It references the shared layer of its own name and never the Catalog |
| `TrainingHub.Shared.Scheduling.Api` | Scheduling's side of the HTTP boundary: the `*HttpRequest` and `*HttpResponse` contracts both hosts publish for a training session, an enrollment, participant history and an attendance sheet, and their mappings from the application layer and, for a delivery, to the parts its factory reads |
| `DDD.Scheduling.Domain`, `DDDWithCqrs.Scheduling.Domain` | Routing projects with no source files: each references `TrainingHub.Shared.Scheduling.Domain`, so its stack's Scheduling layers reach the shared model through it |
| `DDD.Scheduling.Application` | The layered stack's Scheduling use cases: `TrainerReplacementApplicationService` manages invitations and teaching duties, postpones one occurrence, holds it elsewhere or cancels it. `TrainerCalendarApplicationService` reads the trainer's private calendar and manages unavailability. `TrainingSessionApplicationService` creates a session, previews repeated dates, plans one or more occurrences in the session and the trainer's calendar at once, through the domain service, describes a session — its delivery, its enrollment period, its minimum of participants, its price — on the version the caller read, publishes and unpublishes it, cancels it for a cause or discards a draft, moves, removes or reschedules an occurrence, each through the domain service with the trainer's calendar, reads a session back, and lists the caller's sessions of one of their trainings; `EnrollmentApplicationService` enrolls the caller, changes the seat they hold for one occurrence, declines one that was moved, withdraws them, and reads their enrollments, and the session's service reads its roster; `OfferedSessionApplicationService` reads the sessions a training is offered in; `AttendanceApplicationService` opens the sheet of one occurrence of the caller's session, records a participant's mark, closes the sheet or declares the occurrence not given, reads the sheet back, evaluates attendees and reads the session averages. `ParticipantHistoryApplicationService` finds enrolled members by name and reads their evaluations across sessions. `FeedbackApplicationService` records, reads and deletes a participant's answer to a completed session's survey, and reads its averages and the caller's right to answer. `ReviewApplicationService` reads what anybody may of the answers about a training or a trainer. `CommentReportApplicationService` reports a comment, keeps it or removes its answer, and records a search for its author. `MakeUpApplicationService` lets a participant ask for, confirm or give up a make-up, and a trainer propose a class or refuse. `RoomClosureApplicationService` closes rooms, opens them again and shows the classes still booked there. `PersonalCalendarApplicationService` reads a member's commitments and exports them |
| `DDD.Scheduling.Api` | The layered stack's HTTP surface for Scheduling, a class library: `TrainingSessionController`, `EnrollmentController`, `OfferedSessionController`, `AttendanceController`, `TrainerCalendarController`, `TrainerReplacementController`, `TrainerReplacementAdministrationController`, `ParticipantHistoryController`, `EnrollmentAdministrationController`, `AttendanceAdministrationController`, `FeedbackController`, `FeedbackAdministrationController`, `ReviewController`, `CommentReportController`, `CommentReportAdministrationController`, `FeedbackRightController`, `MakeUpController`, `MakeUpRequestController`, `RoomClosureController`, `PersonalCalendarController`, their mappings to the application service, and `AddSchedulingModule` |
| `DDD.Scheduling.Infrastructure` | A routing project with no source files, like the Catalog's: the persistence it stands for is `TrainingHub.Shared.Scheduling.Infrastructure` |
| `DDDWithCqrs.Scheduling.Application` | `InviteAfterCloseCommand`, `ProposeTrainerReplacementCommand`, `PostponeOccurrenceCommand`, `ChangeOccurrenceVenueCommand`, `CancelOccurrenceCommand`, `AnswerTrainerReplacementCommand`, `GetReplacementSessionsByScopeQuery`, `CreateUnavailabilityCommand`, `ChangeUnavailabilityCommand`, `RemoveUnavailabilityCommand`, `GetTrainerCalendarByCurrentTrainerQuery`, `CreateTrainingSessionCommand`, `PlanTrainingOccurrenceCommand`, `AddTrainingOccurrencesCommand`, `GetOccurrencePreviewByTrainingSessionIdQuery`, `ChangeTrainingSessionDeliveryCommand`, `ChangeTrainingSessionEnrollmentPeriodCommand`, `ChangeTrainingSessionMinimumParticipantsCommand`, `ChangeTrainingSessionPriceCommand`, `PublishTrainingSessionCommand`, `UnpublishTrainingSessionCommand`, `CancelTrainingSessionCommand`, `DiscardTrainingSessionCommand`, `ChangeTrainingOccurrenceScheduleCommand`, `RemoveTrainingOccurrenceCommand` and `RescheduleTrainingOccurrenceCommand` with their handlers and validators, and `GetTrainingSessionByIdQuery`, `GetTrainingSessionsByTrainingIdQuery` and `GetParticipantsByTrainingSessionIdQuery` with their validators; `RecordReprimandCommand`, `CorrectReprimandCommand`, `RecordExclusionDocumentCommand`, `ExcludeEnrollmentCommand`, `ReinstateEnrollmentCommand`, `EnrollInTrainingSessionCommand`, `ChangeEnrollmentSeatCommand`, `DeclineOccurrenceCommand` and `WithdrawEnrollmentCommand`, with the enrollment queries, and `GetOfferedSessionsByTrainingIdQuery`; `OpenAttendanceSheetCommand`, `RecordAttendanceMarkCommand`, `EvaluateParticipantCommand`, `CloseAttendanceSheetCommand` and `DeclareOccurrenceNotGivenCommand` with their handlers and validators, and the validated queries `GetAttendanceSheetByTrainingOccurrenceIdQuery`, `GetEvaluationsByTrainingSessionIdQuery`, `SearchEnrolledParticipantsQuery`, `GetDisciplineCasesByParticipantIdQuery` and `GetParticipantHistoryByParticipantIdQuery`; `GiveFeedbackCommand` and `DeleteFeedbackCommand` with `GetFeedbackAnswerByEnrollmentIdQuery`, `GetFeedbackByTrainingSessionIdQuery` and `GetSurveyedSessionsQuery`; `GetFeedbackRightByCurrentMemberQuery`; the anonymous `GetReviewsByTrainingIdQuery` and `GetReviewsByTrainerIdQuery`; `ReportCommentCommand`, `DecideCommentReportCommand` and `SearchCommentAuthorCommand` with `GetCommentReportsByStatusQuery`, `GetCommentReportByIdQuery` and `GetFoundAuthorBySearchQuery`; `RequestMakeUpCommand`, `ProposeMakeUpCommand`, `RefuseMakeUpCommand`, `ConfirmMakeUpCommand` and `CancelMakeUpCommand` with `GetMakeUpClassesByMissedOccurrenceQuery` and `GetMakeUpRequestsByCurrentTrainerQuery`; `DeclareRoomClosureCommand` and `LiftRoomClosureCommand` with `GetRoomClosuresQuery` and `GetRoomClosureByIdQuery`; `GetPersonalCalendarByCurrentMemberQuery` and `GetPersonalCalendarExportByCurrentMemberQuery` |
| `DDDWithCqrs.Scheduling.Infrastructure` | **The query handlers**, `GetReplacementSessionsByScopeQueryHandler`, `GetTrainingSessionByIdQueryHandler`, `GetOccurrencePreviewByTrainingSessionIdQueryHandler`, `GetTrainerCalendarByCurrentTrainerQueryHandler`, `GetTrainingSessionsByTrainingIdQueryHandler`, `GetParticipantsByTrainingSessionIdQueryHandler`, `GetWaitingEntryByTrainingSessionIdQueryHandler`, `GetWaitingPriorityByTrainingIdQueryHandler`, `GetEnrollmentByIdQueryHandler`, `GetEnrollmentsByCurrentParticipantQueryHandler`, `GetOfferedSessionsByTrainingIdQueryHandler`, `GetAttendanceSheetByTrainingOccurrenceIdQueryHandler`, `GetEvaluationsByTrainingSessionIdQueryHandler`, `SearchEnrolledParticipantsQueryHandler`, `GetDisciplineCasesByParticipantIdQueryHandler`, `GetParticipantHistoryByParticipantIdQueryHandler`, `GetFeedbackAnswerByEnrollmentIdQueryHandler`, `GetFeedbackByTrainingSessionIdQueryHandler`, `GetSurveyedSessionsQueryHandler`, `GetFeedbackRightByCurrentMemberQueryHandler`, `GetReviewsByTrainingIdQueryHandler`, `GetReviewsByTrainerIdQueryHandler`, `GetCommentReportsByStatusQueryHandler`, `GetCommentReportByIdQueryHandler`, `GetFoundAuthorBySearchQueryHandler`, `GetMakeUpClassesByMissedOccurrenceQueryHandler`, `GetMakeUpRequestsByCurrentTrainerQueryHandler`, `GetPersonalCalendarByCurrentMemberQueryHandler`, `GetPersonalCalendarExportByCurrentMemberQueryHandler`, `GetAccommodationRequestsBySessionQueryHandler`, `GetAbsenceReportsByOccurrenceQueryHandler`, `GetPendingAbsencesByCurrentAdministratorQueryHandler`, `GetPendingReviewsByCurrentAdministratorQueryHandler`, `GetTeachingTimesByDayQueryHandler`, `GetPrerequisitesByTrainingSessionIdQueryHandler`, `GetRoomClosuresQueryHandler`, `GetRoomClosureByIdQueryHandler`, `SearchAttendanceParticipantsQueryHandler` and `GetAttendanceMarksByParticipantIdQueryHandler`, projecting from `SchedulingDbContext`. The dispatchers and pipeline behaviors are the host's one set, registered by the Catalog's module |
| `DDDWithCqrs.Scheduling.Api` | The CQRS stack's HTTP surface for Scheduling, a class library: `TrainingSessionController`, `EnrollmentController`, `OfferedSessionController`, `AttendanceController`, `TrainerCalendarController`, `TrainerReplacementController`, `TrainerReplacementAdministrationController`, `ParticipantHistoryController`, `EnrollmentAdministrationController`, `AttendanceAdministrationController`, `FeedbackController`, `FeedbackAdministrationController`, `ReviewController`, `CommentReportController`, `CommentReportAdministrationController`, `FeedbackRightController`, `MakeUpController`, `MakeUpRequestController`, `RoomClosureController`, `PersonalCalendarController`, their mappings to commands and queries, and `AddSchedulingModule` |
| `DDD.Catalog.Application` | Application services: `TrainerApplicationService`, `TrainingApplicationService`, `CatalogApplicationService`, `OutboxApplicationService` |
| `DDD.Catalog.Api` | The layered stack's HTTP surface for the Catalog, a class library: controllers — the account's, the administrator's and the outbox's among them, which no context owns ([ADR 0110](docs/adr/0110-start-each-stack-from-a-host-that-assembles-its-modules.md)) — their mappings to the application services, and `AddCatalogModule` |
| `DDDWithCqrs.Catalog.Application` | Commands with their handlers, the queries, and the FluentValidation validators of both |
| `DDDWithCqrs.Catalog.Infrastructure` | **Query handlers**, Mediator dispatchers, pipeline behaviors |
| `DDDWithCqrs.Catalog.Api` | The CQRS stack's HTTP surface for the Catalog, a class library: controllers — the account's, the administrator's and the outbox's among them, which no context owns — their mappings to commands and queries, and `AddCatalogModule` |
| `DDD.Host`, `DDDWithCqrs.Host` | The process of each stack and its composition root: `Program.cs`, the settings, the image. Each references the API library of every bounded context of its own stack and takes it in through one call ([ADR 0110](docs/adr/0110-start-each-stack-from-a-host-that-assembles-its-modules.md)) |
| `DDD.Catalog.Domain`, `DDD.Catalog.Infrastructure`, `DDDWithCqrs.Catalog.Domain` | Routing projects with no source files; the domain and infrastructure they stand for live in the `TrainingHub.Shared.*` projects |
| `TrainingHub.GeneratedClients` | NSwag-generated typed HTTP clients, checked in as source |
| `TrainingHub.Translations` | The words: marker types and the `.resx` families beside them — neutral English plus `fr` and `ru`, one satellite assembly per language — and the supported-language list every surface shares. References nothing, so every surface may load it ([ADR 0088](docs/adr/0088-answer-in-the-visitors-language-and-resolve-it-at-the-door.md)) |
| `TrainingHub.Blazor` / `.Client` | Blazor WebAssembly front end built with MudBlazor, and the **backend for frontend** that serves it: cookie authentication, and a YARP proxy that attaches the API's access token server-side |
| `tests/*` | Twenty projects — nineteen test suites and the shared kit they draw from — see [Testing](#testing) |

### Project dependency graph

```mermaid
flowchart LR
    Kernel["TrainingHub.Shared"]
    Domain["Shared.Catalog.Domain"]
    SharedApp["Shared.Application"]
    SharedInfra["Shared.Infrastructure"]
    SharedApi["Shared.Api"]
    CatalogApp["Shared.Catalog.Application"]
    CatalogInfra["Shared.Catalog.Infrastructure"]
    CatalogApi["Shared.Catalog.Api"]

    SchedulingDomain["Shared.Scheduling.Domain"]
    SchedulingApp["Shared.Scheduling.Application"]
    SchedulingInfra["Shared.Scheduling.Infrastructure"]
    SchedulingApi["Shared.Scheduling.Api"]

    DddSchedulingDomain["DDD.Scheduling.Domain"]
    DddSchedulingApp["DDD.Scheduling.Application"]
    DddSchedulingInfra["DDD.Scheduling.Infrastructure"]
    DddSchedulingApi["DDD.Scheduling.Api"]

    DddHost["DDD.Host"]
    CqrsHost["DDDWithCqrs.Host"]

    DddDomain["DDD.Catalog.Domain"]
    DddApp["DDD.Catalog.Application"]
    DddInfra["DDD.Catalog.Infrastructure"]
    DddApi["DDD.Catalog.Api"]

    CqrsSchedulingDomain["DDDWithCqrs.Scheduling.Domain"]
    CqrsSchedulingApp["DDDWithCqrs.Scheduling.Application"]
    CqrsSchedulingInfra["DDDWithCqrs.Scheduling.Infrastructure"]
    CqrsSchedulingApi["DDDWithCqrs.Scheduling.Api"]

    CqrsDomain["DDDWithCqrs.Catalog.Domain"]
    CqrsApp["DDDWithCqrs.Catalog.Application"]
    CqrsInfra["DDDWithCqrs.Catalog.Infrastructure"]
    CqrsApi["DDDWithCqrs.Catalog.Api"]

    Clients["GeneratedClients"]
    Translations["Translations"]
    BlazorClient["Blazor.Client"]
    BlazorHost["Blazor"]

    SharedApp --> Kernel
    SharedInfra --> SharedApp
    SharedInfra --> Translations
    SharedApi --> SharedApp
    SharedApi --> SharedInfra
    SharedApi --> Translations

    Domain --> Kernel
    CatalogApp --> Domain
    CatalogApp --> SharedApp
    CatalogInfra --> Domain
    CatalogInfra --> CatalogApp
    CatalogInfra --> SharedInfra
    CatalogApi --> CatalogApp
    CatalogApi --> SharedApi

    SchedulingDomain --> Kernel
    SchedulingApp --> SchedulingDomain
    SchedulingApp --> SharedApp
    SchedulingInfra --> SchedulingDomain
    SchedulingInfra --> SchedulingApp
    SchedulingInfra --> SharedInfra
    SchedulingApi --> SchedulingApp
    SchedulingApi --> SharedApi

    DddSchedulingDomain --> SchedulingDomain
    DddSchedulingApp --> SchedulingApp
    DddSchedulingApp --> DddSchedulingDomain
    DddSchedulingInfra --> SchedulingInfra
    DddSchedulingInfra --> DddSchedulingApp
    DddSchedulingInfra --> DddSchedulingDomain
    DddSchedulingApi --> SchedulingApi
    DddSchedulingApi --> DddSchedulingApp
    DddSchedulingApi --> DddSchedulingInfra

    DddDomain --> Kernel
    DddApp --> CatalogApp
    DddApp --> DddDomain
    DddInfra --> CatalogInfra
    DddInfra --> DddApp
    DddApi --> DddInfra
    DddApi --> CatalogApi

    CqrsSchedulingDomain --> SchedulingDomain
    CqrsSchedulingApp --> SchedulingApp
    CqrsSchedulingApp --> CqrsSchedulingDomain
    CqrsSchedulingInfra --> SchedulingInfra
    CqrsSchedulingInfra --> CqrsSchedulingApp
    CqrsSchedulingInfra --> CqrsSchedulingDomain
    CqrsSchedulingApi --> SchedulingApi
    CqrsSchedulingApi --> CqrsSchedulingApp
    CqrsSchedulingApi --> CqrsSchedulingInfra

    CqrsDomain --> Kernel
    CqrsApp --> CatalogApp
    CqrsApp --> CqrsDomain
    CqrsInfra --> CatalogInfra
    CqrsInfra --> Kernel
    CqrsInfra --> CqrsApp
    CqrsApi --> CqrsInfra
    CqrsApi --> CatalogApi

    DddHost --> DddApi
    DddHost --> DddSchedulingApi
    CqrsHost --> CqrsApi
    CqrsHost --> CqrsSchedulingApi

    BlazorClient --> Clients
    BlazorClient --> Translations
    BlazorHost --> BlazorClient
```

The Blazor pair and the generated client form their own branch, reached by no backend project;
the backend graph is rooted at the shared kernel. The translations are the one assembly both
branches reach — the browser for its labels, the shared API layer for the supported-language
list, the shared infrastructure for the words its email presenter composes
([ADR 0090](docs/adr/0090-prove-the-address-before-the-catalog-grows.md)) — and they reference
nothing at all ([ADR 0088](docs/adr/0088-answer-in-the-visitors-language-and-resolve-it-at-the-door.md)).

---

## Domain model

### Trainer

```csharp
public static Trainer Create(TrainerId id, UserId userId, Name name, Email contactEmail, Bio? bio);
public Result Edit(Name name, Email contactEmail, Bio? bio);
public Result AttachPhoto(TrainerPhoto photo);
public Result RemovePhoto();
public Result MarkForDeletion();
public Result Suspend(SuspensionReason reason);
public Result Reinstate();
```

`Create` returns a `Trainer`, **not** a `Result<Trainer>`: every argument is an already-valid
value object and the aggregate carries no cross-field rule, so assembling valid parts cannot
produce an invalid whole. Nothing refuses `Edit` today for the same reason — a half-edited trainer
is impossible by construction rather than by discipline — and it answers a `Result` all the same,
as every behavior that changes an aggregate does. A factory is not a behavior: an aggregate that
does not exist yet has no caller that could go on saving it. A behavior does have callers, in both
stacks, and the build does not catch a dropped answer: one that answered nothing would see the first
rule it gained ignored by every one of them, while one that answers a `Result` from the start has
callers that already match on a refusal
([ADR 0130](docs/adr/0130-answer-every-change-to-an-aggregate-with-a-result.md)).

The profile is edited as a whole, from a single form carrying every field, so there is one entry
point rather than one mutator per attribute. Events are computed **before** mutation and raised
**only for attributes that actually changed**, using the value objects' structural equality. A
`null` bio clears it.

`ContactEmail` is the address a trainer publishes — deliberately distinct from the credential of
their Identity account, which the aggregate only ever references through `UserId`. Two trainers
of the same organization may share one, so no uniqueness rule applies to it.

`Photo` holds an identity, a media type, a size and the instant its metadata was stripped — never a
bucket, a key or a URL. The aggregate
says *which* photo a trainer has; where the bytes live is the infrastructure's business, which is
why moving them to a different store touches no file in the domain. `TrainerPhoto.Create` mints a
fresh identity every time, and that is load-bearing rather than incidental: a replacement therefore
writes to a key nothing names yet, so the row can be committed before anything is deleted. Neither
`AttachPhoto` nor `RemovePhoto` hands the displaced photo back — an aggregate answers whether a
change was allowed and is not a way of reading through it — so a caller that has cleanup to do
reads `Photo` before the call. See ADR 0021.

### Training

```csharp
public static Task<Result<Training>> CreateAsync(
    TrainingId trainingId, TrainerId trainerId,
    TrainingTitle title, TrainingDescription? description,
    TrainingPrerequisites? prerequisites, AcquiredSkills? acquiredSkills,
    IReadOnlyCollection<Topic> topics, IndicativePrice? indicativePrice, DateTimeOffset now,
    IUniquenessTitleChecker titleChecker, ITrainingCounter trainingCounter,
    ITrainerStanding trainerStanding, ITrainerVerification trainerVerification,
    CancellationToken cancellationToken = default);

public static Task<Result<Training>> CreateDraftAsync(/* the same, without the instant and the counter */);

public Task<Result> EditAsync(/* the content alone, with the title checker as its only port */);
public Task<Result> PublishAsync(
    DateTimeOffset now, ITrainerStanding trainerStanding, ITrainingCounter trainingCounter,
    CancellationToken cancellationToken = default);
public Result Unpublish();
public Result Withhold(WithholdingReason reason);
public Result Release();
public Result MarkForDeletion();
public Result EraseWithItsTrainer();
```

Here the result **is** a `Result`, for the rules the aggregate cannot settle on its own — each
one a fact in rows it cannot see, brought to the factory through a port named after its question
(ADR 0030). A title must be unique among the trainings of the same trainer, asked through
`IUniquenessTitleChecker`. Published and withheld trainings count toward the trainer's quota
of ten (`Training.MaximumPerTrainer`). Drafts do not count. Every publication, that of a training
created published included, asks `ITrainingCounter` for the count and returns `Training.CatalogFull`
at or above the quota. Creating a draft and editing leave the count unchanged and skip this check.

A draft needs a title alone. A published training also has a description, prerequisites, acquired
skills and at least one topic: `CreateAsync`, `PublishAsync` and an edit of a published training answer
one `Training.Incomplete` for each part that is missing
([ADR 0226](docs/adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)). The first publication is
dated on `FirstPublishedOn` and never moves, which is what the catalog's newest trainings are sorted by.

Creation and publication also check `ITrainerStanding` and return `Training.TrainerSuspended`
for a suspended owner (ADR 0053). Creation, of a draft too, checks `ITrainerVerification` and returns
`Training.TrainerUnverified` if the owner has yet to verify their account email
([ADR 0090](docs/adr/0090-prove-the-address-before-the-catalog-grows.md)). Creation and
edition share a private `ApplyEditionAsync` that checks the title rule first and **mutates
nothing when it fails** — so a rejected edition never leaves the aggregate half-changed. The
uniqueness lookup only runs when the title actually changed. Topics are de-duplicated and fully
replaced on each edition.

When two requests compete for the last place, both hosts lock the receiving trainer's
key before counting. The next writer sees the committed count and the domain can refuse
the eleventh training, even if the two titles differ. A transfer checks the recipient's
quota and answers `Training.RecipientCatalogFull` when it is full
([ADR 0163](docs/adr/0163-serialize-catalog-growth-per-trainer.md)).

Neither creation nor edition raises its event from that shared path: each public entry point
raises the event matching its own intent, and only on success.

A trainer who edits a training can publish it or take it back to a draft with the same save.
`TrainingEdition` in the shared application layer holds the order for both stacks: a training leaves the
catalog before its content is judged, enters it after, and a refusal at any step saves nothing.

`IsOwnedBy` is the one question the aggregate answers, and the exception that proves the
no-reading-through-aggregates rule rather than eroding it: it wears
`TrainingOwnedBySpecification` — a named domain rule, not a state read — and the rule that bans
data-returning methods pins it by name, so the next question has to arrive with a record of its
own. See ADR 0028.

Both aggregates carry a lifecycle
([ADR 0050](docs/adr/0050-retire-a-training-rather-than-delete-it.md)). A training is a `Draft`,
`Published` or — by the administration's hand, with the reason written beside the state —
`Withheld` ([ADR 0052](docs/adr/0052-make-an-administrative-removal-a-state-of-its-own.md)); a
trainer is `Active` or `Suspended`; and public visibility is composed from trainer and training
rather than stored — so suspending a trainer writes one column and touches none of their
trainings, which is what makes the sanction liftable. Every move announces itself, which is what
separates this from a soft delete wearing an enum; a rule holds that part. The owner's pair runs
in both directions, while `Withheld` is one-way for its owner — only the administration releases
what it withheld, and what it releases is a draft. Deleting survives and changes role: taking a
training back to a draft is the everyday act, and
`DELETE` answers the training created by mistake and a trainer's right to have their data removed.
The list of a trainer's own trainings offers it only for a draft, behind a
dialog that says the deletion is final and what becomes of the training's sessions
([ADR 0144](docs/adr/0144-offer-the-deletion-of-a-training-only-once-it-is-withdrawn.md)).

### Training session, trainer calendar, enrollment and attendance sheet

```csharp
public static TrainingSession CreateDraft(
    TrainingSessionId id, TrainingId trainingId, TrainerId trainerId, Price? suggestedPrice);
public Result ChangeDelivery(DeliveryConfiguration delivery);
public Result ChangeEnrollmentPeriod(EnrollmentPeriod enrollmentPeriod, DateTimeOffset now);
public Result ChangeMinimumParticipants(MinimumParticipants minimumParticipants);
public Result ChangePrice(Price price);
public Task<Result> PublishAsync(
    ITrainingOffer trainingOffer, DateTimeOffset now, CancellationToken cancellationToken = default);
public Result Unpublish(DateTimeOffset now);
public Result InviteAfterClose(UserId? member, DeliveryChoice choice, DateTimeOffset now);
public Result Complete(IReadOnlyCollection<TrainingOccurrenceId> occurrencesWithAnOutcome);

public static TrainerCalendar OpenFor(TrainerId trainerId);
```

Those are the behaviors a session answers alone. Changes across aggregates are
made through one of the two domain services:

```csharp
// TrainingSessionPlanningDomainService: a session and its trainer's calendar, together.
public static Result PlanOccurrence(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar,
    TrainingOccurrenceId occurrenceId, OccurrenceSchedule schedule, DateTimeOffset now);
public static Result ChangeOccurrenceSchedule(/* the same */);
public static Result RemoveOccurrence(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar,
    TrainingOccurrenceId occurrenceId, DateTimeOffset now);
public static Result RescheduleOccurrence(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar,
    TrainingOccurrenceId occurrenceId, OccurrenceSchedule newSchedule, RescheduleReason reason,
    UserId rescheduledBy, DateTimeOffset now, RescheduleNote? note = null);
public static Result Cancel(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar, SessionCancellation cancellation);
public static Result Discard(TrainingSession trainingSession, TrainerCalendar trainerCalendar);
public static Result WithdrawTraining(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar,
    TrainingWithdrawal withdrawal, DateTimeOffset now);
public static Result WithdrawTrainer(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar,
    TrainerWithdrawal withdrawal, DateTimeOffset now);
public static Result SettleEnrollment(
    TrainingSession trainingSession, TrainerCalendar trainerCalendar, DateTimeOffset now);

// EnrollmentDomainService: a session's seats and the enrollment that holds one, together.
public static Task<Result<Enrollment>> EnrollAsync(
    TrainingSession trainingSession, EnrollmentId enrollmentId, UserId participant,
    TrainerId? participantAsTrainer, DeliveryChoice seat, IParticipantVerification verification,
    IEnrollmentRepository enrollments, DateTimeOffset now, CancellationToken cancellationToken = default,
    WaitingEntryId? offerId = null, AgreedTitle? agreedTitle = null,
    IReadOnlyList<OccurrenceSchedule>? commitments = null,
    (TrainingSession Session, Enrollment Enrollment)? transferFrom = null,
    StatedPrerequisites? prerequisites = null, PrerequisitesReference? confirmedPrerequisites = null);
public static Result ChangeSeat(
    TrainingSession trainingSession, Enrollment enrollment,
    TrainingOccurrenceId trainingOccurrenceId, DeliveryChoice seat, DateTimeOffset now);
public static Result Withdraw(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now);
public static Result WithdrawTheErasedAccount(
    TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now);
public static Result CancelWithItsSession(TrainingSession trainingSession, Enrollment enrollment);
```

Scheduling's model is written once for both stacks, in `TrainingHub.Shared.Scheduling.Domain`, and
names a trainer and a training with a `TrainerId` and a `TrainingId` of its own whose values are the
Catalog's ([ADR 0120](docs/adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)). A
`TrainingSession` is one planned delivery of a training: its occurrences (`TrainingOccurrence`, an
entity that changes through its root), how it is delivered, when it can be enrolled in, the fewest
participants it needs, its price and the count of its seats, for the session and on each
occurrence. It is born a `Draft`, is `Published` for enrollment, and ends `Canceled`, or `Completed` once every occurrence has an outcome — or
`Discarded`, while still a draft. The first seat taken freezes its schedule, its delivery mode and
its place, its enrollment period, its minimum and its price; the room's capacity may still rise and
the remote room's address may still change, and an occurrence then moves only by a reschedule, which
keeps a trace. A `TrainerCalendar`, one per trainer, is the one place that refuses a trainer two
occurrences at once, since a session cannot see the others of its trainer. Planning, moving,
removing or rescheduling an occurrence, canceling or discarding a session, answering the withdrawal
of its training or of its trainer, settling enrollment against its minimum, changing delivery
and publishing are internal to
both aggregates and reached only through `TrainingSessionPlanningDomainService`
([ADR 0117](docs/adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)).

A trainer creates a session and plans its occurrences. Two occurrences on the same day
have separate attendance sheets. `EnrollmentPeriod.HasOpenedAt` checks the opening time.
The first enrollment sets `TrainingSession.HasEverHadAnEnrollment` and freezes the
terms, even if everyone later withdraws. `TrainingSession.HasBegun` checks the first
start, which a later reschedule preserves.

[ADR 0174](docs/adr/0174-clarify-the-language-of-scheduling.md) keeps existing contracts
stable. The HTTP field `enrollmentHasBegun` and SQL column `EnrollmentHasBegun` still
represent the first enrollment. The two HTTP controllers and generated client expose
`DeclareDayNotGivenAsync`. The application uses `DeclareOccurrenceNotGivenAsync` in
classic DDD and `DeclareOccurrenceNotGivenCommand` in CQRS.

In Planning, trainers can add one occurrence or [repeat it](docs/Scheduling/business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences).
For example, enter Thursday, 21:00 to 00:00 in Brussels, choose weekly repetition and
enter three. The first Thursday counts. A Thursday that falls on a Belgian statutory
holiday is skipped. Planning requests the dates from Scheduling, so preview and save
share one holiday calendar. The trainer can correct conflicts before saving the whole
selection. Each occurrence keeps its own identity and can be rescheduled independently.

In [My calendar](docs/Scheduling/business-rules/availability-travel-and-calendars.md#travel-and-unavailability)
(`/calendar`), trainers can block time and see which occurrences they need to
move. No reason or certificate is recorded. Between different physical addresses
the calendar requires 60 free minutes. Teaching remotely occupies time during
which the trainer cannot travel.

In My enrollments, a participant can change groups before teaching starts while both
sessions are open at the same price (ENR-62). They review the dates and delivery before
confirming. Scheduling withdraws the old enrollment and starts the new one in a single
commit. The two records share an `EnrollmentTransferId` until either is unlinked. The change refunds
nothing, and one made less than seven days before the first class loses the refund of a later
withdrawal. The dialog says so before they confirm (FIN-28).

A participant who must miss several classes can ask for a break there and keep their seat (ENR-67).
They choose the first class missed and the one they come back for, and read every date before
sending. The session's trainer answers from the Participants tab. Once approved, the classes
missed read "On break" on their enrollments and calendar, and the attendance sheet names them apart
([ADR 0199](docs/adr/0199-keep-the-seat-of-a-participant-on-break.md)).

An `Enrollment` is one member's seat in one session, the member named by the kernel's `UserId`. It
starts `Confirmed`. It can end as `Withdrawn` before teaching, `Left` on voluntary departure during teaching, `Refused`, `Excluded` or
`Canceled` with its session
([ADR 0135](docs/adr/0135-cancel-the-enrollments-with-their-session.md)). Its own behaviors are
internal: it is born, changed and ended only through `EnrollmentDomainService`, which takes, moves
or gives back the session's seat in the same change, so the session's version settles two members
racing for the last seat
([ADR 0127](docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)). The session's three
seat behaviors, `ReserveSeat`, `ReleaseSeat` and `MoveSeat`, are public for that service alone, and a
rule refuses any other caller. An enrollment that ends with its canceled session keeps its seat
counted, as a record. A participant may change the seat
they hold for one occurrence, between the room and the remote room, until forty-eight hours before it
starts: the enrollment keeps every change as an `OccurrenceSeatChange`, each occurrence counts its
own seats, and the room's capacity is judged per occurrence
([ADR 0142](docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)). A rule that depends on the time
takes the present instant ([ADR 0113](docs/adr/0113-hand-the-domain-the-present-instant-never-a-clock.md)), every
behavior answers a `Result` (ADR 0130). Their domain events are listed under [Domain events](#domain-events), and Scheduling publishes their facts from its own outbox.
On completion, the attendance worker records the transition. A consumer thanks confirmed
participants by email without certifying attendance ([ADR 0180](docs/adr/0180-thank-participants-when-a-session-completes.md)). A cancellation carries its cause and a reschedule its reason,
never the note a trainer wrote
([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)).

When a session ends by cancellation or completion, My enrollments shows the refund
due for undelivered teaching. Scheduling uses the agreed price including VAT and
weights each occurrence by duration. It rounds the final amount up to the cent.
A free session is identified as such and nothing is ever owed for it. For any other, missing
evidence leaves the amount pending.
After an interruption, the trainer enters minutes taught on the attendance sheet,
excluding breaks. In Administration, find the occurrence by its Brussels date to
correct declared minutes or a disputed seven-day presumption. The correction
requires a confidential reason. It preserves the original verdict and all marks.
The cancellation email includes any established amount. No funds move
([ADR 0182](docs/adr/0182-prorate-refunds-by-undelivered-teaching-time.md)).

Before the first occurrence starts, the active trainer can refuse an enrollment from the roster.
The refusal frees the seat, preserves the freeze and bars a new enrollment in that session.
The participant sees the full refund due, or that the session was free, and a contact link in
My enrollments and receives one email. Only the trainer sees the confirmation in Blazor. The
motive and any explanation expire after 12 months. Payments remain outside this workflow (ENR-35–37, FIN-23).

Withdrawal earns a full refund at least seven days before the first dated class or while all
dates are pending. A transfer after the previous session’s refund deadline forfeits this right
through later transfers (FIN-28). Participants read the amount and the deadline before they confirm, and a refund no
longer due keeps their seat until they decide again. What is owed is settled when they withdraw, so
classes moved or canceled later change nothing. No funds move (FIN-26–29,
[ADR 0227](docs/adr/0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md)).

A participant marked absent can make up that class in another session of the same training, if they
reported the absence before it began ([ADR 0207](docs/adr/0207-make-up-a-class-only-when-the-absence-was-reported.md)). They
ask, the trainer of the host session proposes one of its classes, and they confirm it within
three days. The proposal holds their place meanwhile, never past the start of the class, and a missed
class gives three proposals at most
([ADR 0211](docs/adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md), ENR-100 to ENR-104).
They come as a guest, free of charge, and hold a place on that date alone: the
`MakeUp` aggregate follows the request, and the host occurrence counts the place among its own, so
the room never seats more than it holds, and guests never put the minimum of a room alone out of
reach before enrollment is settled. The absence stays, and the participation summary says it was
made up ([ADR 0200](docs/adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md), ENR-74 to ENR-84).
Participants ask, confirm and follow on their enrollment, at `/account/enrollments/{enrollmentId}`. Trainers answer
at `/make-ups`.

The session trainer grades each present or late participant from the Evaluations tab.
Each occurrence has its own deadline, seven days after its end. Scores below 6 require a
comment. A score below 3 or a conduct concern makes an entry negative. Missing scores never
enter the session average, and zero counts. See [EVA-01 to EVA-05](docs/Scheduling/business-rules/evaluations-and-retention.md#eligibility-and-scores).

Trainers can open [participant history](docs/adr/0171-read-participant-history-across-trainers.md)
at `/participants`. Enter the exact first and last name, then select a member. A withdrawn
or canceled enrollment still qualifies until its 24-month deadline. Evaluations expire
after 12 months, so a member can appear in the results with an empty history.
The link `/participants/{participantId}/history` checks the same eligibility on each visit. Each entry shows the author, training, date, grade and any evaluation comment
or conduct motives. A provisional grade can still change. Attendance, private observations
and contact details stay out of this view. A refusal shows its motive and the explanation for Other.
History interleaves refusals and neutral exclusion entries by decision time with evaluations by occurrence start.
Each reason disappears 12 calendar months after the refusal, even during a retention hold.

On the participant roster, record a justified reprimand or confirm an eligible exclusion.
A confirmed replacement has the same authority during the assignment. The roster route
`/sessions/{trainingSessionId}/participants` checks the assignment on each read.
The separate replacement workflow (#256) supplies the confirmed teacher on each occurrence.
Administration can also act through **Participant exclusions** and alone can correct a mistake.

Explain the decision privately, hand over the document and record the meeting and response.
The participant can sign on paper or electronically through the 31st calendar day after
handover in Brussels. A refusal can be followed by a signature. Staff record the evidence.
The right to a prorated amount is distinct from authorization to pay it. TrainingHub moves
no funds. See [ADR 0181](docs/adr/0181-separate-exclusion-and-correction-authority.md)
and [ENR-44 through ENR-48](docs/Scheduling/business-rules/refusals-discipline-and-exclusions.md#authority-and-grounds-for-exclusion).

A new enrollment can trigger a separate, private alert to its trainer. An effective exclusion, a refusal, a grade
below 3/10 or an evaluation with a conduct motive counts once from another session.
Only entries already negative at enrollment and still eligible at delivery count, for
up to 12 calendar months. The email gives the participant’s name, count and history link.
The trainer decides what to do. The alert never changes admission (ENR-39).

Each occurrence has its own `AttendanceSheet` aggregate. Two occurrences on the same
date have separate sheets. An administrator correcting a mark loads only the affected
sheet ([ADR 0169](docs/adr/0169-correct-recorded-attendance-from-administration.md),
[ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)).
Each `AttendanceEntry` records the enrollment, its seat for this occurrence and an
`AttendanceMark`. Marks start as `NotRecorded` and can be `Present`, `Late` or `Absent`.

The `OccurrenceOutcome` records delivery independently of individual marks. After the
scheduled end the trainer can confirm delivery (`Given`) or record `NotGiven` with a
`NotGivenCause` (`TrainerUnavailable`, `VenueUnavailable` or `Other`) and an optional
confidential note. Seven days after the occurrence ends, a worker records `PresumedGiven`
if the outcome is missing and either the sheet exists or the session is published.
Cancellation during the occurrence records `Interrupted`, preserving existing marks.
A sitting moved after it began keeps its first start for withdrawal and seat changes. A participant
reads that instant as `interruptedStart` beside the replacement schedule
([ADR 0162](docs/adr/0162-remember-a-sitting-that-began-before-a-move-or-cancellation.md)).
Attendance opens at the current scheduled start. The trainer’s first action, cancellation
after the first start, or the settlement worker can open the sheet
([ADR 0149](docs/adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)).
After cancellation, the trainer can reopen an existing sheet. Missing sheets from earlier
cancellations stay missing. A started occurrence without an outcome leaves the refund amount
undetermined, unless the session is free (FIN-02, ATT-17, FIN-11).
Rescheduling an occurrence moves its sheet and preserves the marks
([ADR 0150](docs/adr/0150-keep-an-attendance-sheet-on-its-day-when-the-day-moves.md)).
Only the worker completes a published session once all its occurrences have outcomes. The same save opens a
`FeedbackSurvey`, which participants who attended can answer for 14 days. Each `FeedbackAnswer` rates the trainer
and the training from 1 to 5 stars, with a comment on each if its author wishes, and counts as soon as it is written.
The platform keeps the author and shows them to nobody ([ADR 0220](docs/adr/0220-keep-the-author-of-every-answer-and-never-show-them.md),
[ENR-95 to ENR-114](docs/Scheduling/business-rules/surveys-and-responses.md)).
Anybody can report an insulting or discriminatory comment. The administration keeps it or removes the whole answer, which
then leaves a `RemovedAnswer` and warns its author. A `FeedbackRight` keeps the warnings that still count against a member,
90 days each, and the third active one suspends their stars and comments for 90 days
([ADR 0225](docs/adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)). An administrator
who looks for that author leaves an `AuthorSearch` with their reason
([ADR 0222](docs/adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md),
[ENR-115 to ENR-123](docs/Scheduling/business-rules/public-reviews-and-moderation.md#reporting-a-comment)).
Anybody reads the average, with a range in place of the number of ratings, and the comments without a name or a date,
on the public pages of the training and of the trainer
([ADR 0223](docs/adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md),
[ENR-125 to ENR-128](docs/Scheduling/business-rules/public-reviews-and-moderation.md#public-ratings-and-comments)).
Canceled and completed sessions are final. A discarded draft also ends its lifecycle
and is removed in the same transaction. The trainer opens each started occurrence's attendance sheet from Planning. The page
shows the seat for that occurrence and saves a mark immediately. Closing warns about missing
marks without treating them as absences. An occurrence declared not given needs a reason and may
include a private note. The recorded outcome is final. No notice or refund is triggered
by this screen. Each entry keeps its corrections and private observations in the existing
JSON document. The trainer can add an observation without a grade, including for an absence.
A correction to absent excludes the grade from all calculations while preserving revisions.
The trainer has until seven days after the scheduled end, even after completion. An occurrence
interrupted or declared not given freezes immediately
([ADR 0168](docs/adr/0168-keep-attendance-corrections-for-each-occurrence.md)).
See [the attendance rules](docs/Scheduling/business-rules/attendance-and-completion.md).

```csharp
public static Result<AttendanceSheet> Open(
    TrainingSession session, TrainingOccurrenceId trainingOccurrenceId,
    IReadOnlyCollection<Enrollment> enrollments, DateTimeOffset now);
public static Result<AttendanceSheet> OpenToPresume(
    TrainingSession session, TrainingOccurrenceId trainingOccurrenceId,
    IReadOnlyCollection<Enrollment> enrollments, DateTimeOffset now);
public Result RecordMark(EnrollmentId enrollmentId, AttendanceMark mark, UserId author, DateTimeOffset now);
public Result RecordObservation(EnrollmentId enrollmentId, string text, DateTimeOffset now);
public Result Close(DateTimeOffset now);
public Result DeclareNotGiven(NotGivenCause cause, CancellationNote? note, DateTimeOffset now);
public Result PresumeGiven(DateTimeOffset now);
public Result Reschedule(OccurrenceSchedule schedule);
```

### Value objects

Every value object has a private constructor and a static `Create` returning `Result<T>`, so an
invalid instance cannot exist. The closed enumerations are the exception the rule states as a
shape: their only instances are their own static fields, so there is no factory because there is
nothing to refuse.

| Value object | Rule | Error code |
|---|---|---|
| `Name` | Firstname and lastname 2–50 characters once trimmed; **both errors accumulate** | `InvalidFirstname`, `InvalidLastname` |
| `Email` | Non-empty, valid format via `EmailValidation` | `InvalidEmail` |
| `Bio` | Non-empty, at most 500 characters once trimmed | `BioEmpty`, `BioExceeds500Characters` |
| `TrainingTitle` | Non-empty, 5–100 characters once trimmed | `InvalidTitle` |
| `TrainingDescription` | Non-empty, at most 500 characters; none on a draft that has yet to say it | `InvalidDescription` |
| `TrainingPrerequisites` | Non-empty, at most 500 characters; none on a draft that has yet to say them | `InvalidPrerequisites` |
| `AcquiredSkills` | Non-empty, at most 500 characters; none on a draft that has yet to say them | `InvalidAcquiredSkills` |
| `Topic` | Closed set of sixteen values, resolved by name | `InvalidTopic` |
| `TrainingStatus` | Closed set of three: `Draft`, `Published`, `Withheld` | — |
| `TrainerStatus` | Closed set of two: `Active`, `Suspended` | — |
| `TrainerPhoto` | Non-empty, at most 5 MiB, PNG/JPEG/WebP — and the bytes must be what the content type declares | `PhotoEmpty`, `PhotoTooLarge`, `PhotoFormatNotSupported`, `PhotoContentMismatch` |
| `IndicativePrice` | An amount excluding VAT from 0 to 100,000 euros, to the cent, with a Belgian VAT rate of 0, 6, 12 or 21; **both errors accumulate** | `InvalidIndicativePrice`, `UnknownVatRate` |
| `SuspensionReason` | Non-empty, at most 500 characters once trimmed | `SuspensionReasonEmpty`, `SuspensionReasonTooLong` |
| `WithholdingReason` | Non-empty, at most 500 characters once trimmed | `WithholdingReasonEmpty`, `WithholdingReasonTooLong` |

Scheduling's value objects — `Price`, `EnrollmentPeriod`, `DeliveryConfiguration` and the rest of what
describes a session, and the sheet's `AttendanceEntry`, `AttendanceMark`, `OccurrenceOutcome` and
`NotGivenCause` — follow the same rule beside their aggregates; their codes are in the error-code
table below. A closed set a client names refuses an unknown name through a factory of its own
answering `Result<T>`, such as `AttendanceMark.Take`, `NotGivenCause.Choose`,
`CancellationCause.ChosenByTheTrainer`, `DeliveryChoice.Create` or `RescheduleReason.Create`, and
what a store holds is rebuilt through `Create` factories that refuse an impossible combination
(`AttendanceEntry.Create`, `OccurrenceOutcome.Create`).

Three behaviors are worth knowing:

- **`TrainingTitle` compares case-insensitively.** `"Intro to C#"` and `"INTRO TO C#"` are the
  same title, which is what makes the uniqueness rule meaningful.
- **`Topic` is a closed enumeration**, not free text: Programming, Design, Marketing, Business,
  Personal Development, Leadership, Software Architecture, Cloud Computing, DevOps, Databases,
  Security, Web Development, Data and Analytics, Testing and Quality, Project Management, Agile
  Practices. Every one of them is a *subject* rather than a product — Cloud Computing rather than
  Azure, Databases rather than PostgreSQL — because a closed set that admits a product has to admit
  the next one (ADR 0079). `Topic.TryFromName` resolves a name without throwing — an unrecognized
  name is a validation error produced by the application layer, never an exception.
- **The statuses resolve by name and throw**, unlike `Topic`, and the asymmetry is the point:
  a topic name arrives from a client and is reported back with everything else that was wrong,
  while a status name arrives from the column the domain wrote it to. A word the domain does not
  know there means a corrupt row, which no caller can be asked to handle and none should silently
  read as `Published`.

### Typed identifiers

Every identifier derives from `EntityId<T>`, the kernel's `UserId` among them (ADR 0112), and
Scheduling declares a `TrainerId` and a `TrainingId` of its own, whose values are the Catalog's
(ADR 0120). Their constructors are private,
`Guid.Empty` is rejected at construction, and instances are built through `Create`, `Generate` or
an explicit cast — `TrainerId id = (TrainerId)someGuid` — all three backed by a compiled expression
cached per type. The cast is explicit, never implicit: turning a loose `Guid` into an identifier can
fail, and an implicit conversion would hide both the intent and the failure. Identifiers are generated by the caller before
the write, so the primary key is known without a database round-trip. A `TrainerId` is never
equal to a `TrainingId`, even for the same underlying `Guid`.

### Domain events

Events carry value objects and typed identifiers, not primitives.

| Event | Payload | Raised when |
|---|---|---|
| `TrainerCreatedDomainEvent` | `TrainerId`, `Name`, `Email` | A trainer is created |
| `TrainerNameChangedDomainEvent` | `TrainerId`, old `Name`, new `Name` | Only if the name actually changed |
| `TrainerContactEmailChangedDomainEvent` | `TrainerId`, old `Email`, new `Email` | Only if the contact email actually changed |
| `TrainerSuspendedDomainEvent` | `TrainerId`, `SuspensionReason` | The administration suspends a trainer (ADR 0050) |
| `TrainerReinstatedDomainEvent` | `TrainerId` | The administration lifts the suspension |
| `TrainerDeletedDomainEvent` | `TrainerId`, `PhotoId?` | A trainer is marked for deletion — the account erasing itself (ADR 0085). The photo's identity rides along because the post-commit collector runs after the rows are gone |
| `TrainingCreatedDomainEvent` | `TrainingId`, `TrainerId` | A training is successfully created, as a draft or published |
| `TrainingEditedDomainEvent` | `TrainingId`, `TrainerId` | A training is successfully edited |
| `TrainingTransferredDomainEvent` | `TrainingId`, former `TrainerId`, new `TrainerId` | A training changes hands — decided by `TrainingTransferDomainService` (ADR 0036) |
| `TrainingPublishedDomainEvent` | `TrainingId`, `TrainerId` | Its owner publishes a draft, for the first time or again |
| `TrainingUnpublishedDomainEvent` | `TrainingId`, `TrainerId` | Its owner takes a published training back to a draft |
| `TrainingWithheldDomainEvent` | `TrainingId`, `TrainerId`, `TrainingTitle`, `WithholdingReason` | The administration withholds a training (ADR 0052) |
| `TrainingReleasedDomainEvent` | `TrainingId`, `TrainerId` | The administration lifts a withholding; the training is a `Draft` again |
| `TrainingDeletedDomainEvent` | `TrainingId`, `TrainerId` | A training is marked for deletion — by its owner, or with its trainer |

Events carry the facts their consumers need rather than just an identifier, because they are
dispatched **before** persistence: a handler cannot reload an aggregate that is not saved yet.

Those fourteen are the Catalog's. Scheduling raises twenty-four more, from a
session, an enrollment, an attendance sheet, a make-up, a room closure and a removed answer:

| Event | Payload | Raised when |
|---|---|---|
| `TrainingSessionCanceledDomainEvent` | `TrainingSessionId`, `TrainingId`, `TrainerId`, `CancellationCause`, the first occurrence's `OccurrenceSchedule` | A session is canceled, by `Cancel`, the one way it becomes so: its trainer's choice, a minimum not reached, a training or a trainer withdrawn (ADR 0132) |
| `TrainingOccurrenceRescheduledDomainEvent` | `TrainingSessionId`, `TrainingId`, `TrainingOccurrenceId`, the previous and the new `OccurrenceSchedule`, `RescheduleReason` | An occurrence of a published session is rescheduled |
| `TrainingOccurrenceCanceledDomainEvent` | `TrainingSessionId`, `TrainingId`, `TrainingOccurrenceId`, the responsible and the assigned `TrainerId`, `CancellationCause`, the last `OccurrenceSchedule`, the `TrainerReplacementId` of the request to give it back that ended with it, if any | One occurrence is canceled while its session goes on (ADR 0194) |
| `TrainingOccurrenceVenueChangedDomainEvent` | `TrainingSessionId`, `TrainingId`, `TrainingOccurrenceId`, the responsible and the assigned `TrainerId`, `VenueChange` | One occurrence is held in another place (ADR 0195) |
| `RemoteAccessChangedDomainEvent` | `TrainingSessionId`, `TrainingId` | The remote room's address or instructions change once a published session has a seat taken; the room itself is read when the notice is written (ADR 0139) |
| `ParticipantEnrolledDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `DeliveryChoice` | A member takes a seat (ADR 0136) |
| `SeatOfferedDomainEvent` | Session, entry, member and acceptance period | A waiting member receives an onsite offer, in their own session or in a new one before it opens to everybody, or the trainer approves a private late invitation |
| `SeatOfferDeclinedDomainEvent` | Session, and the `DeclinedOffer`: the member and the instant that counts | A member declines an onsite offer, or lets its deadline pass; never when the seat was taken back from them (WAI-16) |
| `EnrollmentRefusedDomainEvent` | Enrollment, session, participant, trainer and training IDs | The session trainer refuses a confirmed enrollment before the first start |
| `ParticipantWithdrewDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `DeliveryChoice` | A participant gives their seat back by their own choice; never for the seat of an erased account |
| `ParticipantLeftDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant’s `UserId` | The participant permanently leaves after teaching begins |
| `ParticipantChangedSeatDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `OccurrenceSeatChange` | A change of seat for one occurrence is recorded; never for a request for the seat already held (ADR 0143) |
| `ParticipantDeclinedOccurrenceDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `DeclinedOccurrence` | A participant declines one moved occurrence and keeps the others (ADR 0196) |
| `ParticipationBreakRequestedDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `ParticipationBreak` | A participant asks to miss several classes and keep their seat (ADR 0199) |
| `ParticipationBreakDecidedDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `ParticipationBreak` | The session's trainer approves or refuses that request (ADR 0199) |
| `ParticipantReturnedFromBreakDomainEvent` | `EnrollmentId`, `TrainingSessionId`, the participant's `UserId`, `ParticipationBreak` | A participant ends an approved break before its last class; never when the enrollment ends with it (ADR 0199) |
| `EnrollmentEndedDomainEvent` | `EnrollmentId` | An enrollment ends, whatever ended it; never for an erased account, whose make-ups close with its seats (ADR 0200) |
| `AbsenceCorrectedDomainEvent` | `EnrollmentId`, `TrainingOccurrenceId` | A participant's own mark stops being Absent (ADR 0200) |
| `OccurrenceNotGivenDomainEvent` | `TrainingSessionId`, `TrainingOccurrenceId` | The trainer declares an occurrence not given (ADR 0200) |
| `MakeUpChangedDomainEvent` | `MakeUpId`, `EnrollmentId`, `TrainingId`, the missed `TrainingSessionId`, `HostClass?`, `MakeUpDates`, `MakeUpStep`, `DeliveryChoice?` | A make-up is requested, proposed, refused, booked, canceled, moved or reopened (ADR 0200); never when a proposal is left without an answer, or gives way to the participant's own enrollment in that session (ADR 0211) |
| `RoomClosureDeclaredDomainEvent` | `RoomClosureId`, `ClosedRooms`, `ClosurePeriod` | An administrator closes rooms; never when they are opened again (ADR 0205) |
| `AnswerRemovedDomainEvent` | `RemovedAnswerId` | An administrator removes an answer whose author is known, who is then warned. It does not name them (ADR 0222) |
| `TrainerReplacementChangedDomainEvent` | `TrainingSessionId`, `TrainingId`, the proposal and the people it concerns, `ReplacementOutcome`, the first `OccurrenceSchedule` | A colleague is invited to teach occurrences, answers, or an invitation or an assignment ends; a trainer takes an absence back, or asks a colleague for their class (ADR 0212); a colleague gives up a class they agreed to teach (ADR 0214); a class is postponed, with the colleague who held it, if any |
| `TrainingSessionCompletedDomainEvent` | `TrainingSessionId` | The attendance worker completes a published session whose every occurrence has an outcome (ADR 0145) |

The Catalog's handlers live in `TrainingHub.Shared.Catalog.Application/EventHandlers/`, Scheduling's
in `TrainingHub.Shared.Scheduling.Application/EventHandlers/`, and both stacks share them. Each is named `{Reaction}When{Event}Handler` with the event's full type name embedded —
so the `DomainEventHandler` suffix below is not decoration but the event's own name showing
through, the same way every post-commit consumer ends in `IntegrationEventHandler`
([ADR 0087](docs/adr/0087-name-a-handler-for-the-event-it-handles.md),
`EveryHandler_IsNamedForTheEventItHandles`):

| Handler | Reacts to | Effect |
|---|---|---|
| `PublishIntegrationEventWhenTrainerCreatedDomainEventHandler` | `TrainerCreatedDomainEvent` | Commits `TrainerCreatedIntegrationEvent` to the outbox — the welcome email becomes the delivery worker's reaction |
| `PublishIntegrationEventWhenTrainerContactEmailChangedDomainEventHandler` | `TrainerContactEmailChangedDomainEvent` | Commits both addresses as `TrainerContactEmailChangedIntegrationEvent` — warning the **previous** address becomes the worker's reaction |
| `AuditWhenTrainerNameChangedDomainEventHandler` | `TrainerNameChangedDomainEvent` | Structured audit trail |
| `DeleteTrainingWhenTrainerDeletedDomainEventHandler` | `TrainerDeletedDomainEvent` | Deletes the trainer's trainings — cross-aggregate consistency without a database cascade |
| `PublishIntegrationEventWhenTrainerDeletedDomainEventHandler` | `TrainerDeletedDomainEvent` | Commits `TrainerDeletedIntegrationEvent`, the photo's identity on it — collecting the portrait's bytes and Scheduling's answer for the trainer's sessions become the workers' reactions (ADR 0085, ADR 0118) |
| `PublishIntegrationEventWhenTrainingCreatedDomainEventHandler` | `TrainingCreatedDomainEvent` | Commits `TrainingCreatedIntegrationEvent` to the outbox — indexing becomes the worker's reaction |
| `PublishIntegrationEventWhenTrainingEditedDomainEventHandler` | `TrainingEditedDomainEvent` | Commits `TrainingEditedIntegrationEvent`, kept apart from the created fact so consumers can tell them apart |
| `PublishIntegrationEventWhenTrainingTransferredDomainEventHandler` | `TrainingTransferredDomainEvent` | Commits `TrainingTransferredIntegrationEvent`, naming both owners. Workers reindex the training, notify both trainers and withdraw it from the former owner's sessions |
| `AuditWhenTrainerSuspendedDomainEventHandler` | `TrainerSuspendedDomainEvent` | Structured audit trail |
| `AuditWhenTrainerReinstatedDomainEventHandler` | `TrainerReinstatedDomainEvent` | Structured audit trail |
| `AuditWhenTrainingWithheldDomainEventHandler` | `TrainingWithheldDomainEvent` | Structured audit trail |
| `AuditWhenTrainingReleasedDomainEventHandler` | `TrainingReleasedDomainEvent` | Structured audit trail |
| `PublishIntegrationEventWhenTrainerSuspendedDomainEventHandler` | `TrainerSuspendedDomainEvent` | Commits `TrainerSuspendedIntegrationEvent` — hiding the trainer's catalog, the suspension notice and Scheduling's answer become the workers' reactions (ADR 0056, ADR 0118) |
| `PublishIntegrationEventWhenTrainerReinstatedDomainEventHandler` | `TrainerReinstatedDomainEvent` | Commits `TrainerReinstatedIntegrationEvent` — the catalog shown again and the reinstatement notice |
| `PublishIntegrationEventWhenTrainingPublishedDomainEventHandler` | `TrainingPublishedDomainEvent` | Commits `TrainingPublishedIntegrationEvent` — indexing |
| `PublishIntegrationEventWhenTrainingUnpublishedDomainEventHandler` | `TrainingUnpublishedDomainEvent` | Commits `TrainingUnpublishedIntegrationEvent` — removal from the index, and Scheduling's answer |
| `PublishIntegrationEventWhenTrainingWithheldDomainEventHandler` | `TrainingWithheldDomainEvent` | Commits `TrainingWithheldIntegrationEvent` — removal from the index, the withholding notice, and Scheduling's answer |
| `PublishIntegrationEventWhenTrainingDeletedDomainEventHandler` | `TrainingDeletedDomainEvent` | Commits `TrainingDeletedIntegrationEvent` — removal from the index, and Scheduling's answer |
| `PublishIntegrationEventWhenTrainingSessionCanceledDomainEventHandler` | `TrainingSessionCanceledDomainEvent` | Commits `TrainingSessionCanceledIntegrationEvent` to Scheduling's outbox — the notice to the participants, to the trainer when the system decided (ADR 0132) and to each colleague who was still to teach (NOT-55) |
| `CancelEnrollmentsWhenTrainingSessionCanceledDomainEventHandler` | `TrainingSessionCanceledDomainEvent` | Ends the enrollments that still held a seat, in the transaction that canceled the session (ADR 0135) |
| `OpenSheetsForBegunOccurrencesWhenTrainingSessionCanceledDomainEventHandler` | `TrainingSessionCanceledDomainEvent` | Keeps a sheet for each occurrence that has begun, preserving marks and recording `Interrupted` for an occurrence cut short in the same save (ADR 0149, ADR 0162) |
| `RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler` | `TrainingOccurrenceRescheduledDomainEvent` | Moves the occurrence's attendance sheet, if it was opened, to the occurrence's new schedule, in the transaction that moved the occurrence; its marks stay (ADR 0150) |
| `AuditWhenTrainingSessionCompletedDomainEventHandler` | `TrainingSessionCompletedDomainEvent` | Logs the completion once every occurrence has an outcome (ADR 0145) |
| `DeleteAccommodationRequestsWhenTrainingSessionCompletedDomainEventHandler` | `TrainingSessionCompletedDomainEvent` | Deletes the practical needs its participants shared, in the transaction that completed the session (ADR 0202) |
| `PublishIntegrationEventWhenTrainingSessionCompletedDomainEventHandler` | `TrainingSessionCompletedDomainEvent` | Stages `TrainingSessionCompletedIntegrationEvent` with the session ID for the thank-you email (ADR 0180) |
| `PublishIntegrationEventWhenTrainingOccurrenceRescheduledDomainEventHandler` | `TrainingOccurrenceRescheduledDomainEvent` | Commits `TrainingOccurrenceRescheduledIntegrationEvent` — the notice of the moved occurrence to the participants |
| `PublishIntegrationEventWhenTrainingOccurrenceCanceledDomainEventHandler` | `TrainingOccurrenceCanceledDomainEvent` | Commits `TrainingOccurrenceCanceledIntegrationEvent` — the notice to whoever had the class promised and to its trainers (ADR 0194) |
| `PublishIntegrationEventWhenTrainingOccurrenceVenueChangedDomainEventHandler` | `TrainingOccurrenceVenueChangedDomainEvent` | Commits `TrainingOccurrenceVenueChangedIntegrationEvent`, without the address or the reason — the notice to whoever is due in the room and to its trainers (ADR 0195) |
| `PublishIntegrationEventWhenRemoteAccessChangedDomainEventHandler` | `RemoteAccessChangedDomainEvent` | Commits `TrainingSessionRemoteAccessChangedIntegrationEvent` — the new address to whoever follows at least one occurrence remotely (ADR 0139) |
| `PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler` | `ParticipantEnrolledDomainEvent` | Commits `ParticipantEnrolledIntegrationEvent` — the notice to the trainer and the confirmation to the member (ADR 0136) |
| `EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler` | `ParticipantEnrolledDomainEvent` | Ends the member's waiting priority in the other sessions of the training and releases a seat held for them there, in the transaction that enrolled them. A list still running keeps their place (ADR 0213) |
| `EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler` | `SeatOfferDeclinedDomainEvent` | Ends every request the member made in the other sessions of the training before they declined, lists still running included, in the transaction that records the refusal (ADR 0213) |
| `PublishIntegrationEventWhenSeatOfferedDomainEventHandler` | `SeatOfferedDomainEvent` | Rechecks eligibility, skips an ineligible member or stages `SeatOfferedIntegrationEvent` for the private invitation |
| `PublishIntegrationEventWhenEnrollmentRefusedDomainEventHandler` | `EnrollmentRefusedDomainEvent` | Stages `EnrollmentRefusedIntegrationEvent` with identifiers alone for the participant notice |
| `PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler` | `ParticipantWithdrewDomainEvent` | Commits `ParticipantWithdrewIntegrationEvent` — the notice to the trainer and the confirmation to the member |
| `PublishIntegrationEventWhenParticipantLeftDomainEventHandler` | `ParticipantLeftDomainEvent` | Commits a `ParticipantLeftIntegrationEvent` for each affected trainer |
| `PublishIntegrationEventWhenParticipantChangedSeatDomainEventHandler` | `ParticipantChangedSeatDomainEvent` | Commits `ParticipantChangedSeatIntegrationEvent` — the notice to the trainer and the confirmation to the participant (ADR 0143) |
| `PublishIntegrationEventWhenParticipantDeclinedOccurrenceDomainEventHandler` | `ParticipantDeclinedOccurrenceDomainEvent` | Commits `ParticipantDeclinedOccurrenceIntegrationEvent` — the notice to the trainer and the confirmation to the participant (ADR 0196) |
| `PublishIntegrationEventWhenParticipationBreakRequestedDomainEventHandler` | `ParticipationBreakRequestedDomainEvent` | Commits `ParticipationBreakRequestedIntegrationEvent` — the request to the trainer (ADR 0199) |
| `PublishIntegrationEventWhenParticipationBreakDecidedDomainEventHandler` | `ParticipationBreakDecidedDomainEvent` | Commits `ParticipationBreakDecidedIntegrationEvent` — the answer to the participant (ADR 0199) |
| `PublishIntegrationEventWhenParticipantReturnedFromBreakDomainEventHandler` | `ParticipantReturnedFromBreakDomainEvent` | Commits `ParticipantReturnedFromBreakIntegrationEvent` — the early return told to the trainer (ADR 0199) |
| `CloseMakeUpsWhenEnrollmentEndedDomainEventHandler` | `EnrollmentEndedDomainEvent` | Closes what the participant had asked or booked, and releases the place, in the transaction that ended the enrollment (ADR 0200) |
| `CloseMakeUpsWhenAbsenceCorrectedDomainEventHandler` | `AbsenceCorrectedDomainEvent` | Closes the make-up of that absence in the transaction that corrected the mark (ADR 0200) |
| `ReopenMakeUpsWhenTrainingSessionCanceledDomainEventHandler` | `TrainingSessionCanceledDomainEvent` | Reopens the requests of the guests of a class not ended yet, in the same transaction (ADR 0200) |
| `ReopenMakeUpsWhenTrainingOccurrenceCanceledDomainEventHandler` | `TrainingOccurrenceCanceledDomainEvent` | The same for the one class canceled (ADR 0200) |
| `ReopenMakeUpsWhenOccurrenceNotGivenDomainEventHandler` | `OccurrenceNotGivenDomainEvent` | The same for a class its trainer did not give (ADR 0200) |
| `MoveMakeUpsWhenTrainingOccurrenceRescheduledDomainEventHandler` | `TrainingOccurrenceRescheduledDomainEvent` | Keeps the place of a guest and asks them to confirm the new date within three days, in the same transaction. Beyond the ninety days, releases it and reopens the request (ADR 0200, ADR 0211) |
| `PublishIntegrationEventWhenMakeUpChangedDomainEventHandler` | `MakeUpChangedDomainEvent` | Commits `MakeUpChangedIntegrationEvent` — the notice to the participant or the trainer (ADR 0200) |
| `PublishIntegrationEventWhenRoomClosureDeclaredDomainEventHandler` | `RoomClosureDeclaredDomainEvent` | Commits one `RoomClosureAffectedSessionIntegrationEvent` per session with a class booked in the closed rooms — the notice to its trainer (ADR 0205) |

`Trainer.MarkForDeletion` is reached by the account erasing itself, and by nothing else: the
administration holds no such door, deliberately (see [Security](#security)). What the aggregate
states is the rule — a trainer does not disappear without their trainings — and the rule holds
whoever triggers it; erasure is its one caller ([ADR 0085](docs/adr/0085-let-the-account-erase-itself-trainings-and-all.md)).
The cascade's behavior is covered by `DomainEventPipelineTests`, which drives it through the
host's own services, and the whole erasure by `AccountErasureTests` on both hosts.

Twenty of the fifty-two handlers act inside the transaction — ADR 0002's *domain reactions* — and thirty-two
translate the domain event into an integration event and commit it to the transactional outbox
(see [ADR 0024](docs/adr/0024-publish-facts-not-intents-and-version-them-in-the-envelope.md) and
[the outbox section](#domain-events-and-the-unit-of-work)). After the commit, the outbox delivery
worker hands each fact to its consumers — `IIntegrationEventHandler<TEvent>` implementations in
the application layer of the context that reacts: the Catalog's own, and Scheduling's for the facts
that take a training or a trainer away from its sessions (ADR 0118) and for its own (ADR 0132); and,
in `Shared.Application`, which no context owns, the consumers of an account's facts. That is where
the welcome email, the address warning, the message a visitor sends a trainer, the three sanction
notices, the transfer notices to both trainers (ADR 0155), the index updates, the removal of a deleted trainer's portrait, the sessions' withdrawal,
the thank-you on completion, the notices of a canceled session, a rescheduled, canceled or relocated occurrence or a changed remote room, the notices of a seat
taken, given back, changed or declined for one occurrence, the notices of a break asked for, answered and ended early, the notices of a make-up class, the follow-up on a date still missing, the reminder of a survey about to close, the warning about a removed answer, the return of an erased account's seats, the deletion of its answers to surveys and of their warnings, the
reminder of an occurrence, and an account's verification link, password-reset link,
password-changed notice and erasure notice now happen (ADR 0025, ADR 0056, ADR 0136, ADR 0143). The messages leave over
real SMTP: `IEmailSender` is declared beside its consumers in
`Shared.Application/Notifications/` and implemented by a MailKit adapter
pointed at whatever relay the `Smtp` section names, on a developer's machine as in production
([ADR 0031](docs/adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md),
[ADR 0217](docs/adr/0217-name-a-relay-and-ship-no-mail-server.md)).
For a reschedule, a separate consumer simulates a text message before both the old and
new starts. For a postponement without a new date, both consumers accept
`TrainingOccurrencePostponedIntegrationEvent` even at the scheduled start. The
Scheduling workflow in #256 supplies this fact once postponement is certain,
including a trainer or administrator declaring it without a replacement request.
When a training taken back to a draft or withheld leaves a session in place, Scheduling commits
`TrainingSessionMaintainedIntegrationEvent` with that decision. Confirmed participants
receive an email only, as they do for a thank-you at administrative completion even if
no class was given. It reads the same for both causes and never says why the
administration withholds a training
([ADR 0187](docs/adr/0187-tell-a-participant-that-their-training-is-withheld-never-why.md)).
`SimulatedSmsSender` keeps the account ID and text in the delivery scope.
It uses no phone number or external provider (NOT-32). Beside the email sender
sits `INotificationComposer`, the presenter half: a consumer hands over facts and receives finished
prose in the recipient's own language, never in the language of whoever caused the notice — the
account states that language at registration, and each consumer reads it wherever it reads the
address ([ADR 0091](docs/adr/0091-write-to-everyone-in-the-language-they-read.md)).
`ITrainingSearchIndexer` is no longer a fake either. It moved out of the kernel to
`Shared.Catalog.Application/Search/`, beside the query half the same record opened, and behind it sits a
real inverted index in tables of this database: one entry per training, one row per word of its
title and one per topic it is filed under ([ADR 0069](docs/adr/0069-give-the-catalog-its-first-facet.md)), so that a search seeks along an index instead of scanning with a leading wildcard. The
project still depends on no search engine, which is the point rather than a shortcut — what a
search index *is* stays legible in this repository (see
[ADR 0059](docs/adr/0059-give-the-search-index-a-body-and-a-query-surface.md)).

### Use cases

Every use case exists in both stacks. Note where the handler lives: in CQRS, **query handlers sit
in the infrastructure layer**, next to the persistence they project from.

The names say the layer, by convention and by rule: a layered service carries the
`ApplicationService` suffix in full — the mirror of the domain's `*DomainService`
([ADR 0036](docs/adr/0036-model-the-decision-that-has-no-home-as-a-domain-service.md)) — so a
reader can tell an application service from a domain, infrastructure or any other kind of service
at the name alone (`TheLayeredApplication_NamesItsServicesInFull`).

Both stacks separate commands from queries, and only one of them says so in its types. A CQRS
command answers a bare `Result` and its controller reads back what changed through a query; a
layered use case that changes state answers a bare `Result` too, and its controller reads back
through the service's own `GetByIdAsync`. The verb a layered use case begins with says which of
three it is: a creation verb — `Create`, `Enroll`, `Plan` — answers the identifier of what it
created, minted by the domain, as a factory of the domain answers the object; a retrieval verb
answers a value; every other verb answers a bare `Result`. A CQRS creation stays a command, which
carries the identifier it creates under and answers nothing
([ADR 0129](docs/adr/0129-separate-commands-from-queries-in-the-layered-stack-too.md),
`EveryLayeredUseCase_AnswersWhatItsVerbSays`).

The CQRS names say the use case the same way, on both halves. A command opens with the verb of what
it does — `TransferTrainingCommand`, `SuspendTrainerCommand` — and a query says how it reads, what
it retrieves and what scopes it: a retrieval verb, the thing retrieved, then the criterion as `ByX`
whenever there is one. `GetTrainerProfileByTrainerIdQuery`, `GetTrainingsByStatusQuery`,
`GetTrainingsByCurrentTrainerQuery`.

The measure is that a reader need not open the file, and that is what settles the awkward cases.
`ById` is for the identifier of the thing the name has just retrieved — `GetTrainingByIdQuery` —
and anything else is spelled: a profile has no identifier of its own, so the query that fetches one
by its trainer's is `GetTrainerProfileByTrainerIdQuery`, the shape
`GetTrainerPhotoByTrainerIdQuery` already had. The criterion is named even where the message does
not carry it: `GetTrainingsByCurrentTrainerQuery` declares nothing but its paging, because the
trainer is resolved in the handler through `ICurrentUserService` rather than passed — which makes
the name the only place its scoping is written. Paging is not a criterion, so
`GetPoisonedMessagesQuery` carries a page and no `By`; and a query that fetches has a criterion
while a query that *searches* is one, which is why `SearchCatalogQuery` needs no `ByX` for the term,
shelves and order it narrows by. A read *port* is out of scope — `ICatalogDetailQuery` and its
family are named questions an outer layer asks an adapter, not messages
([ADR 0081](docs/adr/0081-name-a-query-for-what-it-retrieves-and-what-scopes-it.md),
`EveryQuery_IsNamedForWhatItRetrieves`).

One criterion is spelled on both halves even though no message ever carries it: the caller. A
message whose handler resolves its caller — a trainer, or a participant — through
`ICurrentUserService` and which declares no
identifier of its own says `Current` — `EraseCurrentTrainerCommand`,
`SetCurrentTrainerPhotoCommand`, `GetTrainingsByCurrentTrainerQuery` — because nothing but the
name can say whom it acts on. A message carrying an explicit identifier never says it:
`SuspendTrainerCommand` acts on whoever it names, and adding `Current` to it would describe one of
its call sites rather than the message
([ADR 0086](docs/adr/0086-say-current-when-the-caller-is-the-criterion.md),
`EveryMessageActingForItsCaller_SaysCurrent`).

| Use case | `src/DDD` | `src/DDDWithCqrs` | Handler project |
|---|---|---|---|
| Become a trainer | `TrainerApplicationService.CreateAsync` | `CreateTrainerCommand` | Application |
| Edit own profile | `TrainerApplicationService.EditAsync` | `EditCurrentTrainerCommand` | Application |
| Erase the trainer with their account | `TrainerApplicationService.EraseCurrentTrainerAsync` | `EraseCurrentTrainerCommand` | Application |
| Read own profile | `TrainerApplicationService.GetByIdAsync` | `GetTrainerByIdQuery` | Infrastructure |
| Publish or replace a portrait | `TrainerApplicationService.SetPhotoAsync` | `SetCurrentTrainerPhotoCommand` | Application |
| Remove a portrait | `TrainerApplicationService.RemovePhotoAsync` | `RemoveCurrentTrainerPhotoCommand` | Application |
| View own portrait | `TrainerApplicationService.GetPhotoAsync` | `GetTrainerPhotoByTrainerIdQuery` | Infrastructure |
| Create a training, as a draft or published | `TrainingApplicationService.CreateAsync` | `CreateTrainingCommand` | Application |
| Edit training | `TrainingApplicationService.EditAsync` | `EditTrainingCommand` | Application |
| Delete training | `TrainingApplicationService.DeleteAsync` | `DeleteTrainingCommand` | Application |
| Transfer training | `TrainingApplicationService.TransferAsync` | `TransferTrainingCommand` | Application |
| Read one own training | `TrainingApplicationService.GetByIdAsync` | `GetTrainingByIdQuery` | Infrastructure |
| List own trainings | `TrainingApplicationService.GetByCurrentTrainerAsync` | `GetTrainingsByCurrentTrainerQuery` | Infrastructure |
| Publish a training | `TrainingApplicationService.PublishAsync` | `PublishTrainingCommand` | Application |
| Take a training back to a draft | `TrainingApplicationService.UnpublishAsync` | `UnpublishTrainingCommand` | Application |
| Withhold a training | `TrainingApplicationService.WithholdAsync` | `WithholdTrainingCommand` | Application |
| Release a training | `TrainingApplicationService.ReleaseAsync` | `ReleaseTrainingCommand` | Application |
| List trainings by status | `TrainingApplicationService.GetAdministeredPageAsync` | `GetTrainingsByStatusQuery` | Infrastructure |
| Suspend a trainer | `TrainerApplicationService.SuspendAsync` | `SuspendTrainerCommand` | Application |
| Reinstate a trainer | `TrainerApplicationService.ReinstateAsync` | `ReinstateTrainerCommand` | Application |
| List trainers by status | `TrainerApplicationService.GetAdministeredPageAsync` | `GetTrainersByStatusQuery` | Infrastructure |
| Search the catalog | `CatalogApplicationService.SearchAsync` | `SearchCatalogQuery` | Infrastructure |
| Count the catalog's topics | `CatalogApplicationService.GetFacetsAsync` | `GetCatalogTopicsByTermQuery` | Infrastructure |
| Read an offered training | `CatalogApplicationService.FindOfferedAsync` | `GetOfferedTrainingByIdQuery` | Infrastructure |
| View an offered training's portrait | `CatalogApplicationService.FindOfferedPortraitAsync` | `GetOfferedPortraitByPhotoIdQuery` | Infrastructure |
| Read a trainer's public page | `CatalogApplicationService.FindOfferedTrainerAsync` | `GetTrainerProfileByTrainerIdQuery` | Infrastructure |
| View a trainer's public portrait | `CatalogApplicationService.FindTrainerPortraitAsync` | `GetTrainerPortraitByPhotoIdQuery` | Infrastructure |
| Contact a trainer | `CatalogApplicationService.ContactAsync` | `ContactTrainerCommand` | Application |
| List poisoned messages | `OutboxApplicationService.GetPoisonedAsync` | `GetPoisonedMessagesQuery` | Infrastructure |
| Requeue a poisoned message | `OutboxApplicationService.RequeueAsync` | `RequeueOutboxMessageCommand` | Application |
| Create a training session | `TrainingSessionApplicationService.CreateAsync` | `CreateTrainingSessionCommand` | Application |
| Read replacement duties | `TrainerReplacementApplicationService.GetAsync` | `GetReplacementSessionsByScopeQuery` | Infrastructure |
| Read a session's accommodation requests | `TrainerReplacementApplicationService.GetAccommodationRequestsAsync` | `GetAccommodationRequestsBySessionQuery` | Infrastructure |
| Confirm an immediate postponement | `TrainerReplacementApplicationService.PostponeAsync` | `PostponeOccurrenceCommand` | Application |
| Hold one occurrence elsewhere | `TrainerReplacementApplicationService.ChangeOccurrenceVenueAsync` | `ChangeOccurrenceVenueCommand` | Application |
| Cancel one occurrence | `TrainerReplacementApplicationService.CancelOccurrenceAsync` | `CancelOccurrenceCommand` | Application |
| Invite a colleague or report an absence | `TrainerReplacementApplicationService.ProposeAsync` | `ProposeTrainerReplacementCommand` | Application |
| Take back a reported absence | `TrainerReplacementApplicationService.TakeBackAbsenceAsync` | `TakeBackAbsenceCommand` | Application |
| Ask a colleague for a class back | `TrainerReplacementApplicationService.RequestReturnAsync` | `RequestClassReturnCommand` | Application |
| Accept or decline an invitation | `TrainerReplacementApplicationService.AnswerAsync` | `AnswerTrainerReplacementCommand` | Application |
| Give up a class agreed to | `TrainerReplacementApplicationService.GiveUpAsync` | `GiveUpClassCommand` | Application |
| Read my calendar | `TrainerCalendarApplicationService.GetAsync` | `GetTrainerCalendarByCurrentTrainerQuery` | Infrastructure |
| Declare unavailability | `TrainerCalendarApplicationService.CreateUnavailabilityAsync` | `CreateUnavailabilityCommand` | Application |
| Change unavailability | `TrainerCalendarApplicationService.ChangeUnavailabilityAsync` | `ChangeUnavailabilityCommand` | Application |
| Remove unavailability | `TrainerCalendarApplicationService.RemoveUnavailabilityAsync` | `RemoveUnavailabilityCommand` | Application |
| Plan an occurrence | `TrainingSessionApplicationService.PlanOccurrenceAsync` | `PlanTrainingOccurrenceCommand` | Application |
| Preview repeated occurrences | `TrainingSessionApplicationService.GetOccurrencePreviewAsync` | `GetOccurrencePreviewByTrainingSessionIdQuery` | Infrastructure |
| Add the confirmed occurrences | `TrainingSessionApplicationService.AddOccurrencesAsync` | `AddTrainingOccurrencesCommand` | Application |
| Move an occurrence | `TrainingSessionApplicationService.ChangeOccurrenceScheduleAsync` | `ChangeTrainingOccurrenceScheduleCommand` | Application |
| Remove an occurrence | `TrainingSessionApplicationService.RemoveOccurrenceAsync` | `RemoveTrainingOccurrenceCommand` | Application |
| Reschedule an occurrence | `TrainingSessionApplicationService.RescheduleOccurrenceAsync` | `RescheduleTrainingOccurrenceCommand` | Application |
| Say how a session is delivered | `TrainingSessionApplicationService.ChangeDeliveryAsync` | `ChangeTrainingSessionDeliveryCommand` | Application |
| Say when a session can be enrolled in | `TrainingSessionApplicationService.ChangeEnrollmentPeriodAsync` | `ChangeTrainingSessionEnrollmentPeriodCommand` | Application |
| Set a session's minimum of participants | `TrainingSessionApplicationService.ChangeMinimumParticipantsAsync` | `ChangeTrainingSessionMinimumParticipantsCommand` | Application |
| Set a session's price | `TrainingSessionApplicationService.ChangePriceAsync` | `ChangeTrainingSessionPriceCommand` | Application |
| Publish a session | `TrainingSessionApplicationService.PublishAsync` | `PublishTrainingSessionCommand` | Application |
| Unpublish a session | `TrainingSessionApplicationService.UnpublishAsync` | `UnpublishTrainingSessionCommand` | Application |
| Cancel a session | `TrainingSessionApplicationService.CancelAsync` | `CancelTrainingSessionCommand` | Application |
| Discard a draft | `TrainingSessionApplicationService.DiscardAsync` | `DiscardTrainingSessionCommand` | Application |
| Read one own session | `TrainingSessionApplicationService.GetByIdAsync` | `GetTrainingSessionByIdQuery` | Infrastructure |
| List own sessions of a training | `TrainingSessionApplicationService.GetByTrainingAsync` | `GetTrainingSessionsByTrainingIdQuery` | Infrastructure |
| Read a session's participants | `TrainingSessionApplicationService.GetParticipantsAsync` | `GetParticipantsByTrainingSessionIdQuery` | Infrastructure |
| Join a session's waiting list | `EnrollmentApplicationService.JoinWaitingListAsync` | `JoinWaitingListCommand` | Application |
| Read one's own waiting entry | `EnrollmentApplicationService.GetWaitingEntryAsync` | `GetWaitingEntryByTrainingSessionIdQuery` | Infrastructure |
| Read one's own request for a training | `EnrollmentApplicationService.GetWaitingPriorityAsync` | `GetWaitingPriorityByTrainingIdQuery` | Infrastructure |
| Leave the list or decline an offer | `EnrollmentApplicationService.LeaveWaitingListAsync` | `LeaveWaitingListCommand` | Application |
| Invite after closing | `TrainingSessionApplicationService.InviteAfterCloseAsync` | `InviteAfterCloseCommand` | Application |
| Accept a private offer | `EnrollmentApplicationService.EnrollFromOfferAsync` | `EnrollInTrainingSessionCommand` with the waiting entry ID | Application |
| Enroll in a session | `EnrollmentApplicationService.EnrollAsync` | `EnrollInTrainingSessionCommand` | Application |
| Record a reprimand | `TrainingSessionApplicationService.RecordReprimandAsync` | `RecordReprimandCommand` | Application |
| Correct a reprimand | `TrainingSessionApplicationService.CorrectReprimandAsync` | `CorrectReprimandCommand` | Application |
| Record a handover or response | `TrainingSessionApplicationService.RecordExclusionDocumentAsync` | `RecordExclusionDocumentCommand` | Application |
| Exclude a participant | `TrainingSessionApplicationService.ExcludeEnrollmentAsync` | `ExcludeEnrollmentCommand` | Application |
| Correct a mistaken exclusion | `TrainingSessionApplicationService.ReinstateEnrollmentAsync` | `ReinstateEnrollmentCommand` | Application |
| Review one participant’s sessions | `EnrollmentApplicationService.GetDisciplineCasesAsync` | `GetDisciplineCasesByParticipantIdQuery` | Infrastructure |
| Refuse an enrollment | `TrainingSessionApplicationService.RefuseEnrollmentAsync` | `RefuseEnrollmentCommand` | Application |
| Change the seat held for one occurrence | `EnrollmentApplicationService.ChangeSeatAsync` | `ChangeEnrollmentSeatCommand` | Application |
| Decline one moved occurrence | `EnrollmentApplicationService.DeclineOccurrenceAsync` | `DeclineOccurrenceCommand` | Application |
| Ask for accommodations or change the request | `EnrollmentApplicationService.RequestAccommodationsAsync` | `RequestAccommodationsCommand` | Application |
| Withdraw an accommodation request | `EnrollmentApplicationService.DeleteAccommodationRequestAsync` | `DeleteAccommodationRequestCommand` | Application |
| Withdraw from a session | `EnrollmentApplicationService.WithdrawAsync` | `WithdrawEnrollmentCommand` | Application |
| Read one own enrollment | `EnrollmentApplicationService.GetByIdAsync` | `GetEnrollmentByIdQuery` | Infrastructure |
| List own enrollments | `EnrollmentApplicationService.GetByCurrentParticipantAsync` | `GetEnrollmentsByCurrentParticipantQuery` | Infrastructure |
| List the sessions a training is offered in | `OfferedSessionApplicationService.GetByTrainingAsync` | `GetOfferedSessionsByTrainingIdQuery` | Infrastructure |
| Open an occurrence's attendance sheet | `AttendanceApplicationService.OpenSheetAsync` | `OpenAttendanceSheetCommand` | Application |
| Add a private attendance observation | `AttendanceApplicationService.RecordObservationAsync` | `RecordAttendanceObservationCommand` | Application |
| Search recorded attendance by first and last name as an administrator | `AttendanceLookupApplicationService.SearchParticipantsAsync` | `SearchAttendanceParticipantsQuery` | Infrastructure |
| Read a participant's recorded marks | `AttendanceLookupApplicationService.GetParticipantMarksAsync` | `GetAttendanceMarksByParticipantIdQuery` | Infrastructure |
| Correct a recorded mark as administrator | `AttendanceCorrectionApplicationService.CorrectMarkAsync` | `CorrectAttendanceMarkCommand` | Application |
| Mark a participant | `AttendanceApplicationService.RecordMarkAsync` | `RecordAttendanceMarkCommand` | Application |
| Attest an occurrence | `AttendanceApplicationService.CloseSheetAsync` | `CloseAttendanceSheetCommand` | Application |
| Declare an occurrence not given | `AttendanceApplicationService.DeclareOccurrenceNotGivenAsync` | `DeclareOccurrenceNotGivenCommand` | Application |
| Evaluate an attendee | `AttendanceApplicationService.EvaluateAsync` | `EvaluateParticipantCommand` | Application |
| Find enrolled participants by first and last name as a trainer | `ParticipantHistoryApplicationService.SearchParticipantsAsync` | `SearchEnrolledParticipantsQuery` | Infrastructure |
| Read participant history across sessions | `ParticipantHistoryApplicationService.GetParticipantHistoryAsync` | `GetParticipantHistoryByParticipantIdQuery` | Infrastructure |
| Read evaluations and averages | `AttendanceApplicationService.GetEvaluationsAsync` | `GetEvaluationsByTrainingSessionIdQuery` | Infrastructure |
| Read an occurrence's attendance sheet | `AttendanceApplicationService.GetSheetAsync` | `GetAttendanceSheetByTrainingOccurrenceIdQuery` | Infrastructure |
| Answer the survey of a completed session, or change the answer | `FeedbackApplicationService.GiveAsync` | `GiveFeedbackCommand` | Application |
| Read one's own answer to a survey | `FeedbackApplicationService.GetOwnByEnrollmentIdAsync` | `GetFeedbackAnswerByEnrollmentIdQuery` | Infrastructure |
| Delete one's own answer to a survey | `FeedbackApplicationService.DeleteAsync` | `DeleteFeedbackCommand` | Application |
| Read one's own right to answer surveys | `FeedbackApplicationService.GetOwnRightAsync` | `GetFeedbackRightByCurrentMemberQuery` | Infrastructure |
| Read a session's averages as its trainer | `FeedbackApplicationService.GetByTrainingSessionIdAsync` | `GetFeedbackByTrainingSessionIdQuery` | Infrastructure |
| Read every surveyed session's averages as an administrator | `FeedbackApplicationService.GetPageAsync` | `GetSurveyedSessionsQuery` | Infrastructure |
| Report a comment | `CommentReportApplicationService.ReportAsync` | `ReportCommentCommand` | Application |
| Read the reported comments, or one of them | `CommentReportApplicationService.GetByStatusAsync`, `GetByIdAsync` | `GetCommentReportsByStatusQuery`, `GetCommentReportByIdQuery` | Infrastructure |
| Keep a reported comment, or remove its answer | `CommentReportApplicationService.DecideAsync` | `DecideCommentReportCommand` | Application |
| Look for the author of a removed comment | `CommentReportApplicationService.CreateAuthorSearchAsync` | `SearchCommentAuthorCommand` | Application |
| Read whom a recorded search found | `CommentReportApplicationService.GetFoundAuthorAsync` | `GetFoundAuthorBySearchQuery` | Infrastructure |
| Read the public reviews of a training | `ReviewApplicationService.GetByTrainingAsync` | `GetReviewsByTrainingIdQuery` | Infrastructure |
| Read the public reviews of a trainer | `ReviewApplicationService.GetByTrainerAsync` | `GetReviewsByTrainerIdQuery` | Infrastructure |
| Find a class that makes up for an absence | `MakeUpApplicationService.GetClassesAsync` | `GetMakeUpClassesByMissedOccurrenceQuery` | Infrastructure |
| Ask to make up a missed class | `MakeUpApplicationService.CreateRequestAsync` | `RequestMakeUpCommand` | Application |
| Read the make-up requests as a trainer | `MakeUpApplicationService.GetRequestsAsync` | `GetMakeUpRequestsByCurrentTrainerQuery` | Infrastructure |
| Propose a class to a participant who missed one | `MakeUpApplicationService.ProposeAsync` | `ProposeMakeUpCommand` | Application |
| Refuse a make-up | `MakeUpApplicationService.RefuseAsync` | `RefuseMakeUpCommand` | Application |
| Confirm the class proposed | `MakeUpApplicationService.ConfirmAsync` | `ConfirmMakeUpCommand` | Application |
| Give a make-up up | `MakeUpApplicationService.CancelAsync` | `CancelMakeUpCommand` | Application |
| Close rooms for a period | `RoomClosureApplicationService.CreateAsync` | `DeclareRoomClosureCommand` | Application |
| Open closed rooms again | `RoomClosureApplicationService.LiftAsync` | `LiftRoomClosureCommand` | Application |
| Read the room closures | `RoomClosureApplicationService.GetPageAsync` | `GetRoomClosuresQuery` | Infrastructure |
| Read one room closure and the classes it affects | `RoomClosureApplicationService.GetByIdAsync` | `GetRoomClosureByIdQuery` | Infrastructure |
| Read one's own commitments | `PersonalCalendarApplicationService.GetAsync` | `GetPersonalCalendarByCurrentMemberQuery` | Infrastructure |
| Export one's own commitments | `PersonalCalendarApplicationService.GetExportAsync` | `GetPersonalCalendarExportByCurrentMemberQuery` | Infrastructure |

From *Create a training session* on, the rows are Scheduling's, the second bounded context. Creating a session asks the Catalog
which trainer owns the training through `ITrainingOwnerQuery`, a port neither context owns
([ADR 0116](docs/adr/0116-ask-another-context-through-a-port-no-context-owns.md)): the owner
becomes the session's trainer, and a training that is unknown or somebody else's is refused the
same way. A trainer is named by the catalog's trainer, with a `TrainerId` Scheduling declares as it
declares `TrainingId`, and never by the account behind them; the caller is read as a trainer, from
`ICurrentUserService.TrainerId` ([ADR 0120](docs/adr/0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md)). Planning an occurrence changes two aggregates, the session and its trainer's
`TrainerCalendar`, and commits them in one transaction through `ISchedulingUnitOfWork`; when two
requests take the same slot at once, the calendar's row version lets exactly one through and the
other is answered a conflict. Describing a session is an edit of a copy the caller read, so each of
its four parts is changed under `If-Match` and answers the next `ETag`, the way a training is
edited ([ADR 0010](docs/adr/0010-declare-the-conditional-request-contract-in-the-document.md)).
Moving or removing an occurrence before anybody enrolls is such an edit too and carries `If-Match`;
planning and rescheduling one are actions and carry none. An enrollment period is entered in Brussels time, like an occurrence, and read back as two
instants. The price is the session's, not the training's: what a participant buys is a seat on
given days in a given place, so it varies with the season and the venue. It is an amount
excluding VAT with a Belgian rate, required to publish and frozen by the first enrollment
([ADR 0124](docs/adr/0124-price-a-session-not-a-training.md)). A training may suggest one: a new
session starts from it, asked of the Catalog once through `ITrainingIndicativePriceQuery`, and the
session's price is its own from then on
([ADR 0125](docs/adr/0125-start-a-session-from-the-price-its-training-suggests.md)). Publishing and unpublishing are actions on the session, as they are on a training, and
take no `If-Match`. A session is published only for a training on offer: the session asks for
itself through `ITrainingOffer`, a port beside it whose adapter passes the question to
`ITrainingOfferQuery`, another question the Catalog answers
([ADR 0119](docs/adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)),
and only while its enrollment has not closed: a period that opened already is accepted, one that
has closed is refused there and on any later change. It is unpublished only while nobody is enrolled. Each use case reads the clock once and hands the instant to the
domain ([ADR 0113](docs/adr/0113-hand-the-domain-the-present-instant-never-a-clock.md)).

The attendance use cases run once for both stacks, in `AttendanceChange`, behind the same
ownership guard as a session's (`OwnTrainingSessionChange`, ADR 0122): the sheet of somebody else's
session, or of an occurrence the session does not have, is not found. Opening a sheet is idempotent — a
sheet that exists, or one a racing request opened first, answers success — and a concurrent change
to a sheet answers a conflict. Only an active trainer writes; a suspended one still reads
([ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md),
[ADR 0149](docs/adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)).

Scheduling also answers what the Catalog does to a training, in consumers of its own that both
stacks share ([ADR 0118](docs/adr/0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)).
When a training leaves the catalog, published sessions with participants stay open for them
alone. Empty published sessions are canceled unless already over. Losing the trainer also
cancels sessions with participants unless already over. Reversible withdrawals preserve drafts.
Deletion or transfer releases the trainer's time and discards drafts without enrollment history.

The first enrollment prevents a return to draft, even if everyone later withdraws.
A final withdrawal cancels a legacy draft with enrollment history unless already over.
The participant can still read the session with the withdrawn enrollment
([ADR 0165](docs/adr/0165-preserve-a-session-after-its-first-enrollment.md)).
Each of these consumers decides through `TrainingSessionPlanningDomainService` and commits through
`ISchedulingUnitOfWork`. With the two that answer an erased account, one giving back its seats through
`EnrollmentDomainService` (ADR 0127) and the other deleting its answers to surveys (ADR 0220, ADR 0222), they are the only consumers allowed to commit, and only by
name.

Scheduling judges the minimum using the seats held at the close. If a member leaves at or
after the close before the worker runs, the session preserves a reached minimum before giving
the seat back. A settled period cannot be replaced and a session that has begun cannot go back
to draft ([ADR 0161](docs/adr/0161-preserve-the-enrollment-verdict-at-the-close.md)).
The worker cancels a session below its minimum only before its first occurrence starts. Enrollment
can close at that very start, in which case even an empty session stays published ([ADR 0123](docs/adr/0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md)). `EnrollmentSettlementWorker`, a hosted
service each host runs like the outbox's, polls on a timer and runs `EnrollmentSettlement`, which
asks the repository which sessions are due and lets the domain decide; two hosts racing for one
batch meet on the sessions' versions ([ADR 0121](docs/adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)).
Each poll first runs `MakeUpSettlement`, which gives back the places of the make-up proposals nobody
answered in time, in a scope and a save per host session, so that one that fails stops neither the
others nor the settlement ([ADR 0211](docs/adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)).
A second worker of the same shape reminds. A day before each occurrence of a published session,
`OccurrenceReminderWorker` runs `OccurrenceReminders`, which records one line per confirmed
enrollment and occurrence, a guest's booked class included (NOT-43), in a ledger and, unless the seat was taken within that last day and the
occurrence has not moved since, stages one fact beside it, in one save: the ledger's key is what keeps two hosts, or two polls, from reminding twice, and the outbox delivers each
participant's reminder with its own retries. The reminder reads the occurrence, the seat's way in
and the trainer's name when it is written, and writes nothing for a seat given back, a canceled
session or an occurrence moved since, which is owed a reminder of its new start
([ADR 0140](docs/adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)).
The day before a feedback survey closes, the same worker reminds whoever is invited and has not answered.
Its ledger records the survey and names nobody
([ADR 0221](docs/adr/0221-remind-of-a-survey-once-the-day-before-it-closes.md)).
The same worker stages an optional invitation to reconfirm attendance seven days before the first
class. A participant replies in **My enrollments**. The trainer sees replies and pending responses
under **Participants**. Only a new first class schedule triggers a fresh request. Silence preserves
the seat and the minimum count (ENR-59, NOT-34). The enrollment version prevents competing hosts
from staging two invitations. A consumer checks the revision again before emailing the holder.
A third worker settles attendance. `AttendanceSettlementWorker` runs `AttendanceSettlement`
on a timer. Seven days after an occurrence ends, the worker presumes delivery if its sheet
still has no outcome, even after cancellation. For a published session the worker can open
a missing sheet. Cancellation already opens sheets for occurrences that have begun.
The worker completes a published session once all occurrences have an outcome. Version
checks protect concurrent writes. A unique index allows only one sheet per occurrence
([ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md),
[ADR 0149](docs/adr/0149-build-the-attendance-sheet-on-three-ways-to-open-it.md)). Its polling
cadence and its batch size come from the `AttendanceSettlement` options section.
A trainer reads where their session stands as the model holds it, with no status invented for it:
the seats taken on site and remotely, whether anybody ever enrolled, whether the minimum was
settled, and whether the session is kept for its participants. A canceled session reads why and
when — the cause the trainer chose and their note, or the one the system recorded — so a
cancellation is never a status without a reason.

The read paths differ by design: the layered stack loads aggregates through repositories and maps
them, while the CQRS stack projects straight from its context's `DbContext` — `TrainingContext` or
`SchedulingDbContext` — into DTOs with `IQueryable` expressions. The Catalog's queries run under a
pipeline behavior that switches `TrainingContext`'s change tracking off and restores it afterwards;
Scheduling's, which that behavior does not reach, read without tracking on their own.

A handler is also the last link of the execution it belongs to. A command handler executes the
command it receives and never dispatches another, and a domain event handler — reacting inside the
transaction, before the commit — never dispatches one either: sending a command is a decision made
above the handler, by a controller today and perhaps by an integration event consumer or a
scheduler tomorrow ([ADR 0046](docs/adr/0046-refuse-the-empty-identifier-at-every-entry-point.md)
names them), which is why no handler holds `ICommandDispatcher` — nor `IMediator` or `ISender`,
the library door only the dispatch adapters may open (`NoCommandHandler_TakesADispatcher`,
`NoDomainEventHandler_TakesADispatcher`).

Both stacks share the public catalog’s read ports. `CatalogApplicationService`
and `SearchCatalogQueryHandler` both call `ITrainingSearchQuery`, because what usually separates
the two stacks is how each drives the write model — and that search reads a read model the write
model has nothing to say about
([ADR 0059](docs/adr/0059-give-the-search-index-a-body-and-a-query-surface.md)). The catalog's
reading of one training arrives at `ICatalogDetailQuery` from both stacks for the same reason,
and that port is where the interesting decision lives rather than in either host: the index says
whether a visitor may see the training, and the write model says what it is
([ADR 0062](docs/adr/0062-let-the-proxy-forward-one-family-of-paths-without-a-token.md)).

---

## How it works

### Results instead of exceptions

`Result` and `Result<T>` expose no `IsSuccess` and no `Value`: the only way to read one is through
a member that handles the failure or carries it on — `Match` and `Switch`, their `Async` forms,
`Bind` to chain a step that may refuse in turn, and `Tap` and `TapError` to act on one outcome and
pass the result on — so an unchecked failure cannot slip through. Errors
accumulate in an `ErrorCollection`, which is how a single request can report every invalid field at
once rather than the first one.

A variable that holds one says so in its name: `result`, or a name ending in `Result` that says what
was asked, such as `erasureResult` — never a participle such as `changed`, which reads as a fact
where the variable may hold a refusal. A `var` leaves the name as the only place a reader learns
what the variable holds, so the architecture suite binds the sources to check it
([ADR 0131](docs/adr/0131-say-result-in-the-name-of-a-variable-that-holds-one.md)).

Each error carries a code, and a code belongs to whoever raises it. The kernel declares only the
four that belong to nobody; everything else is declared beside the aggregate whose invariant was
broken, and carries that aggregate's name.

| Holder | Codes |
|---|---|
| `ErrorCodes` (kernel) | `Unspecified`, `NotFound`, `ConcurrencyConflict`, `Validation` |
| `TrainingErrorCodes` | `Training.InvalidTitle`, `Training.DuplicateTitle`, `Training.InvalidDescription`, `Training.InvalidPrerequisites`, `Training.InvalidAcquiredSkills`, `Training.InvalidTopic`, `Training.Incomplete`, `Training.CatalogFull`, `Training.TransferToSelf`, `Training.RecipientCatalogFull`, `Training.UnknownRecipient`, `Training.AlreadyPublished`, `Training.AlreadyUnpublished`, `Training.TrainerSuspended`, `Training.RecipientSuspended`, `Training.TrainerUnverified`, `Training.RecipientUnverified`, `Training.AlreadyWithheld`, `Training.NotWithheld`, `Training.Withheld`, `Training.StillPublished`, `Training.WithholdingReasonEmpty`, `Training.WithholdingReasonTooLong`, `Training.InvalidIndicativePrice`, `Training.UnknownVatRate` |
| `TrainerErrorCodes` | `Trainer.InvalidEmail`, `Trainer.InvalidFirstname`, `Trainer.InvalidLastname`, `Trainer.BioEmpty`, `Trainer.BioExceeds500Characters`, `Trainer.PhotoEmpty`, `Trainer.PhotoTooLarge`, `Trainer.PhotoFormatNotSupported`, `Trainer.PhotoContentMismatch`, `Trainer.PhotoUnreadable`, `Trainer.AlreadySuspended`, `Trainer.NotSuspended`, `Trainer.SuspensionReasonEmpty`, `Trainer.SuspensionReasonTooLong` |
| `TrainingSessionErrorCodes` | `TrainingSession.OccurrenceBegun`, `TrainingSession.TrainerSettled`, `TrainingSession.AlreadyInvited`, `TrainingSession.LastOccurrence`, `TrainingSession.InvalidVenueChangeReason`, `TrainingSession.VenueUnchanged`, `TrainingSession.NoVenueToChange`, `TrainingSession.VenueChangeTooLate`, `TrainingSession.OccurrenceAwaitsNewDate`, `TrainingSession.CommitmentConflict`, `TrainingSession.TravelWarning`, `TrainingSession.InvalidRoomCode`, `TrainingSession.RoomUnavailable`, `TrainingSession.InvalidReplacement`, `TrainingSession.HeldByAColleague`, `TrainingSession.OccurrenceEndsBeforeItStarts`, `TrainingSession.OccurrenceEndsAfterMidnight`, `TrainingSession.OccurrenceDayUnavailable`, `TrainingSession.InvalidRepetition`, `TrainingSession.LocalTimeDoesNotExist`, `TrainingSession.LocalTimeIsAmbiguous`, `TrainingSession.OccurrenceInThePast`, `TrainingSession.OccurrencesOverlap`, `TrainingSession.DuplicateOccurrence`, `TrainingSession.UnknownOccurrence`, `TrainingSession.NoOccurrence`, `TrainingSession.NoDelivery`, `TrainingSession.NoEnrollmentPeriod`, `TrainingSession.EnrollmentClosesBeforeItOpens`, `TrainingSession.EnrollmentClosesAfterFirstOccurrence`, `TrainingSession.EnrollmentAlreadyClosed`, `TrainingSession.InvalidPrice`, `TrainingSession.UnknownVatRate`, `TrainingSession.NoPrice`, `TrainingSession.PriceFrozen`, `TrainingSession.UnknownCancellationCause`, `TrainingSession.InvalidCancellationNote`, `TrainingSession.NoMinimumParticipants`, `TrainingSession.InvalidCapacity`, `TrainingSession.InvalidMinimumParticipants`, `TrainingSession.MinimumAboveCapacity`, `TrainingSession.GuestsLeaveTooFewSeats`, `TrainingSession.InvalidAddress`, `TrainingSession.InvalidVenueName`, `TrainingSession.InvalidInstructions`, `TrainingSession.InvalidRemoteAccessUrl`, `TrainingSession.InvalidDelivery`, `TrainingSession.UnknownDeliveryMode`, `TrainingSession.UnknownSeat`, `TrainingSession.InvalidRescheduleNote`, `TrainingSession.NotDraft`, `TrainingSession.NotPublished`, `TrainingSession.Canceled`, `TrainingSession.Completed`, `TrainingSession.AlreadyOver`, `TrainingSession.AlreadyStarted`, `TrainingSession.TrainingWithdrawn`, `TrainingSession.TrainingNotOnOffer`, `TrainingSession.HasParticipants`, `TrainingSession.EnrollmentHasBegun`, `TrainingSession.ScheduleFrozen`, `TrainingSession.DeliveryFrozen`, `TrainingSession.EnrollmentPeriodFrozen`, `TrainingSession.MinimumParticipantsFrozen`, `TrainingSession.CapacityBelowOccupancy`, `TrainingSession.RescheduleNoticeTooShort`, `TrainingSession.OccurrenceAlreadyOver`, `TrainingSession.RescheduleMovesNothing`, `TrainingSession.RescheduleChangesDuration`, `TrainingSession.UnknownRescheduleReason`, `TrainingSession.EnrollmentNotOpen`, `TrainingSession.EnrollmentClosed`, `TrainingSession.SeatNotOffered`, `TrainingSession.SeatsExhausted`, `TrainingSession.RoomAvailable`, `TrainingSession.OfferExpired`, `TrainingSession.LateAdmissionUnavailable`, `TrainingSession.WaitingPriority`, `TrainingSession.NobodyWaiting`, `TrainingSession.SeatsHeldForPriority`, `TrainingSession.NoSeatToRelease`, `TrainingSession.OccurrenceStarted`, `TrainingSession.SeatChangeTooLate` |
| `TrainerCalendarErrorCodes` | `TrainerCalendar.Overlap`, `TrainerCalendar.AlreadyReserved`, `TrainerCalendar.Unavailable`, `TrainerCalendar.InsufficientTravelTime`, `TrainerCalendar.InvalidUnavailability` |
| `EnrollmentErrorCodes` | `Enrollment.OfferChanged`, `Enrollment.InvalidTransfer`, `Enrollment.InvalidDocument`, `Enrollment.InvalidReprimand`, `Enrollment.InvalidReprimandSeverity`, `Enrollment.ReprimandsRequired`, `Enrollment.SessionNotStarted`, `Enrollment.SessionOver`, `Enrollment.NotAuthorized`, `Enrollment.NotExcluded`, `Enrollment.InvalidMotive`, `Enrollment.InvalidExplanation`, `Enrollment.RefusedByTheTrainer`, `Enrollment.AlreadyEnrolled`, `Enrollment.OwnSession`, `Enrollment.UnverifiedParticipant`, `Enrollment.NotActive`, `Enrollment.ReconfirmationUnavailable`, `Enrollment.ReconfirmationOutdated`, `Enrollment.SessionStarted`, `Enrollment.SessionNotCanceled`, `Enrollment.SeatUnchanged`, `Enrollment.OccurrenceDeclined`, `Enrollment.ProposalChanged`, `Enrollment.NothingToDecline`, `Enrollment.DeclineTooLate`, `Enrollment.InvalidBreak`, `Enrollment.BreakAlreadyOpen`, `Enrollment.BreakChanged`, `Enrollment.OnBreak`, `Enrollment.InvalidAgreedTitle`, `Enrollment.PrerequisitesNotConfirmed`, `Enrollment.PrerequisitesChanged`, `Enrollment.InvalidPrerequisites`, `Enrollment.UnknownAccommodationNeed`, `Enrollment.NoAccommodationNeed`, `Enrollment.AccommodationConsentRequired`, `Enrollment.NothingToAccommodate`, `Enrollment.RefundNoLongerDue` |
| `AttendanceSheetErrorCodes` | `AttendanceSheet.InvalidTaughtMinutes`, `AttendanceSheet.TeachingAlreadyRecorded`, `AttendanceSheet.TeachingRecordChanged`, `AttendanceSheet.UnknownOccurrence`, `AttendanceSheet.DayNotHeld`, `AttendanceSheet.NotInterrupted`, `AttendanceSheet.NotStarted`, `AttendanceSheet.NotOver`, `AttendanceSheet.AlreadyHasOutcome`, `AttendanceSheet.NotYetPresumable`, `AttendanceSheet.UnknownParticipant`, `AttendanceSheet.UnknownMark`, `AttendanceSheet.UnknownCause`, `AttendanceSheet.InvalidOutcome`, `AttendanceSheet.InvalidScore`, `AttendanceSheet.MissingComment`, `AttendanceSheet.InvalidMotive`, `AttendanceSheet.EvaluationClosed`, `AttendanceSheet.AttendanceRequired`, `AttendanceSheet.RecordingClosed`, `AttendanceSheet.InvalidCorrection`, `AttendanceSheet.InvalidCorrectionReason`, `AttendanceSheet.MarkLocked`, `AttendanceSheet.InvalidObservation`, `AttendanceSheet.MarkRequired`, `AttendanceSheet.InvalidReview`, `AttendanceSheet.ReviewClosed`, `AttendanceSheet.InvalidAttendanceTime`, `AttendanceSheet.GuestNotEvaluated` |
| `MakeUpErrorCodes` | `MakeUp.NotAnAbsence`, `MakeUp.AbsenceNotReported`, `MakeUp.TooLate`, `MakeUp.AlreadyOpen`, `MakeUp.AlreadyMadeUp`, `MakeUp.InvalidHost`, `MakeUp.PlaceAlreadyHeld`, `MakeUp.Changed`, `MakeUp.ProposalExpired`, `MakeUp.ClassStarted`, `MakeUp.NoProposalLeft` |
| `EnrollmentErrorCodes` (absence reports) | `Enrollment.InvalidAbsence` |
| `FeedbackSurveyErrorCodes` | `FeedbackSurvey.Closed`, `FeedbackSurvey.NotInvited`, `FeedbackSurvey.SessionNotCompleted`, `FeedbackSurvey.NoAnswers` |
| `FeedbackAnswerErrorCodes` | `FeedbackAnswer.InvalidRating`, `FeedbackAnswer.CommentTooLong`, `FeedbackAnswer.NotRated`, `FeedbackAnswer.Suspended`, `FeedbackAnswer.Removed`, `FeedbackAnswer.UnknownGround`, `FeedbackAnswer.CommentKept`, `FeedbackAnswer.UnknownDecision`, `FeedbackAnswer.ReportAlreadyDecided` |
| `AuthorSearchErrorCodes` | `AuthorSearch.InvalidReason`, `AuthorSearch.CommentNotRemoved`, `AuthorSearch.AuthorForgotten` |
| `RoomClosureErrorCodes` | `RoomClosure.InvalidRooms`, `RoomClosure.InvalidPeriod`, `RoomClosure.InvalidReason`, `RoomClosure.AlreadyOver`, `RoomClosure.AlreadyLifted`, `RoomClosure.RoomClosed` |
| `OutboxErrorCodes` | `Outbox.NotPoison` |

`Validation` is the one the kernel declares for somebody else: the FluentValidation pipeline of the
CQRS stack answers with it, and nothing in the domain ever does (ADR 0016).

`OutboxErrorCodes` is the one holder that names no aggregate, and the exception is argued rather
than an oversight: the outbox is the platform's own table, so the refusal is about a row's delivery
state and there is no aggregate to own it. It still carries a prefix, because the point of ADR 0015
is that two owners never collide (ADR 0061).

`ErrorCode` is a value object over a string. The set is open — any holder can declare one — so
`ErrorVocabularyRules` keeps it honest: nothing constructs a code at a call site, every code is
declared on a `*ErrorCodes` holder, and no two share a value. The table above is compared with the
holders on every build, in both directions, since a published vocabulary missing a code is a client
unable to branch on it (ADR 0015, ADR 0038).

### Turning input into domain concepts

Because aggregates only accept value objects, something has to build them. That is the
application layer's job, done once for both stacks in each context's `Factories/` folder:
`TrainerProfileFactory` and `TrainingDetailsFactory` in `TrainingHub.Shared.Catalog.Application`,
`DeliveryConfigurationFactory`, `SessionCancellationFactory`, `StartingPriceFactory` and
`RequestedReschedule` in `TrainingHub.Shared.Scheduling.Application`. They validate every field, accumulate all errors in a
single pass — a training's topic names resolved against the closed set — and either return the
value objects or the complete list of what was wrong.

### Turning domain concepts back into output

The reverse direction is written once too, in each context's `Projections/` folder. Each way of
reading an aggregate is a single `Expression<Func<TAggregate, TDto>>` — a trainer read by its owner
and by the administration has one for each — consumed two ways: the CQRS
query handlers hand it to EF Core, which folds it into the `SELECT` list so no aggregate is ever
materialized, while the layered application services call the same expression compiled once into
a delegate. A reading that names people from their accounts — a session's roster and an occurrence's
attendance sheet — cannot be one expression, since the names live in another store: the CQRS stack
loads the rows without tracking and the layered stack through its repositories, and both share one
asynchronous projection instead
(`SessionParticipantProjections.ToParticipantsAsync`, `AttendanceSheetProjections.ToDtoAsync`).

The expression is the source and the delegate the derivative, never the reverse — an expression
can always be compiled, a compiled delegate can never be translated to SQL. The two stacks used
to hold their own copy of the mapping, so a field added to a DTO could reach one of them and stay
silently `null` on the other. The price of the arrangement is that the mapping must remain
EF-translatable, which is stricter than C#: null-conditional access is the usual casualty, and
the trainer's bio is read through a ternary for that reason.

### Domain events and the unit of work

Events are raised inside aggregates and dispatched by an EF Core interceptor **during**
`SaveChanges`, before anything is written. Handlers that stage further changes — deleting a
trainer's trainings, for instance — therefore take part in the same implicit transaction, and a
single commit persists the whole outcome.

```mermaid
sequenceDiagram
    participant App as Application layer
    participant Agg as Aggregate
    participant UoW as UnitOfWork
    participant Int as DomainEventInterceptor
    participant Med as Mediator
    participant H as Domain event handlers
    participant DB as SQL Server

    App->>Agg: behavior method
    Agg->>Agg: raise domain event
    App->>UoW: SaveChangesAsync
    UoW->>Int: SavingChangesAsync
    loop until no aggregate holds an event
        Int->>Int: collect and clear events from tracked aggregates
        Int->>Med: publish each event
        Med->>H: handle
        H-->>Int: may stage further changes,<br/>including outbox rows
    end
    Int-->>UoW: continue
    UoW->>DB: single transaction, one commit:<br/>state change + outbox rows
```

The loop matters: a handler may itself change an aggregate that raises new events, and draining
continues until none is left.

That transaction is exactly right for a handler that only stages further changes, and wrong for one
that leaves the process — which is why no handler leaves the process anymore. The split is recorded
in [ADR 0002](docs/adr/0002-keep-domain-reactions-in-the-transaction-and-deliver-integration-events-through-an-outbox.md):
**domain reactions** (the cascade delete, the audit line) stay in the transaction, and
**integration events** go through a transactional outbox, whose message design is recorded in
[ADR 0024](docs/adr/0024-publish-facts-not-intents-and-version-them-in-the-envelope.md).

A handler crossing the boundary now translates the domain event into a primitives-only fact —
`TrainerCreatedIntegrationEvent`, not `WelcomeEmailRequested` — and hands it to
`IIntegrationEventPublisher<TUnitOfWork>`. The outbox implementation serializes it into an
`OutboxMessage` row staged in the **same context** the save is flowing through, so the diagram above already
tells the whole story: the fact commits with the state change that justified it, or dies with it.
Each context stages its facts in an outbox of its own, mapped by its own context in its own schema:
the Catalog's in the default schema, Scheduling's in `scheduling`. A handler names the unit of work
whose save commits the fact, `IIntegrationEventPublisher<IUnitOfWork>` for the Catalog and
`IIntegrationEventPublisher<ISchedulingUnitOfWork>` for Scheduling, and each outbox is drained by a
worker of its own
([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)).
The write side is proven from the change tracker up to a lost optimistic-concurrency race
(`OutboxTests`), and each envelope carries a stable name and version resolved through an explicit
registry, a version-7 GUID the delivery ledger dedups on, and the `Attempts`/`Error` columns
the retry policy below reads.

**Delivery** is the other half (ADR 0025). Each host runs an `OutboxDeliveryWorker<TContext>` per
outbox, a hosted service that polls its context's table, claims the oldest unprocessed row in a single
`UPDATE … OUTPUT` under `READPAST` and a database lease — two hosts over one table are competing
consumers, safely — and hands each fact to each of its consumers independently, through an
explicit dispatcher that isolates every consumer from its neighbors' failures. The consumers of each
message run in a scope of their own, apart from the session that records the outcome, so a lost
concurrency race costs its own message one attempt and holds back no other. Its routing switch
has no default arm: `IntegrationEvent` is a closed record, so a fact added without a route is a
build error rather than a worker's exception (ADR 0102). Each success lands
in a per-consumer delivery ledger (`OutboxMessageConsumer`), so a retry re-runs only the consumers
still owed — a failing neighbor cannot replay a delivered welcome email (ADR 0034). The message
is stamped `ProcessedOnUtc` when every consumer has settled; a failed pass records its reasons on
the envelope, counts one attempt, and books the next try one doubling further out — 30 s, then 60,
then 120 — so a downstream outage is ridden out rather than burned through (ADR 0033). A message
whose budget in `OutboxOptions.MaxAttempts` is spent is poison: kept, no longer claimed, its last
error beside it, announced once at Error in the log — and its ledger shows the operator exactly
which consumers are owed. An administrator reads that backlog at `GET /Administration/Outbox/poison`
and hands one row back to the worker with `POST …/requeue`, which gives it a fresh budget and leaves
the ledger untouched, so the retry runs only what is still owed
([ADR 0061](docs/adr/0061-give-the-poison-a-url-and-an-operator-a-way-back-in.md)). One surface
covers every outbox: the list merges them in one delivery order, and a requeue finds its message in
whichever holds it (ADR 0132). Delivered rows
older than `OutboxOptions.RetentionPeriod` are swept after each drain, their ledger rows cascading
with them — poison never is. Delivery is
at-least-once and eventual by a few seconds; the ledger dedups by the envelope's id, and the
residual lapsed-lease window is narrowed to the consumers not yet settled. A row is claimed only
when it is about to be delivered, its lease is renewed while its consumers run, and a worker whose
row another has claimed records nothing
([ADR 0228](docs/adr/0228-claim-a-message-when-delivering-it-and-keep-the-claim-until-its-outcome.md)).

### A write, end to end

```mermaid
sequenceDiagram
    participant C as Client
    participant Ctrl as Controller
    participant V as ValidationPipelineBehavior
    participant Hdl as Command handler
    participant F as Value-object factory
    participant Agg as Aggregate
    participant Repo as Repository
    participant UoW as UnitOfWork

    C->>Ctrl: PUT with JSON body
    Ctrl->>V: dispatch command
    V->>V: run FluentValidation rules
    V->>Hdl: handle
    Hdl->>Repo: load aggregate
    Hdl->>F: build value objects from primitives
    F-->>Hdl: Result — value objects or accumulated errors
    Hdl->>Agg: behavior method
    Agg-->>Hdl: Result — the change, or the rule it broke
    opt the behavior succeeded
        Hdl->>Repo: Update
        Hdl->>UoW: SaveChangesAsync
    end
    Hdl-->>Ctrl: Result
    Ctrl->>Ctrl: on success, read back through a query
    Ctrl-->>C: 200, or a status derived from the error code
```

The CQRS pipeline enforces one rule beyond validation itself: **every command must declare a
validator**, even an empty one, or dispatch fails loudly rather than silently skipping checks.
The layered stack has no validation pipeline: beside the annotations of the contracts both hosts
share, answered at model binding (ADR 0043, ADR 0046), its guards are the value objects and the
factories above.

The host registers the Mediator behaviors from `DDDWithCqrs.Catalog.Infrastructure` for both
contexts. `NoTrackingDuringQueryExecutionBehavior` changes tracking only on `TrainingContext`.
Scheduling queries project the data they need or request no tracking explicitly.

**A rejected command answers like every other failure.** `ValidationPipelineBehavior` returns a
failed `Result` carrying `ErrorCodes.Validation` rather than throwing, so the rejection leaves
through the single place a business failure becomes a body and is published under `domainErrors`.
It used to throw, and the same endpoint then published two error shapes depending on which rule the
caller broke — a malformed email as a field map, a bio too long as domain codes. Queries still throw:
they answer with the data they read and have no failed state to return, so their validators — the
identifier guards among them — remain the one path into `ValidationExceptionHandler`. See
[ADR 0016](docs/adr/0016-let-a-rejected-command-fail-like-every-other-command.md).

### Room reservations

For onsite and hybrid delivery, the optional `roomCode` identifies a physical room across
TrainingHub. Use a distinct code for each room, even when two buildings use the same local
room number. For example, `LIEGE-A` and `NAMUR-A` are different rooms. Keep the same code
when editing an address. A place without a code continues to work without a booking check.

Publication reserves all dated occurrences together. A move checks availability before
releasing the old slot. Two trainers can use the same room in succession at 11:00, but a
10:30 start conflicts with a class ending at 11:00 (SES-28).

The administration can close rooms for whole days. A closed room refuses new bookings, and the
classes already there stay until somebody moves or cancels them. Their trainers are told
([ADR 0205](docs/adr/0205-close-a-room-without-moving-the-classes-already-booked-in-it.md), SES-30 to SES-34).

### Optimistic concurrency

Every aggregate root carries a `RowVersion`, declared once for all of them in
`AggregateRootTypeConfiguration` and mapped to a SQL Server `rowversion` that the server bumps on
every update. EF Core adds it to the `WHERE` clause of `UPDATE` and `DELETE`, so a statement that
matches no row means somebody else got there first.

A store-side token alone would not prevent the case that matters — two users editing from forms
loaded at different times — because each request reloads the aggregate and would compare an
already-current token. When trainers read their own profile, an individual training they own
or a session they teach, the API returns the version as an `ETag`. For a conditional edit,
the client sends that tag back as `If-Match`. The application compares it with the version it
just loaded. A successful conditional edit returns the updated representation and its `ETag`
for the next edit.

```mermaid
sequenceDiagram
    participant A as User A
    participant B as User B
    participant Api as API
    participant DB as SQL Server

    A->>Api: GET /Training/{id}
    Api-->>A: 200 + ETag "v1"
    B->>Api: GET /Training/{id}
    Api-->>B: 200 + ETag "v1"

    A->>Api: PUT If-Match "v1"
    Api->>DB: UPDATE ... WHERE RowVersion = v1
    DB-->>Api: 1 row
    Api-->>A: 200 + ETag "v2"

    B->>Api: PUT If-Match "v1"
    Api->>Api: loaded version is v2, expected v1
    Api-->>B: 412 Precondition Failed
```

Both guards are kept and layered: the comparison catches the cross-request case the store cannot
see, and the database token settles the race two concurrent requests can still lose between that
check and the update. `DbUpdateConcurrencyException` is translated by
`SaveChangesAsUnitOfWorkAsync`, the save every unit of work makes, into a storage-agnostic `ConcurrencyConflictException`, so the application layer never learns that EF
Core or SQL Server are involved, and both paths surface the same `ConcurrencyConflict` error.

On a conditional edit, a missing or invalid `If-Match` answers **428 Precondition Required**.
The header must carry a single strong tag. A weak validator or `*` cannot identify the
version the caller read. A stale tag answers **412 Precondition Failed**.

On writes without a version precondition, a competing save answers **409 Conflict**.
Examples include creating, publishing, unpublishing, transferring or deleting a training,
as well as moderation, photo changes and the Catalog part of account erasure.
Both hosts handle an uncaught `ConcurrencyConflictException` before their general 500
handler and return a problem document carrying `ConcurrencyConflict`.
A conditional edit still returns `412` if another
request wins the race after the version check. See [ADR 0164](docs/adr/0164-distinguish-a-lost-write-from-a-failed-precondition.md).

No action is retried on its own, with one exception. A withdrawal that lost its save only because
the reminder worker recorded an invitation to confirm attendance is saved once more. Anything else
that changed meanwhile still answers `409` (ENR-108,
[ADR 0209](docs/adr/0209-save-a-withdrawal-once-more-past-the-invitation-to-confirm.md)).

Both ends of that exchange are **declared in the OpenAPI document** — `If-Match` as a bound
`[FromHeader]` parameter and `ETag` as a response header written in by a transformer.
`OpenApiDocumentTest` checks the GET and PUT headers for `/Training/{trainingId}` on both hosts.
When the API read `If-Match` directly from `Request.Headers`, the generated client had no
parameter for it and every edit from the front end came back 428. See
[ADR 0010](docs/adr/0010-declare-the-conditional-request-contract-in-the-document.md).

### Repositories, unit of work and specifications

Repositories return aggregates and only stage changes; nothing is written until
`IUnitOfWork.SaveChangesAsync` runs, which is the single commit point. That save also translates
SQL Server's duplicate-key errors into `UniqueConstraintViolationException`, letting
the application turn a lost uniqueness race into an ordinary business failure without depending
on the provider.

**Each bounded context commits through a unit of work of its own**
([ADR 0114](docs/adr/0114-give-each-bounded-context-a-persistence-of-its-own.md)). A host serves
every context, so one scope holds a session per context, and the kernel's `IUnitOfWork` is the
Catalog's. A Scheduling use case asks for `ISchedulingUnitOfWork` — the same contract, under the
name that says which session is saved — and for `ITrainingSessionRepository`,
`ITrainerCalendarRepository`, `IEnrollmentRepository`, `IAttendanceSheetRepository`, `IFeedbackSurveyRepository`, `IFeedbackAnswerRepository`, `IRemovedAnswerRepository`, `IFeedbackRightRepository`, `IAuthorSearchRepository`, `IMakeUpRepository` and `IRoomClosureRepository`, declared beside their aggregates. Both units of work make the same
save, `SaveChangesAsUnitOfWorkAsync`, so a lost race and a duplicate key leave every context as the
same two exceptions.

**A specification names a business rule, or it does not exist** (ADR 0028). Each one lives in the
domain, beside the aggregate it speaks about, and answers two ways from a single statement:
`IsSatisfiedBy` in memory for a decision, `Criteria` as an expression for the repository
implementation that has to ask the database. `TrainingOwnedBySpecification` says who a training
answers to — worn by the aggregate as `Training.IsOwnedBy` — and
`TrainingTitleExistsForTrainerSpecification` is the data half of the uniqueness invariant the
`Training` aggregate enforces, and `TrainingCountsTowardTheQuotaSpecification` says which trainings
count toward a trainer's catalog limit. `TrainingIsWithheldSpecification` identifies the administrative
withholding that restricts the owner's lifecycle operations and that Scheduling may ask about without
learning the reason.

In Scheduling, `EnrollmentHasDeclinedOrIsOnBreakForSpecification`
names the rule shared by attendance sheets, absence reports and accommodation requests: a declined
occurrence or an approved participation break removes the expectation of attendance, without
necessarily releasing the seat (ADRs 0196 and 0199). These decisions evaluate it in memory only.
What specifications are **not** here is a query DSL: they carry no
ordering and no paging (ADR 0001), repository contracts expose named questions rather than
specification-taking members, and the CQRS readers never touch one — their queries are SQL shaped
for a screen, and four architecture rules hold each of those lines.

A named question may now carry **named criteria** — the administrative listings filter by a state
and by a term (ADR 0055)
— and that is exactly where the fourth rule sits. A status is a value the adapter interprets; an
`Expression<Func<T, bool>>` is a query the caller wrote, and refusing the bare shape is what keeps
the line at *named criteria* from being the line at *anything*.

---

## Persistence

EF Core maps the model without letting persistence concerns leak into it:

- **Each bounded context has a context, a schema and a ledger of migrations of its own, in one
  database** ([ADR 0114](docs/adr/0114-give-each-bounded-context-a-persistence-of-its-own.md)).
  `SchedulingDbContext` maps the Scheduling aggregates, the ledger of its reminders and an outbox of
  its own into the `scheduling` schema, and keeps `scheduling.__EFMigrationsHistory` there
  ([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)). `TrainingContext`,
  the Catalog's, keeps its tables — its own outbox's included — in the default schema, and its history in the default history table, beside
  Identity's. Every context binds
  the same connection string, which is what keeps a transaction over two of them local, and no
  foreign key leaves a schema: a session names its training and its trainer by value.
- **A value object is persisted by its shape** (ADR 0032). One scalar converts on its column
  (`TrainingDescription`, `TrainingPrerequisites`, `AcquiredSkills`), unless a query has to look
  inside it — `TrainingTitle` is a complex property of one member, so a substring search translates
  (ADR 0060); several scalars — or an optional value — flatten as a complex property in the owner's
  table (`Name`, `Email`, `Bio` and `TrainerPhoto` on `Trainer`); a collection is a complex
  collection in a JSON column (`Topics` on `Training`), never an owned entity — an owned row has an
  identity, and the shared `Topic` instances collided on it until topics silently went missing
  (ADR 0107).
- **Scheduling uses complex properties and JSON complex collections when validation survives**
  ([ADR 0193](docs/adr/0193-map-scheduling-values-as-complex-types-when-their-rules-survive.md)).
  Agreed titles and minimum participant counts retain their columns. Seat changes and calendar
  intervals retain their JSON arrays. Closed choices keep their domain names.
- **Nested values that need their factories keep their JSON documents**
  ([ADR 0115](docs/adr/0115-store-a-value-object-made-of-value-objects-as-a-document.md)). EF Core
  builds a complex type from scalars, and a `DeliveryConfiguration` is built from a place, its
  capacity and a remote room. So its column holds a document written from a storage shape the mapping
  declares — never the domain type itself — and reading it goes back through every factory: a
  stored delivery the domain refuses fails the read and names its column. The history of an
  occurrence's reschedules, the commitments of a trainer's calendar, a session's cancellation,
  and an attendance sheet's entries and its outcome are
  stored the same way; what is flat stays columns — an occurrence's start and end, and the occurrence's on
  its sheet, an enrollment period, the seats taken in the session and on each
  occurrence.
- **An aggregate is saved as one unit of concurrency.** A `TrainingSession` is read with its
  occurrences, always, and `Update` marks the session's own row modified whatever part changed, so
  its row version is checked even when only an occurrence moved. The tracker does the rest: an
  occurrence it has never seen is inserted, one that left the session is deleted.
- **An aggregate's own identifier converts to `Guid`** through a converter declared once in
  `AggregateRootTypeConfiguration`, alongside the key, the audit columns and the concurrency
  token — so a new aggregate inherits all of it. An identifier it holds of another aggregate is
  converted in its own configuration.
- **Title uniqueness is a unique index** on `(TrainerId, Title)`, declared by the model through
  the title's complex property (ADR 0099). An application-level pre-check gives a clean error
  message; only the index makes the rule hold under concurrency.
- **The `DomainEvents` collection is ignored**, so a domain concern never reaches a column.

The Catalog's migrations, applied through `TrainingContext`:

| Migration | What it does |
|---|---|
| `InitialCreate` | `Trainer`, `Training`, `TrainingTopic` |
| `AddUniqueTrainingTitlePerTrainer` | Unique index on `(TrainerId, Title)` |
| `MakeTrainerBioOptional` | `Bio` becomes nullable, with a data fix for existing rows |
| `RenameTrainerEmailToContactEmail` | Renames the column, preserving data |
| `AddAggregateRowVersion` | Adds the `rowversion` column to both aggregates |
| `UseFullTimestampPrecision` | `CreatedOn` / `ModifiedOn` go from `datetime2(2)` to `datetime2(7)` |
| `AddTrainerPhoto` | `PhotoId`, `PhotoContentType`, `PhotoByteSize` on `Trainer` |
| `AddOutbox` | The `OutboxMessage` table the integration events travel through |
| `AddOutboxLease` | Lease columns on `OutboxMessage`, so one worker delivers at a time |
| `AddOutboxBackoffAndRetention` | `NextAttemptOnUtc` and the delivered-rows index: the retry schedule, and the sweep's seek |
| `AddOutboxConsumerLedger` | The per-consumer delivery ledger: which consumers a message has reached, riding the envelope's lifecycle by cascade |
| `AddLifecycleStatuses` | `Status` on both aggregates: a training is published or not, a trainer is in good standing or not |
| `AddModerationReasons` | `SuspensionReason` on `Trainer` and `WithholdingReason` on `Training`: a reasoned state is written with its reason |
| `AddTrainingSearchIndex` | The search index's own two tables — an entry per training, a row per token — with the term-leading index a search seeks through |
| `AddOutboxRequeue` | `RequeuedOnUtc` on `OutboxMessage`: when an operator last put a poisoned message back in line |
| `AddTrainerPhotoSanitization` | `PhotoSanitizedOnUtc` on `Trainer`: when the stored portrait was stripped of its metadata, null for one stored before |
| `AddTrainingSearchTopics` | The search index's topic table, with the index a browse by topic seeks through |
| `AddSearchEntryCreatedOn` | `CreatedOnUtc` on the search entry, backfilled, and the index the newest-first order reads |
| `ReadTheCatalogFromASnapshot` | Turns `READ_COMMITTED_SNAPSHOT` on, so a reader can no longer be a deadlock victim |
| `AddOutboxTraceParent` | `TraceParent` on `OutboxMessage`: the producer's trace context, carried to every delivery |
| `DeclareTheUniqueTitleIndex` | Nothing in the schema: the model declares the unique title index the database already had |
| `StoreTopicsAsAValueCollection` | `Topics` becomes a JSON column on `Training`, copied from `TrainingTopic` by hand-written SQL before the table is dropped |
| `SuggestAnIndicativePrice` | `IndicativePriceExcludingVat` and `IndicativeVatRate` on `Training`, null when it suggests no price |
| `OneTrainerPerAccount` | A unique index on `Trainer.UserId`: one trainer per account, settled by the database when two requests race |
| `DeclareTheTitlesCollation` | The case-insensitive collation of `Training.Title`, declared rather than inherited from the server, with the unique title index rebuilt around it ([ADR 0154](docs/adr/0154-compare-a-trainings-title-without-regard-to-case-in-the-database-too.md)) |
| `KeepUnfinishedTrainingsAsDrafts` | `Unpublished` becomes `Draft`; `Description`, `Prerequisites` and `AcquiredSkills` on `Training` accept null; `FirstPublishedOn` is added, filled with the creation of every training stored before, and replaces `CreatedOnUtc` on the search entry ([ADR 0226](docs/adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)) |

Scheduling's migrations, applied through `SchedulingDbContext` into the `scheduling` schema:

| Migration | What it does |
|---|---|
| `CreateSchedulingSchema` | The `scheduling` schema with `TrainingSession`, `TrainingOccurrence` and `TrainerCalendar` |
| `KeepASessionForItsParticipants` | `KeptForItsParticipants` on `TrainingSession`, and the indexes on its training and its trainer |
| `SettleEnrollmentOnceAtItsClose` | `EnrollmentSettled` on `TrainingSession`, with the index the settlement seeks through |
| `RecordWhyASessionWasCanceled` | `Cancellation` on `TrainingSession`: the cause, the instant, the author and the note as one document |
| `PriceASession` | `PriceExcludingVat` and `VatRate` on `TrainingSession` |
| `EnrollMembersInSessions` | The `Enrollment` table, with a filtered unique index: one confirmed enrollment per member and session |
| `StageSchedulingFactsInItsOwnOutbox` | Scheduling's own `OutboxMessage` and `OutboxMessageConsumer` tables, with the indexes the delivery and the sweep seek through ([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)) |
| `RecordEnrollmentRefusals` | Adds the refusal instant, motive and explanation to an enrollment. The unique index still covers only confirmed seats. |
| `ConfirmTrainerReplacement` | Track invitations, assigned trainers and postponements on existing occurrences (ADR 0183). |
| `ProtectTrainerAvailability` | Add private periods to each trainer calendar and recover the physical address of existing commitments from the sessions. |
| `CancelEnrollmentsWithTheirSession` | `CanceledAt` on `Enrollment`, and a data fix: the confirmed enrollments of a session already canceled become `Canceled` at its cancellation instant ([ADR 0135](docs/adr/0135-cancel-the-enrollments-with-their-session.md)) |
| `RecordOccurrenceReminders` | The `OccurrenceReminder` ledger, keyed by enrollment, occurrence and start, so a reminder is staged once whichever host writes it ([ADR 0140](docs/adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)) |
| `CountSeatsByOccurrence` | `OnsiteSeatsTaken` and `RemoteSeatsTaken` on `TrainingOccurrence`, copied from their session, and `SeatChanges` on `Enrollment`, a JSON document that starts empty ([ADR 0142](docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)) |
| `AttendSessionDays` | The `AttendanceSheet` table: one sheet per occurrence, held by a unique index, the occurrence's start and end as two columns, its entries and its outcome as JSON documents, and the index a session's sheets are read through ([ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)) |
| `LinkEnrollmentTransfers` | Two nullable identifiers on each enrollment link successive transfers without backfilling existing enrollments. |
| `RecordParticipantExclusions` | The exclusion author, time, motive, explanation, reprimands and correction history on each enrollment. |
| `RecordExclusionDecisions` | The exclusion document and the confirmed replacement reference on each assigned occurrence. |
| `KeepOccurrenceEvaluations` | The sheet’s evaluation revisions as JSON. Existing sheets start with an empty list. |
| `KeepTheTitleAnEnrollmentAgreedTo` | `AgreedTitle` on `Enrollment`, the title its training carried when the seat was taken. Null on an enrollment taken before: nothing is backfilled ([ADR 0185](docs/adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)) |
| `RecordLateApprovals` | Keep each late offer’s approving trainer, time, seat and resulting enrollment in Scheduling (ADR 0192). |
| `ReconfirmTheFirstClassSchedule` | The current first class revision on the session and the invitation and reply revisions on each enrollment (ENR-59, NOT-34) |
| `RecordCanceledOccurrences` | `CanceledOccurrences` on `TrainingSession`: the occurrences called off alone, each with its history (ADR 0194). Existing sessions start with none. |
| `MoveAnOccurrenceToAnotherPlace` | `VenueChanges` on `TrainingOccurrence`, the latest move first, and the room it books (ADR 0195) |
| `RecordDeclinedOccurrences` | `DeclinedOccurrences` on `Enrollment` (ADR 0196) |
| `StoreParticipationBreaks` | `ParticipationBreaks` on `Enrollment`, one JSON document (ADR 0199). Existing enrollments start with none. |
| `StoreMakeUpClasses` | The `MakeUp` table: one request to make up an absence, with the index that lets one stay open per absence and the one its trainer reads by (ADR 0200). |
| `FollowUpOnPendingDates` | The `PendingDateFollowUp` ledger, keyed by occurrence, postponement and reader (ADR 0197) |
| `KeepThePrerequisitesAParticipantConfirms` | `ConfirmedPrerequisites` and `PrerequisitesConfirmedAt` on `Enrollment`. Null on an enrollment taken before: nobody declared anything then ([ADR 0203](docs/adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)) |
| `RecordAccommodationRequests` | `AccommodationRequest` on `Enrollment`, null unless the participant shares practical needs. Nothing is backfilled (ADR 0202) |
| `CollectSessionFeedback` | The `FeedbackSurvey` table: one row per completed session, held by a unique index, with its deadline (ADR 0204). Earlier sessions have none. Its totals and the list of the enrollments that answered left with `KeepEachFeedbackAnswer`. |
| `StoreRoomClosures` | The `RoomClosure` table: the rooms closed, the instants that bound the closure, its reason, its author and who lifted it, with the index a booking reads by (ADR 0205). |
| `HoldMakeUpPlaces` | `OnsiteGuestSeats` on `TrainingOccurrence`, `MovedAt` and `ProposalsSpent` on `MakeUp`. It counts the onsite places of the guests already booked, whose seats the occurrence counted already. A proposal still pending keeps its deadline and holds no place, and every absence starts at zero proposals (ADR 0211). |
| `KeepEachFeedbackAnswer` | The `FeedbackAnswer` table: the enrollment that answered, held by a unique index, its author, and the stars and comment given to the trainer and to the training. The totals collected before are dropped, because their participants were promised that only averages would be read ([ADR 0220](docs/adr/0220-keep-the-author-of-every-answer-and-never-show-them.md)). |
| `RemindOfClosingSurveys` | The `FeedbackReminder` ledger, keyed by the survey, so its participants are reminded once and no line names one ([ADR 0221](docs/adr/0221-remind-of-a-survey-once-the-day-before-it-closes.md)) |
| `ModerateFeedbackComments` | `TrainerCommentId` and `TrainingCommentId` on `FeedbackAnswer`, each drawn at random for the answers already given, so every comment can be reported on its own. The `CommentReport`, `RemovedAnswer` and `AuthorSearch` tables, with a unique index on the author and the number of a warning ([ADR 0222](docs/adr/0222-remove-the-whole-answer-and-count-it-as-a-warning.md)) |
| `CountWarningsForNinetyDays` | The `FeedbackRight` table, keyed by the account: the active warnings of a member and the end of their suspension. The removals already decided are read again in their order, from their own instants. `WarningNumber` and its unique index leave `RemovedAnswer`. Where cleanup had already unlinked the enrollment, the author is forgotten, or the removed answer deleted while its warning still counts. Going back restores neither these nor the ends ([ADR 0225](docs/adr/0225-count-warnings-for-ninety-days-on-one-row-per-member.md)) |

ASP.NET Identity lives in its own `DbContext` with its own migrations — the framework's seven
tables, and beside them the four this repository added to that store, each keyed by account: the
password-reset credential of ADR 0084, so a second live reset link cannot exist; the verification
credential of ADR 0090; the language of ADR 0091; and the holder's name of ADR 0126.

Two interceptors run on every save: `DomainEventInterceptor` dispatches domain events before
persistence, and `AuditableEntitiesInterceptor` stamps `CreatedOn` and `ModifiedOn`.

---

## Security

Registration opens a member's account **atomically**: the Identity account, its language, its
holder's name and the invitation to prove its address commit inside one `TransactionScope` across
the Identity store and the outbox, so a failure leaves no orphan account and mails nobody. It
creates no trainer; a member becomes one through `POST /Auth/become-trainer` ([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)).

A password is **twelve characters of anything**: no digit, capital letter or symbol is demanded,
because length is what makes a password hard to guess
([ADR 0156](docs/adr/0156-hold-the-accounts-doors-by-length-lockout-and-a-window-per-visitor.md)).
Sign-in goes through `SignInManager.CheckPasswordSignInAsync` with lockout enabled — five failed
attempts in a row lock the account for five minutes — and answers
the same generic message whether the password is wrong or the account is locked, so the response
reveals nothing about account state. The erasure asks the password the same way, so a wrong one
there counts toward the same lockout.

Registration is deliberately not held to that standard: it answers `409` when a username or email
is already taken, and names which in the body, because a person registering needs to know the
username is gone. The account-enumeration oracle this opens is accepted on purpose and bounded by
the BFF: sign-in, registration and the verification link share one window of ten requests per
visitor in fifteen minutes, refused with `429` before the API is reached (ADR 0156).

Password recovery holds sign-in's standard rather than registration's
([ADR 0084](docs/adr/0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md)).
Asking for a reset link answers `202` whether or not the address names an account — the request
path only commits an outbox row, and the lookup, the minting and the email happen later in the
delivery worker, so neither the status nor the timing says who exists. The link carries a 256-bit
token whose SHA-256 digest is all the database ever stores, one credential per account by primary
key: asking again replaces it, redeeming is one atomic guarded delete, and both the fifteen-minute
window and the single use are proven end to end by the shared suites. A successful reset commits a
"your password was changed" notice with the change itself — the owner's alarm bell — and clears any
lockout, since whoever owns the mailbox owns the account. Already-issued JWTs survive until they
expire (at most `Jwt:ExpireMinutes`), which the record documents as the accepted residual of
stateless tokens.

An account that knows its password changes it, `POST /Auth/change-password`, a member from the
account page and an administrator from the administration's menu
([ADR 0160](docs/adr/0160-let-every-signed-in-account-change-its-own-password.md)), against the
current one, asked as sign-in asks it so a wrong one counts toward the lockout. The
change commits with the same "your password was changed" notice a reset rings
([ADR 0159](docs/adr/0159-change-a-password-while-signed-in-against-the-current-one.md)).

The issued JWT carries the user's name, identifier and email, the roles the account holds, a
first and last name — the trainer's public one for a trainer, the account's own otherwise
([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)) — and, for a trainer alone, a **`trainer_id`** claim that lets the API resolve the
caller's trainer without a lookup. `ICurrentUserService` reads it.

**An administrator is an account, not a trainer** (ADR 0051), so `trainer_id` is absent from their
token rather than empty. Seven authorization policies follow, declared once in the shared API
libraries and registered by both hosts through `AddApiAuthorization` and `AddCatalogAuthorization` —
the five about the account in `TrainingHub.Shared.Api`, the two only the catalog can decide beside
its contracts — so neither host can end up holding half of them:

| Policy | Demands | Carried by |
|---|---|---|
| `TrainingOwner` | the caller owns the training the route names | five write actions |
| `Trainer` | the caller is somebody's trainer | `ApiControllerBase`, so every trainer action |
| `Administrator` | the `Administrator` role | `AdministrationControllerBase`, so every administrative action |
| `Account` | any signed-in account, an administrator's included | `POST /Auth/change-password` and `PUT /Auth/language`, the two doors of an account an administrator shares with the members ([ADR 0160](docs/adr/0160-let-every-signed-in-account-change-its-own-password.md), [ADR 0206](docs/adr/0206-let-every-signed-in-account-choose-the-language-it-is-written-to-in.md)) |
| `Member` | any signed-in account but an administrator's | `MemberControllerBase`, so every enrollment action, each member action under `/Auth`, and the two participant history reads alongside `Trainer` ([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md), [ADR 0127](docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)) |
| `ActiveTrainer` | the caller is not a suspended trainer | every write of the trainer surface, named at each so a suspension takes no read away ([ADR 0053](docs/adr/0053-a-suspended-trainer-reads-and-does-not-write.md)); named in `TrainingHub.Shared.Api` so Scheduling's writes carry it, decided by the catalog; never a member action, so a suspended trainer still enrolls ([ADR 0157](docs/adr/0157-keep-the-member-surface-for-a-suspended-trainer.md)) |
| `VerifiedTrainer` | the trainer's account has proven its address | `POST /Training` alone ([ADR 0090](docs/adr/0090-prove-the-address-before-the-catalog-grows.md)) |

`TrainingOwner` checks ownership only: a training that does not exist lets the policy succeed so the
action can answer `404` rather than `403` — what the caller learns is that no training of theirs
carries that identifier, which is what they asked. A training that is somebody else's fails it, and
that refusal is answered `404` too, in Problem Details: `TrainingOwnerRequirement` carries
`IOwnershipRequirement`, and `OwnershipConcealingResultHandler`, the host's one result handler of
authorization, conceals a refusal on ownership and leaves every other one to the framework, so a
suspended trainer still meets a `403`
([ADR 0152](docs/adr/0152-answer-a-write-to-somebody-elses-training-as-not-found.md)). It is one of
the three with a handler of its own, beside `ActiveTrainer` and `VerifiedTrainer`: ownership, a suspension and a proven address are
questions only the database can answer, while a role and a claim are already in the token.

**A training session has no ownership policy, on purpose** ([ADR 0122](docs/adr/0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md)).
A replacement gives access to the assigned class and its own sheet. The full
session stays private to its responsible trainer, so somebody else's answers `404`, never a `403` that would say
it exists. Whose it is gets decided in the use case, by the one guard both stacks share,
`OwnTrainingSessionChange`, which holds whatever sends the use case — a controller or any
dispatcher. A rule reads every compiled method and refuses a session loaded by its identifier
anywhere else.

**The role is granted, never claimed.** There is deliberately no endpoint that grants one. In
Development a start-up seeder creates the configured account if it is missing and grants it the
role — `admin` / `administrator-dev` out of the box, and nobody's trainer, so its token carries no `trainer_id`.
Everywhere else the grant is a database operation, the same shape ADR 0003 chose for applying
migrations and for the same reason. See [the default administrator](#the-default-administrator) for
why a known credential is a fixture rather than a hole.

**The browser never holds that token.** The Blazor host is a backend for frontend: it signs the
user in by calling the API itself, keeps the JWT inside an encrypted `HttpOnly` cookie, and forwards
`/api` to the API with the token attached server-side — demanding a session for all
of it but `/api/Catalog/**`, `/api/OfferedSession/**` and `/api/Review/**`, which anybody may read, and
`/api/CommentReport/**`, where anybody may report a comment (ADR 0062, ADR 0128, ADR 0222, ADR 0223). Under `/api/Auth` it forwards only reading the account, its language, changing the
password and resending the verification email, and answers `404` to the rest
([BFF-05](docs/IdentityAndAccess/business-rules/browser-session.md)).
The contact form's write is answered by the BFF's own endpoint at the same address, which
judges a Turnstile challenge first (ADR 0083). The pages themselves are served to anybody, so a link
from an email reaches the sign-in rather than a refusal
([ADR 0215](docs/adr/0215-serve-every-page-to-anybody-and-let-the-router-ask-for-the-sign-in.md)).
The WebAssembly application
talks only to its own origin, asks `/bff/user` who the caller is, and has no credential to leak —
where it previously kept the JWT in `localStorage`, readable by any script on the page. The cookie
brings request forgery back, which `SameSite=Strict` and an `X-Requested-With` header answer — the
header demanded of every write, while a `GET` or `HEAD` the browser attests as
`Sec-Fetch-Site: same-origin` passes without it, so the page's own images load (ADR 0063). The reasoning, the alternatives — in-memory tokens, refresh tokens, Duende.BFF — and what
this does *not* protect against are in
[ADR 0009](docs/adr/0009-hold-the-access-token-in-the-bff-instead-of-the-browser.md).

**A form with no multi-line field is submitted by the keyboard as well as by the button.**
`MudForm` renders a real `form` element whose implicit submission it suppresses, and offers
`OnEnterPressed` in its place — a form-level key press that names no target. Screens whose
fields are all single lines wire it to the handler the button already clicks, so Enter does what
clicking does and both gestures name one method; the four screens with a textarea deliberately do
not, because a callback that cannot tell which field Enter was pressed in would turn a paragraph
break into a save. Each dialog also states whether Escape closes it
([ADR 0093](docs/adr/0093-let-the-keyboard-finish-what-the-form-starts.md)).
A question asked before an action opens on the answer that changes nothing, so a second Enter never
confirms it, and every screen asks it through `ConfirmationDialogs.AskAsync`
([ADR 0216](docs/adr/0216-open-a-question-on-the-answer-that-changes-nothing.md)).

**The catalog's routes are also the crawler's.** They prerender on the host, per request path
([ADR 0072](docs/adr/0072-prerender-the-catalogs-routes.md)), and they describe themselves to the
machines that read them: each page writes its own head — a description, a canonical naming which
address is the page, Open Graph, JSON-LD — while the BFF serves `/robots.txt` and `/sitemap.xml`
at the root, outside its guards, and a narrow `/portraits/…` pass-through so a link unfurler can
fetch the face `og:image` names
([ADR 0073](docs/adr/0073-describe-the-catalog-to-the-machines-that-read-it.md)).

The trainer endpoints need no ownership policy, because none of them but the portrait's read takes
an identifier: reading and editing one's own profile are addressed as `/Trainer/me` and resolve the
trainer from the `trainer_id` claim. There is nothing to tamper with. Their writes carry
`ActiveTrainer` beside `Trainer`, so a suspended trainer keeps the reads (ADR 0053). Nothing here
deletes a trainer: the one way out is the account erasing itself, trainer and trainings with it,
through `POST /Auth/erase-account` (ADR 0085), and the administration deletes nobody.

---

## API reference

Both hosts expose the same routes. Authentication is required everywhere except registration,
login, password recovery, address verification, reporting a comment at
`POST /CommentReport/{commentId}`, and everything under `/Catalog`,
`/OfferedSession` and `/Review`.

Protected routes return `401` without a body when the caller presents no valid token.
An authenticated caller who lacks the required role or standing receives `403` without a body
(ADR 0011). This includes a member without a trainer profile on trainer routes, an administrator
on member routes (ADR 0126), and anyone without the administrator role under `/Administration`.
An unverified trainer also receives `403` when creating a training (ADR 0090).

When an active trainer tries to read or change another trainer's training through
`/Training/{trainingId}`, the API returns `404` with Problem Details, just as for a missing training
([ADR 0152](docs/adr/0152-answer-a-write-to-somebody-elses-training-as-not-found.md)).
A suspended trainer still receives `403` on trainer writes, even when the training belongs to
someone else (ADR 0053).

Every error that *does* carry a body carries the same one — an RFC 7807 problem document, served as
`application/problem+json`. A failure that broke a field names it under `errors`; a failure that
broke a business rule carries this API's own codes under `domainErrors`. See ADR 0012.

Only the owner’s enrollment detail (`GET /Enrollment/{enrollmentId}`) can include a printable
`statement` or `participation` counts. Counts can be available even without a statement (ENR-57).
Only complete time records on Given occurrences contribute to the verified minutes subtotal.
A missing duration stays null, distinct from a verified zero (ATT-32).

| Verb | Route | Notes |
|---|---|---|
| `POST` | `/Auth/register` | Opens a member's account, with the holder's first and last name; a registration creates no trainer ([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)). `201` with the account's identifier and `Location: /Auth/me`; `409` when the username or email is taken, `400` otherwise, both keyed by field |
| `POST` | `/Auth/become-trainer` | Any member. Makes the caller a trainer, from a public name and a contact address. `201` at `/Trainer/me` with the trainer's identifier and a fresh token that names it; `400` when the trainer's rules refuse the name or the address; `409` when the account already offers trainings ([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)) |
| `GET` | `/Auth/me` | Any member, trainer or not; never an administrator. The caller's own account: username, email, whether the address is proven, the holder's name, and whether it is a trainer's. `200`, `401` ([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)) |
| `POST` | `/Auth/login` | `200` with a JWT, or `401` — the same answer for an unknown username, a wrong password and a locked-out account |
| `POST` | `/Auth/forgot-password` | **Anonymous.** `202` for any well-formed address — known and unknown alike, because the lookup happens later, in the outbox worker, where nobody can time it. The reset link goes out by email when there is an account to send it to, and to nobody's knowledge when there is not; `400` on a malformed body ([ADR 0084](docs/adr/0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md)) |
| `POST` | `/Auth/reset-password` | **Anonymous.** Redeems the emailed link against a new password. `204` on success; `400` keyed by field — one fixed sentence on `Token` for every way a link can be dead (unknown address, wrong token, expired, spent, superseded), Identity's own words on `Password` when the link was fine and the password was not, in which case the link deliberately survives |
| `POST` | `/Auth/verify-email` | **Anonymous.** Redeems the emailed verification link, proving the address the account registered with. The token travels in the body, never in this endpoint's query — a live credential has no business in an access log. `204` on success; `400` keyed on `Token`, one fixed sentence for every way a link can be dead ([ADR 0090](docs/adr/0090-prove-the-address-before-the-catalog-grows.md)) |
| `POST` | `/Auth/resend-verification` | Asks for the verification email again, to the caller's own address. `202` always — even for an account already verified, absorbed later in the delivery worker; `429` when the account asks more than five times in fifteen minutes, because each permit revokes the previous link. A suspension does not bar this door either (ADR 0090) |
| `POST` | `/Auth/change-password` | Any signed-in account: a member, a suspended trainer, or an administrator. Changes the caller's password against the current one, asked as sign-in asks it, so a wrong one counts toward the lockout; the new one is Identity's to judge. The change and the password-changed notice commit together, as after a reset. Tokens already issued survive until they expire. `204`; `400` keyed on `CurrentPassword`, `NewPassword` or `ConfirmNewPassword`; `401` ([ADR 0159](docs/adr/0159-change-a-password-while-signed-in-against-the-current-one.md), [ADR 0160](docs/adr/0160-let-every-signed-in-account-change-its-own-password.md)) |
| `POST` | `/Auth/erase-account` | Any member. Erases the caller's account: for a trainer, the trainer, their trainings and the Identity account leave in one transaction, and the portrait's bytes follow through the outbox, as do the trainer's sessions — drafts discarded, published ones canceled unless over — and the member's seats in sessions not yet begun, given back with the places of their make-ups (ADR 0118, ADR 0127, ADR 0200). The caller proves intent with their current password — a live session is not enough — asked as sign-in asks it, so a wrong one counts toward the lockout; whether there is a trainer half is read from the store, and a token that disagrees with it is refused. A suspension does not bar this one door. `204`; `409` on a competing Catalog save; `400` keyed on `Password` when it is wrong or the account is locked out; `401`, also for a token older than the caller's trainer ([ADR 0085](docs/adr/0085-let-the-account-erase-itself-trainings-and-all.md), [ADR 0156](docs/adr/0156-hold-the-accounts-doors-by-length-lockout-and-a-window-per-visitor.md)) |
| `PUT` | `/Auth/language` | Any signed-in account, an administrator's included ([ADR 0206](docs/adr/0206-let-every-signed-in-account-choose-the-language-it-is-written-to-in.md)). Records the language the caller's account is written to in — every notice this platform sends goes out in it, whoever triggered the notice. Idempotent, because an account holds one preference: the language selector calls this beside the culture cookie, so a signed-in visitor changes the page and the mailbox in one gesture. `204`; `400` when the code names no supported language; `401`. A suspension does not bar this door either — the notices it produces are the ones this decides the language of ([ADR 0091](docs/adr/0091-write-to-everyone-in-the-language-they-read.md)) |
| `GET` | `/Trainer/me` | The caller's own profile, with an `ETag`. `200`, `404` |
| `PUT` | `/Trainer/me` | An active trainer only. Requires `If-Match`. `200`, `400`, `403` when suspended, `404`, `412`, `428` |
| `GET` | `/Trainer/{id}/photo` | The caller's own portrait ([ADR 0153](docs/adr/0153-open-the-catalogs-doors-only-to-what-the-catalog-shows.md)), with a strong `ETag` and a year-long `max-age`. Not `immutable`: this address does not name the photo, so its bytes change when the owner replaces it and a stale cache has to revalidate (ADR 0063). `200`, `304`, `404` |
| `PUT` | `/Trainer/me/photo` | `multipart/form-data`. Publishes **and** replaces. An active trainer only. `200` with the updated profile, `400`, `403` when suspended, `404`, `409` |
| `DELETE` | `/Trainer/me/photo` | An active trainer only. `204`, `403` when suspended, `404`, `409` |
| `POST` | `/Training` | An active trainer whose address is proven (ADR 0090). `status` says whether the training is a `Draft`, which needs a `title` alone, or `Published`, which is what an absent one means ([ADR 0226](docs/adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)). The body may carry an `indicativePrice` — an `amountExcludingVat` and a `vatRate` of 0, 6, 12 or 21 — that the catalog shows and a new session starts from; without one the training suggests no price ([ADR 0125](docs/adr/0125-start-a-session-from-the-price-its-training-suggests.md)). `201` with the new identifier, `409` on a duplicate title, `400` when a training to publish lacks a part (`Training.Incomplete`, one error each) or its trainer already has ten or more published and withheld trainings in total (`Training.CatalogFull`, [QUO-01–02](docs/Catalog/05-business-rules.md#catalog-quota)), when the `status` is another word, or when the content is invalid (`Training.InvalidIndicativePrice`, `Training.UnknownVatRate` among others), `403` when the trainer is suspended or the address unproven |
| `GET` | `/Training/my-trainings` | The caller's own trainings, every status included, the one changed last first (ADR 0226). Takes no identifier. One page on either host: `?page=` and `?pageSize=` (default 20, maximum 100), answered as `{ items, page, pageSize, totalCount, totalPages, hasNextPage, hasPreviousPage }`. `200`, `400` |
| `GET` | `/Training/{trainingId}` | Owner only. `200` with an `ETag`, `400` on a malformed identifier, or `404` — including when the training exists but belongs to somebody else |
| `PUT` | `/Training/{trainingId}` | Owner only, and an active one. Requires `If-Match`. The whole training, its `indicativePrice` included: an edit sending none withdraws the suggestion. An optional `status` publishes the training or takes it back to a `Draft` with the same save, and an absent one leaves it as it is; a published training is saved complete or not at all (ADR 0226). `200` with the updated training and its new `ETag`, `400`, `403`, `404`, `409`, `412`, `428` |
| `DELETE` | `/Training/{trainingId}` | Owner only, and an active one. Deletes a draft, finished or not ([ADR 0151](docs/adr/0151-delete-a-training-only-once-its-owner-has-withdrawn-it.md)). `204`, `400` when it is still published (`Training.StillPublished`) or withheld (`Training.Withheld`), `403` when suspended, `404` for a training that does not exist or is somebody else's, `409` on a competing save |
| `POST` | `/Training/{trainingId}/transfer` | Owner only, and an active one. Hands the training to the recipient the body names when their catalog allows it (ADR 0036). Both trainers receive a notice after commit (ADR 0155). `204`, `400` (self, unknown, full, suspended or unverified **recipient**, or a withheld training — the giver's own suspension is a `403` at the boundary), `403`, `404` for a training that does not exist or is somebody else's, `409` on the recipient's duplicate title |
| `POST` | `/Training/{trainingId}/unpublish` | Owner only, and an active one. Takes the training back to a draft: it leaves public view and stays in the owner's own listing (ADR 0050, ADR 0226). No body, no `If-Match`. `204`, `400`, `403`, `404`, `409` when it was already a draft |
| `POST` | `/Training/{trainingId}/publish` | Owner only, and an active one. Offers a draft, for the first time or again. `204`, `400` when their catalog is full or when it lacks a part (`Training.Incomplete`, one error each), `403` when suspended, `404` for a training that does not exist or is somebody else's, `409` when it was already published |
| `GET` | `/TrainerReplacement` | Paged duties and invitations for the signed-in trainer. |
| `GET` | `/TrainerReplacement/{trainingSessionId}/accommodations` | One page of the practical needs shared for a published session, oldest first, for the classes the caller is responsible for or teaches as a replacement, that are not over and that the participant does not miss on break. The request of a guest who makes up a class there is not among them. Each class says whether its place changed since the request. `200`, `400`, `404` for anybody else's session. |
| `POST` | `/TrainerReplacement/postpone` | The principal confirms that an occurrence cannot take place. Supply the session ID, occurrence ID and expected start. The new date can be set later in Planning. |
| `POST` | `/TrainerReplacement/venue` | The responsible trainer holds one occurrence in another place. Body: the session and occurrence IDs, `expectedStart`, `place`, `onsiteCapacity` and a `reason` of 1–500 characters. `204`, `400` with the code that refused it, `404`, `409` when the occurrence moved since or another request won. |
| `POST` | `/TrainerReplacement/cancel` | The responsible trainer cancels one occurrence and the session goes on. Body: the session and occurrence IDs, `expectedStart`, `cause` and an optional confidential `note`. `204`, `400` once it has begun (`TrainingSession.OccurrenceBegun`) or when no other is left (`TrainingSession.LastOccurrence`), `404`, `409` when it moved or was canceled since. |
| `POST` | `/TrainerReplacement/propose` | Report an absence or invite a colleague for selected occurrences. Accepts a session ID, occurrence IDs, an optional candidate ID and an optional Brussels day and times for one occurrence. Inviting a colleague requires `qualificationConfirmed: true` from the principal or administration. `400` for the whole selection when a colleague already agreed to teach one of them (`TrainingSession.HeldByAColleague`, ADR 0214). |
| `POST` | `/TrainerReplacement/answer` | Only the invited active trainer can accept or decline the entire selection. The earliest start is excluded. When the class was asked back, only the colleague who teaches it answers, and `accept` gives it back. |
| `POST` | `/TrainerReplacement/take-back` | The responsible trainer teaches after all a class they reported they would miss. Body: the session and occurrence IDs and `expectedStart`. `204`, `400` once it has begun (`TrainingSession.TrainerSettled`), `404`, `409` when a colleague teaches it, nothing was reported or the class moved since. |
| `POST` | `/TrainerReplacement/request-return` | The responsible trainer asks the colleague who accepted a class to give it back. Same body. `204`, `400` once it has begun or when the trainer is not free, `404`, `409` when no colleague teaches it, a request is already open or the class moved since. |
| `POST` | `/TrainerReplacement/give-up` | The colleague who agreed to teach a class can no longer do so. Same body, and no reason. The class needs cover again. `204`, `400` once it has begun (`TrainingSession.TrainerSettled`), `404` for a trainer who does not teach it, `409` when it moved since or another request won. |
| `GET` | `/Administration/replacements` | Administrators read published assignments without participant details. |
| `GET` | `/Administration/replacements/{trainingSessionId}/accommodations` | The same read for the administration, on every class of the session. |
| `POST` | `/Administration/replacements/postpone` | Administration confirms the same immediate postponement without a candidate or new date. |
| `POST` | `/Administration/replacements/venue` | Administration holds one occurrence elsewhere with the same body and checks. |
| `POST` | `/Administration/replacements/cancel` | Administration cancels one occurrence with the same body and checks. |
| `POST` | `/Administration/replacements/take-back` | Administration takes a reported absence back with the same body and checks. |
| `POST` | `/Administration/replacements/propose` | Administrators report an absence or invite a colleague with the same checks. |
| `GET` | `/PersonalCalendar` | Any member. Page through your attendance and teaching commitments with `?page=` and `?pageSize=`. Dated entries come first, followed by occurrences awaiting a date. Overlaps and short trips include appointments on other pages. `200`, `400` |
| `GET` | `/PersonalCalendar/export` | Any member. Download every commitment as an iCalendar file (`text/calendar`), in the language of `Accept-Language`. Importing a later file corrects an earlier one, and it holds no remote link or address ([ADR 0201](docs/adr/0201-export-commitments-as-a-file-a-later-one-updates.md)). `200`, `204` without any commitment |
| `GET` | `/TrainerCalendar` | The trainer's private intervals and occurrences to reschedule. Returns the current `ETag`, even before the first reservation. |
| `POST` | `/TrainerCalendar/unavailabilities` | Active trainer with the calendar's `If-Match`. Supply `startDay`, `startsAt`, `endDay` and `endsAt` in Brussels time. Returns `201` with the period ID. A missing precondition returns `428` and a stale one returns `412`. |
| `PUT` | `/TrainerCalendar/unavailabilities/{unavailabilityId}` | Replace one's own period on the version read. Same body and precondition as creation. Returns `204`. Reread the calendar for its new version and conflicts. |
| `DELETE` | `/TrainerCalendar/unavailabilities/{unavailabilityId}` | Remove one's own period on the version read. Returns `204`. The session and its commitments stay in place. |
| `POST` | `/TrainingSession` | An active trainer only. Creates a draft session for one of the caller's own trainings; the body names the training. The draft starts from the price the training suggests, if any, and keeps its own from then on ([ADR 0125](docs/adr/0125-start-a-session-from-the-price-its-training-suggests.md)). `201` with the new identifier and `Location: /TrainingSession/{id}`, `400` when the training is unknown or somebody else's — the same answer for both — or the body names none, `403` when suspended |
| `GET` | `/TrainingSession/trainings/{trainingId}` | Any trainer, suspended or not. One page of the caller's sessions of one of their trainings, newest first, whatever their status, each as the single read answers it. `?page=`, `?pageSize=`. `200`, empty for a training that is somebody else's — the caller's sessions of it, which are none — and `400` |
| `GET` | `/ParticipantHistory/participants` | Trainer only. Match both `firstname` and `lastname` exactly. Returns a page of enrolled members with current names and IDs, ordered by account ID. |
| `GET` | `/ParticipantHistory/participants/{participantId}/history` | Trainer only. Returns evaluations, refusals and neutral exclusion entries across sessions, newest occurrence start or refusal first. An erased or unknown account yields an empty page. |
| `GET` | `/TrainingSession/{trainingSessionId}` | The session's trainer only. `200` with the session, its status, its description — delivery, enrollment period, minimum of participants, price, each absent until set — and its occurrences, the earliest first, each as two instants with the history of its reschedules and, while it awaits a new date, `postponedAt`, since when ([ADR 0186](docs/adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)), the seats taken in the room and in the remote room, for the session and for each occurrence ([ADR 0142](docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)), whether anybody ever enrolled, whether the minimum was settled, whether the session is kept for its participants, whether a replacement holds it as it stands (`heldByAReplacement`, without saying why or who), and once canceled its cancellation — the cause, the instant, whether the system decided it, and the note — with an `ETag`; `400` on a malformed identifier, or `404` — including when the session exists but is somebody else's |
| `POST` | `/TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/reprimands` | Principal or confirmed replacement during the assignment. Record a justified reprimand. |
| `POST` | `/TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/document` | Record an individual handover or a witnessed response. |
| `POST` | `/TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/exclude` | The session's active trainer confirms a motive and explanation during the session. Returns 204 on success, 400 on ineligible grounds or time, 404 outside the trainer's session and 409 on conflict. |
| `GET` | `/Administration/enrollments/participants` | Administrator only. Find enrolled participants by exact first and last names. |
| `GET` | `/Administration/enrollments/participants/{participantId}/sessions` | Administrator only. Review a participant's sessions and reprimands. |
| `POST` | `/Administration/enrollments/sessions/{trainingSessionId}/{enrollmentId}/reprimands` | Administrator only. Record a justified reprimand. |
| `POST` | `/Administration/enrollments/sessions/{trainingSessionId}/{enrollmentId}/reprimands/correct` | Administrator only. Set aside an erroneous reprimand with a reason. |
| `POST` | `/Administration/enrollments/sessions/{trainingSessionId}/{enrollmentId}/document` | Administrator only. Record handover, refusal or signature. |
| `POST` | `/Administration/enrollments/sessions/{trainingSessionId}/{enrollmentId}/exclude` | Administrator only. Confirm an exclusion on the same grounds and terms as the trainer. |
| `POST` | `/Administration/enrollments/sessions/{trainingSessionId}/{enrollmentId}/reinstate` | Administrator only. Correct an erroneous exclusion with a reason, including after the session. The original decision remains in the history. |
| `POST` | `/TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/refuse` | The active trainer of this session supplies a conduct `motive` and an `explanation` only for Other. Returns 204 on success, 400 for invalid input or a session already started, 404 outside the trainer's session and 409 for a lost race or an ended enrollment. |
| `POST` | `/TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/participation-break/decision` | The active trainer responsible for the session answers a request for a break. Body: `approved`, and the `requestedAt` read on the roster. `204`, `400` (`TrainingSession.OccurrenceStarted` when a class of the break has begun, which can then only be refused), `403`, `404`, `409` when the request or a date changed (`Enrollment.BreakChanged`), the enrollment holds no seat or another request came first (ADR 0199). |
| `GET` | `/TrainingSession/{trainingSessionId}/enrollments` | The responsible trainer or the confirmed replacement during the assignment. One page of who holds a seat, or held one when the session was canceled, newest first: each enrollment's identifier, the participant's first and last name as their account states it when the roster is read — absent for an account erased since — the kind of seat enrolled in, the occurrences followed from the other seat as `changedSeats` ([ADR 0142](docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)), and when they enrolled. `?page=`, `?pageSize=`. `200`, `400`, `404` — including when the session is somebody else's ([ADR 0127](docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)) |
| `POST` | `/TrainingSession/{trainingSessionId}/occurrences` | An active trainer only. Plans one occurrence: a `day` and two times of day, `startsAt` and `endsAt`, read in Brussels time. The session and the trainer's calendar commit together. `201` with the occurrence's identifier and the session's `Location`, `400` carrying the domain's code when the session refuses it, `403` when suspended, `404`, `409` when the trainer is already taken at that time (`TrainerCalendar.Overlap`) or lost a race for the slot |
| `GET` | `/TrainingSession/{trainingSessionId}/occurrences/preview` | Preview a `Consecutive` or `Weekly` pattern from `day`, `startsAt`, `endsAt` and a total `count` of 1 to 1,000. Returns dates and occupied slots without reserving them or disclosing other sessions. |
| `POST` | `/TrainingSession/{trainingSessionId}/occurrences/batch` | Submit 1 to 1,000 explicit schedules in `occurrences`. Success returns `204`. A refusal writes nothing. Where applicable each domain error carries the zero-based `itemIndex` in the submitted list. |
| `PUT` | `/TrainingSession/{trainingSessionId}/occurrences/{trainingOccurrenceId}` | An active trainer only. Requires `If-Match`. Moves an occurrence by an ordinary edit, which leaves no trace: a `day`, `startsAt` and `endsAt` in Brussels time. Allowed until somebody enrolls and, once published, until the occurrence begins. `200` with the session and its new `ETag`, `400` carrying the domain's code (`TrainingSession.ScheduleFrozen` once somebody enrolled, `TrainingSession.OccurrenceBegun` once it has begun), `403`, `404` for a session or an occurrence the caller does not have, `409` when the trainer is taken at that time (`TrainerCalendar.Overlap`), `412`, `428` |
| `DELETE` | `/TrainingSession/{trainingSessionId}/occurrences/{trainingOccurrenceId}` | An active trainer only. Requires `If-Match`. Takes an occurrence out and gives its hours back. Allowed until somebody enrolls, and never for the last occurrence of a published session or for one of its occurrences that has begun (`TrainingSession.OccurrenceBegun`). `200` with the session and its new `ETag`, `400`, `403`, `404`, `412`, `428` |
| `POST` | `/TrainingSession/{trainingSessionId}/occurrences/{trainingOccurrenceId}/reschedule` | An active trainer only. Body: a `day`, `startsAt` and `endsAt` in Brussels time, a `reason` (`Planned`, at least 48 hours ahead, or `Unforeseen`) and an optional confidential `note`. Moves an occurrence of a published session, keeping its duration, and records the move in its history. No `If-Match`: an action that leaves a record. `204`, `400` carrying the domain's code, `403`, `404`, `409` when the trainer is taken at that time or another request changed the session first |
| `PUT` | `/TrainingSession/{trainingSessionId}/delivery` | An active trainer only. Requires `If-Match`. How the session is delivered: a `mode` — `Onsite`, `Remote` or `Hybrid` — and the parts that mode needs: a `place` — `street`, `postalCode` and `city`, with an optional `venueName` and `accessInstructions` — and a `remoteRoom` — a `url` and optional `instructions` — each sent whole or not at all, and an `onsiteCapacity` for the room alone: a remote room has no capacity ([ADR 0141](docs/adr/0141-give-only-the-room-a-capacity.md)). `200` with the session and its new `ETag`, `400` carrying the domain's code (`TrainingSession.UnknownDeliveryMode`, `TrainingSession.InvalidDelivery`, a frozen delivery), `403`, `404`, `412`, `428` |
| `PUT` | `/TrainingSession/{trainingSessionId}/enrollment-period` | An active trainer only. Requires `If-Match`. When enrollment opens and closes, each as a day and a time of day read in Brussels time, answered as two instants. `200` with its new `ETag`, `400` (`TrainingSession.SeatsHeldForPriority` while a waiting member holds a seat before the opening), `403`, `404`, `412`, `428` |
| `PUT` | `/TrainingSession/{trainingSessionId}/minimum-participants` | An active trainer only. Requires `If-Match`. The number of participants below which the session will not be held. `200` with its new `ETag`, `400`, `403`, `404`, `412`, `428` |
| `PUT` | `/TrainingSession/{trainingSessionId}/price` | An active trainer only. Requires `If-Match`. What a seat costs: an `amountExcludingVat` in euros, to the cent, and a `vatRate` of 0, 6, 12 or 21; the read answers the VAT and the amount including it ([ADR 0124](docs/adr/0124-price-a-session-not-a-training.md)). Frozen once somebody enrolled. `200` with its new `ETag`, `400` (`TrainingSession.InvalidPrice`, `TrainingSession.UnknownVatRate`, `TrainingSession.PriceFrozen`), `403`, `404`, `412`, `428` |
| `POST` | `/TrainingSession/{trainingSessionId}/publish` | An active trainer only. Offers a draft for enrollment. No body, no `If-Match`: an action on the session, as publishing a training is. The draft is asked for everything at once — an occurrence, none started, a delivery, an enrollment period that closes no later than the first start and has not closed yet, a minimum of participants, a price ([ADR 0124](docs/adr/0124-price-a-session-not-a-training.md)), and a training the Catalog still offers ([ADR 0119](docs/adr/0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)). `204`, `400` carrying every code the session refuses with at once, `403`, `404`, `409` when it was already published |
| `POST` | `/TrainingSession/{trainingSessionId}/unpublish` | An active trainer only. Takes a published session back to a draft that keeps what it says and its trainer's hours. No body, no `If-Match`. `204`, `400` when somebody is enrolled (`TrainingSession.HasParticipants`), everyone withdrew (`TrainingSession.EnrollmentHasBegun`), the session has started, it is kept for its participants, a replacement still holds it (`TrainingSession.InvalidReplacement`), a waiting member holds a seat before the opening (`TrainingSession.SeatsHeldForPriority`), or it was canceled or completed (`TrainingSession.Canceled`, `TrainingSession.Completed`), `403`, `404`, `409` when it is a draft |
| `POST` | `/TrainingSession/{trainingSessionId}/cancel` | An active trainer only. Body: `cause` (`TrainerUnavailable`, `VenueUnavailable`, `InsufficientDemand` or `Other`) and an optional confidential `note`. Cancels a published session that is not over, participants or not, and gives its hours back; the session keeps why, when and who. Every confirmed enrollment ends with it, as `Canceled`, in the same commit, and its participants are told by email with the cause, never the note ([ADR 0132](docs/adr/0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md), [ADR 0135](docs/adr/0135-cancel-the-enrollments-with-their-session.md)). No `If-Match`. `204`, `400` on a cause a trainer does not choose, a note blank or over 500 characters, a draft, a session that is over, or a completed one (`TrainingSession.Completed`), `403`, `404`, `409` when it was already canceled |
| `DELETE` | `/TrainingSession/{trainingSessionId}` | An active trainer only. Discards a draft without enrollment history and releases its hours. No body, no `If-Match`. `204`, `400` for a draft with enrollment history (`TrainingSession.EnrollmentHasBegun`), `403`, `404`, `409` when the session is not a draft |
| `POST` | `/TrainingSession/{trainingSessionId}/late-invitations` | Active owner only. After a successful close, invite the next waiting member with `{}` or supply `memberId` from My account. Set `remote` for a remote seat. Returns `204`, `400`, `403`, `404` or `409`. [ADR 0192](docs/adr/0192-authorize-late-admission-through-a-private-invitation.md) |
| `POST` | `/Enrollment/waiting/{trainingSessionId}` | A member requests an onsite seat for every date when the room is full. A repeat keeps the original position. Returns `204`, or `400` for an available seat or ineligible member, `404` for an unknown session and `409` on a conflict. |
| `GET` | `/Enrollment/waiting/{trainingSessionId}` | The member's own waiting entry, dates, place, current price and exclusive offer deadline. `opensToEverybodyAt` marks a seat held before enrollment opens. A request still waiting at closing has no deadline and stays readable until its priority for the next session of the training ends: from the first class, or once the session is canceled, `priorityUntil` says when. Returns `404` for an absent or expired entry, naming `TrainingSession.EnrollmentNotOpen` before the opening, or `TrainingSession.EnrollmentClosed` after the close and for a session canceled or closed to newcomers. A draft and an unknown session name nothing. |
| `GET` | `/Enrollment/priority/{trainingId}` | The member's own request for a training: its session, its entry, the deadline of a seat held before the opening and the end of the priority. Returns `200`, or `204` when they have none. |
| `DELETE` | `/Enrollment/waiting/{trainingSessionId}/{waitingEntryId}` | Leave or decline. Returns `204`, `404` for an absent or another member's entry, or `409` on a race. |
| `POST` | `/Enrollment/waiting/{trainingSessionId}/{waitingEntryId}/accept` | The invited member exchanges the reservation for enrollment in the offered seat before the deadline. For late invitations and seats held before the opening, pass the displayed `offerRevision` as a query parameter. A missing or stale revision returns `409`. Reload and confirm the current terms. When the training states prerequisites, pass their `prerequisitesReference` too, as for `POST /Enrollment`. Returns `201` with the enrollment identifier, `400` for expired or ineligible requests, `404` for an absent or another member's offer, or `409` on a conflict. |
| `PUT` / `DELETE` | `/Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/absence` | The participant reports or retracts a future absence. The report can include a request for justification. |
| `GET` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/absences` | The assigned trainer reads declarations for this class in pages ordered by report time and enrollment ID. |
| `POST` | `/Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/review` | Request a different mark or appeal. Returns `204`, `400` for invalid input or a closed window, `404` for missing, foreign or expired evidence, `409` on a duplicate or race. Read the receipt under `attendanceReviews` on the enrollment detail. |
| `GET` | `/Administration/attendance/reviews` | Page pending corrections and missing marks by occurrence start, occurrence ID and enrollment ID. |
| `POST` | `/Administration/attendance/occurrences/{trainingOccurrenceId}/enrollments/{enrollmentId}/review` | Approve or reject the displayed request. Approval supplies a missing mark only once the trainer’s seven days are over (ATT-31). Send the pending row’s `markRevision` as `expectedMarkRevision` alongside `expectedMark`. A changed mark, revision or decision returns `409`. Reload before deciding. |
| `GET` | `/Administration/attendance/absences` | Administration reads pending requests one page at a time. |
| `POST` | `/Administration/attendance/sessions/{trainingSessionId}/occurrences/{trainingOccurrenceId}/enrollments/{enrollmentId}/absence` | Administration accepts or rejects the displayed request using its report time. A stale decision cannot apply to a later report. |
| `POST` | `/Enrollment` | Any member, trainer or not. Body: a published session's `trainingSessionId` and a `seat`, `Onsite` or `Remote`. For a transfer, include the caller’s `transferFromEnrollmentId` and the selected session’s `offerRevision` as `reviewedOffer`. Both sessions must be open for the same training and price before either starts. A stale offer or previously withdrawn enrollment returns `409`. The two histories share a transfer identifier (ENR-62). Send `refundExpected: true` when the member was told that the transfer keeps the refund of a later withdrawal: once the refund deadline of the session they leave has passed, the answer is `409` (`Enrollment.RefundNoLongerDue`) and neither session changes ([ADR 0227](docs/adr/0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md)). When the training states prerequisites, send back their `reference` as `prerequisitesReference` to declare that you meet them: without it the answer is `400` (`Enrollment.PrerequisitesNotConfirmed`), and after a change of the text `409` (`Enrollment.PrerequisitesChanged`) ([ADR 0203](docs/adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)). Takes a seat at the session's price of the moment, which the enrollment keeps with the title its training carries then ([ADR 0185](docs/adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)). `201` with the identifier and `Location: /Enrollment/{id}`, `400` carrying the code that refused it (`Enrollment.OwnSession`, `Enrollment.UnverifiedParticipant`, `TrainingSession.UnknownSeat`, `TrainingSession.SeatNotOffered`, `TrainingSession.SeatsExhausted`, `TrainingSession.EnrollmentNotOpen`, `TrainingSession.EnrollmentClosed`, `TrainingSession.TrainingWithdrawn` for a session kept for the participants it has, or `NotFound` for a session that is not published), `409` when the member already holds a seat (`Enrollment.AlreadyEnrolled`) or another request changed the session first ([ADR 0127](docs/adr/0127-enroll-a-member-through-an-aggregate-of-its-own.md)) |
| `GET` | `/Enrollment/prerequisites/{trainingSessionId}` | Any member. What to confirm before taking a seat in a published session: the `text` its training states now and its `reference`, both `null` when it states none (ENR-90). `200`, `400`, `404` for a session that is not published or is kept for its participants |
| `GET` | `/Enrollment/mine` | Any member. One page of the caller's enrollments, newest first, whatever became of them, each as the single read answers it. `?page=`, `?pageSize=`. `200`, `400` |
| `GET` | `/Enrollment/{enrollmentId}` | The enrollment's participant only. `canLeave` indicates whether a permanent departure is available and `leftAt` records when the participant left. `200` with the seat, the price agreed to, `agreedTitle`, the title its training carried when the seat was taken (`null` on an enrollment that kept none), `confirmedPrerequisites` and `prerequisitesConfirmedAt`, the prerequisites its participant declared to meet and when (`null` when they were asked nothing, [ADR 0203](docs/adr/0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md)), when it began, its status (`Confirmed`, `Withdrawn`, `Left`, `Refused`, `Excluded`, or `Canceled` with its session), `excludedAt` and `exclusionRefundDue` on exclusion (a missing amount means pending, never the case of a free session), `withdrawalRefund` while the seat can still be given back in a session that is not free, with the `amountDue` now, the `deadline` and `lostByTransfer`, `withdrawnAt` once its participant withdrew, with `fullRefundDue` when they did in time ([ADR 0227](docs/adr/0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md)), `canceledAt` once its session was canceled, the instant of that cancellation ([ADR 0135](docs/adr/0135-cancel-the-enrollments-with-their-session.md)), and its `session`: the training, its title as the catalog states it now (`null` once the training is deleted), `trainingIsOnOffer`, whether anybody can still open it in the catalog, `trainingIsWithheld`, whether the administration withholds it now (never why), the session's status and cancellation cause, its mode, city and occurrences ([ADR 0128](docs/adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md), [ADR 0185](docs/adr/0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md), [ADR 0187](docs/adr/0187-tell-a-participant-that-their-training-is-withheld-never-why.md)), `isActive` (confirmed in a published session before the last scheduled end, [ADR 0166](docs/adr/0166-separate-enrollment-activity-from-attendance.md)), `awaitsNewDates` (confirmed in a published session with no scheduled end ahead and an occurrence that awaits a new date, never true of an active enrollment, [ADR 0186](docs/adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)), and only while active its `access`: the place for a seat in the room, the remote room for a seat in the remote room, both for a participant who holds one on some occurrences and the other on others, counting the occurrences that still have a date alone ([ADR 0138](docs/adr/0138-give-each-participant-the-way-in-from-their-own-seat.md)). Each occurrence carries `postponed`, true while it awaits a new date and its two instants read a former slot, the `seat` held for that occurrence and `seatChangesUntil`, and `seatChanges` lists every change made ([ADR 0142](docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)). `makeUps` lists each make-up and `makeUpOpportunities` the absences that may still be made up ([ADR 0200](docs/adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)); `400`, `404` — including when it is somebody else's |
| `PUT` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}` | An active trainer only. Opens the attendance sheet of one occurrence of one of the caller's own sessions, once the occurrence has begun: it lists the enrollments that hold a seat for that occurrence and the guests who make up a class there. Opening a sheet returns `204`, including repeat requests after cancellation. `400` before the occurrence starts, for an occurrence the session did not hold or for a missing sheet after cancellation (ATT-17); `403` when suspended; `404` for somebody else's session or an unknown occurrence (ADR 0145, ADR 0149) |
| `GET` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}` | The session's trainer only, suspended or not. `200` with the occurrence's start and end, each enrollment that held a seat for that occurrence, a guest's included and flagged `isGuest` — named by its account, with the seat held and the mark taken — and the occurrence's outcome once it has one: its kind, when it was recorded, and for an occurrence not given its cause and the trainer's note; `404` when no sheet was opened for that occurrence or the session is somebody else's |
| `GET` | `/Attendance/{trainingSessionId}/evaluations` | Session trainer only. The latest assessments of eligible attendees, deadlines, grade counts and averages. Another trainer receives 404. |
| `PUT` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/evaluations/{enrollmentId}` | Active session trainer only. Submit `score`, optional `comment` and `motives`. Returns 204, 400 on refusal, 404 for a missing or unowned sheet and 409 on a concurrent change. |
| `PUT` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/times/{enrollmentId}` | Assigned trainer. Send `expectedRevision` (number of time records), `visits` and optional `breaks` as arrays of `from` and `until` instants, plus `actualEnd`. Missing breaks mean unknown, an empty array confirms none. Returns 204, 400 for invalid times, 404 for a missing or foreign sheet or 409 for a stale revision. |
| `POST` | `/Administration/attendance/occurrences/{trainingOccurrenceId}/enrollments/{enrollmentId}/time-corrections` | Administrator. Correct existing attendance times with the same payload under `time` and a private `reason`. The current duration is available as `attendedMinutes` when verified (ATT-32). |
| `PUT` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/observations/{enrollmentId}` | Active session trainer only. Append private `text` (1–500 trimmed characters) to a marked entry. Returns 204, including an identical retry. The sheet read includes observations, corrections, `canRecord` and `recordingClosesAt`. |
| `PUT` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/marks/{enrollmentId}` | An active trainer only. Body: the `mark`, `Present`, `Late` or `Absent`. Records a first mark or appends a correction within the window (ATT-26). `204`; `400` for an unknown mark, an enrollment that held no seat for that occurrence (`AttendanceSheet.UnknownParticipant`) or an occurrence that has not begun; `403` when suspended; `404` for a sheet the caller has not opened, or somebody else's; `409` when another request changed the sheet first |
| `POST` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/close` | An active trainer only. No body. Attests the occurrence, once it has ended: the outcome is `Given` and never changes. `204`; `400` before the occurrence has ended (`AttendanceSheet.NotOver`); `403` when suspended; `404` for a sheet the caller has not opened, or somebody else's; `409` when the occurrence already has its outcome (`AttendanceSheet.AlreadyHasOutcome`) or another request changed the sheet first |
| `POST` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/taught-minutes` | Active trainer only. Declare `minutes` taught after interruption. Returns `204`, `400` for invalid input or an ineligible occurrence, `404` for an unknown or unowned sheet and `409` on a second declaration or concurrent write. |
| `POST` | `/Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/not-given` | An active trainer only. Body: a `cause` (`TrainerUnavailable`, `VenueUnavailable` or `Other`) and an optional `note`, which stays confidential. Says the occurrence was not given, once it has ended; a blank note counts as none. `204`; `400` on an unknown cause, a note over 500 characters, or an occurrence that has not ended; `403` when suspended; `404` for a sheet the caller has not opened, or somebody else's; `409` when the occurrence already has its outcome or another request changed the sheet first |
| `GET` | `/OfferedSession/trainings/{trainingId}` | **Anonymous.** One page of the sessions a training is offered in — published, open to newcomers, enrollment not closed — the enrollment closing soonest first: occurrences, each saying with `postponed` whether it awaits a new date and reads a former slot ([ADR 0186](docs/adr/0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)), mode, venue name and city, price, enrollment window, and the seats left in the room; never the street, how to get in or the room's address. `?page=`, `?pageSize=`. `200`, empty for an unknown training, `400` ([ADR 0128](docs/adr/0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)) |
| `GET` | `/Review/trainings/{trainingId}` | **Anonymous.** What participants thought of a training. `rating`, absent before the first one, holds the `average` out of 5 to one decimal and the `range` of their number: `FewerThanFive`, `FiveOrMore`, `TwentyOrMore` or `HundredOrMore`. `comments` is one page of the comments, the latest first, each with its `text` and the `commentId` that reports it ([ADR 0224](docs/adr/0224-give-each-public-comment-an-identifier-of-its-own.md)). `?page=`, `?pageSize=`. `200`, `400`, `404` when the training is not on offer ([ADR 0223](docs/adr/0223-publish-the-reviews-without-saying-who-when-or-how-many.md)) |
| `GET` | `/Review/trainers/{trainerId}` | **Anonymous.** The same about a trainer, in the same form, `404` when they have no public page. |
| `PUT` | `/Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/seat` | The enrollment's participant only. Body: the `seat` asked for, `Onsite` or `Remote`. Changes the seat held for that occurrence alone, until forty-eight hours before it starts; the enrollment, the other occurrences and the number of participants stay as they are, and the seat left is free at once. Asking for the seat already held changes nothing. `204`, `400` carrying the code that refused it (`TrainingSession.UnknownSeat`, `TrainingSession.SeatNotOffered`, `TrainingSession.SeatsExhausted` when the room is full for that occurrence, `TrainingSession.OccurrenceStarted`, `TrainingSession.SeatChangeTooLate`, a canceled or a completed session, which answers first), `404` for somebody else's enrollment, an occurrence the session does not have or a session gone since, `409` when the enrollment holds no seat (`Enrollment.NotActive`), the participant is on break for that occurrence (`Enrollment.OnBreak`) or another request changed the session first ([ADR 0142](docs/adr/0142-let-a-participant-change-seat-for-one-occurrence.md)) |
| `POST` | `/Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/decline` | The enrollment's participant only. Body: `expectedStart`, the start they answer. Gives back the seat of one moved occurrence and keeps the others, until its new start. `204`, `400` (`Enrollment.NothingToDecline`, `Enrollment.DeclineTooLate`), `404`, `409` when it moved again (`Enrollment.ProposalChanged`), was already declined (`Enrollment.OccurrenceDeclined`) or the enrollment holds no seat (`Enrollment.NotActive`). |
| `POST` | `/Enrollment/{enrollmentId}/participation-break` | The enrollment's participant only. Body: `occurrences`, each a `trainingOccurrenceId` and the `expectedStart` shown, and `returnOccurrence`, the same for the class they come back for. Asks the trainer for a break and keeps every seat. `204`, `400` (`Enrollment.InvalidBreak`, `TrainingSession.OccurrenceStarted`, a canceled or a completed session), `404`, `409` when a break is open (`Enrollment.BreakAlreadyOpen`), a date changed (`Enrollment.BreakChanged`), a class was declined (`Enrollment.OccurrenceDeclined`), the enrollment holds no seat (`Enrollment.NotActive`) or another request came first ([ADR 0199](docs/adr/0199-keep-the-seat-of-a-participant-on-break.md)). |
| `DELETE` | `/Enrollment/{enrollmentId}/participation-break` | The enrollment's participant only. Takes back a request the trainer has not answered. `204`, also on a repeat, `400`, `404`, `409` once it was answered (`Enrollment.BreakChanged`). |
| `POST` | `/Enrollment/{enrollmentId}/participation-break/return` | The enrollment's participant only. No body. Ends an approved break early and gives back the classes yet to begin. `204`, also on a repeat, `400`, `404`, `409` when no break was approved (`Enrollment.BreakChanged`). |
| `PUT` / `DELETE` | `/Enrollment/{enrollmentId}/accommodations` | The enrollment's participant only. `PUT` shares practical needs in place of any shared before. Body: `needs`, one to five of `StepFreeAccess`, `AdaptedSeating`, `CaptionsOrWrittenSupport`, `LargePrint` and `ExtraBreaks`, and `consent`, which must be `true`. Any other member is refused. `204`, `400` (`Enrollment.UnknownAccommodationNeed`, `Enrollment.NoAccommodationNeed`, `Enrollment.AccommodationConsentRequired`, `Enrollment.NothingToAccommodate`), `404`, `409` when the enrollment has ended (`Enrollment.NotActive`) or another request won. `DELETE` erases the request and keeps the seat: `204`, even when there was none, `404`, `409`. |
| `POST` | `/MakeUp` | The participant marked absent only. Body: `enrollmentId`, the missed `trainingOccurrenceId` and, if they have one in mind, `wishedClass` with its `trainingSessionId` and `trainingOccurrenceId`. Asks to make up that class. `201` with the request's identifier and the enrollment's `Location`, `400` (`MakeUp.NotAnAbsence`, `MakeUp.AbsenceNotReported`, `MakeUp.TooLate`, `MakeUp.InvalidHost`), `404`, `409` when a request is open or the class is made up already (`MakeUp.AlreadyOpen`, `MakeUp.AlreadyMadeUp`), its three proposals were used (`MakeUp.NoProposalLeft`) or the enrollment ended ([ADR 0200](docs/adr/0200-make-up-a-missed-class-as-a-guest-of-another-session.md)) |
| `GET` | `/MakeUp/classes/{enrollmentId}/{trainingOccurrenceId}` | The same participant only. One page of the classes that could make up the missed one, soonest first, without the way in. `200`, `400`, `404`. |
| `POST` | `/MakeUp/{makeUpId}/confirmation` | The same participant only. Body: the `expectedStart` read, the `seat`, and the `travelAcknowledgment` of a short trip. Keeps the place held on that date, or exchanges it for the other kind of seat. `204`, `400` (`TrainingSession.SeatsExhausted` when that other seat is not free, `TrainingSession.TravelWarning`, an overlap), `404`, `409` when the proposal expired, the class moved or started, or another change came first (`MakeUp.ProposalExpired`, `MakeUp.Changed`, `MakeUp.ClassStarted`). |
| `DELETE` | `/MakeUp/{makeUpId}` | The same participant only. Takes back the request, or gives the place back until the class starts. Once a class was proposed, this uses one of the three proposals, unless the trainer moved that class and the new date is still unanswered, or it has no date or no trainer at that moment. `204`, also on a repeat, `400`, `404`, `409`. |
| `GET` | `/MakeUpRequest` | A trainer, suspended or not. One page of the make-ups that await an answer or a confirmation, or are booked ahead, for the trainings of their published sessions, oldest request first, each with the participant's name, the class missed, the one wished for or proposed, the seat held and `proposalsLeft`. `200`, `400`. |
| `POST` | `/MakeUpRequest/{makeUpId}/proposal` | The active trainer of the host session. Body: `trainingSessionId` and `trainingOccurrenceId` of the class they judge equivalent. Holds one place there for three days, never past its start: in the room while it has one, and otherwise remotely in a hybrid session. `204`, `400` (`MakeUp.InvalidHost`, `MakeUp.TooLate`, `MakeUp.PlaceAlreadyHeld` when the participant already has a make-up place in that class, `TrainingSession.SeatsExhausted`, `TrainingSession.GuestsLeaveTooFewSeats`, `TrainingSession.EnrollmentNotOpen`), `403`, `404` for somebody else's session, `409` when it was answered meanwhile (`MakeUp.Changed`), its three proposals were used (`MakeUp.NoProposalLeft`) or another change came first ([ADR 0211](docs/adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)). |
| `POST` | `/MakeUpRequest/{makeUpId}/refusal` | An active trainer with a published session of that training. No body. `204`, `400`, `403`, `404`, `409`. |
| `POST` | `/Enrollment/{enrollmentId}/reconfirm?firstScheduleId={revision}` | The holder replies for the revision in `reconfirmationScheduleId` during the seven days before the first class. Returns `204` even on a repeat, `400` for invalid input, `404` for another holder or `409` for an unavailable schedule or a lost race. The trainer reads `reconfirmedCount` and `pendingCount` on session detail (ENR-59). |
| `POST` | `/Enrollment/{enrollmentId}/withdraw` | The enrollment's participant only. No body. Gives the seat back, until the session's first occurrence starts; enrollment does not reopen for it after the close. The full agreed price is owed at least seven days before the first dated class or while all dates are pending, unless a late transfer forfeited that refund (FIN-28, [ADR 0227](docs/adr/0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md)). `?refundExpected=true` says the participant was told so, and a refund no longer due is then refused. `204`, `400` (`Enrollment.SessionStarted`, a canceled or a completed session, which answers first), `404` for somebody else's enrollment or a session gone since, `409` when already withdrawn (`Enrollment.NotActive`), when the refund expected is no longer due (`Enrollment.RefundNoLongerDue`) or another request changed the session first |
| `POST` | `/Enrollment/{enrollmentId}/leave` | The participant alone can leave a session in progress. A successful response (`204`) ends access immediately and preserves past attendance. A stale request cannot release a second seat. |
| `PUT` | `/Enrollment/{enrollmentId}/feedback` | The enrollment's participant only. Gives their answer, or replaces it whole. Body: `trainer` and `training`, each with `stars` from 1 to 5 and an optional `comment` of 1,000 characters at most. It counts at once. `204`, `400` (`FeedbackAnswer.InvalidRating`, `FeedbackAnswer.CommentTooLong`, `FeedbackSurvey.Closed`, `FeedbackSurvey.NotInvited`, `FeedbackAnswer.Suspended` while three warnings suspend the caller, stars alone included, `FeedbackAnswer.Removed` once the administration removed the answer, or a rating missing or fractional), `404` without a survey or for somebody else's enrollment, `409` when another request saved the same answer at the same time. |
| `GET` | `/Enrollment/{enrollmentId}/feedback` | The enrollment's participant only, their own answer: `trainer`, `training`, `closesAt` and `canChange`. `200`, `404` when there is none or it is somebody else's. The enrollment's reads carry `feedback`, with `closesAt`, `answered`, `removed`, `canComment` and `suspendedUntil`, null unless the caller is suspended, while the survey is open to them and for as long as their answer exists or the administration keeps it as removed. |
| `DELETE` | `/Enrollment/{enrollmentId}/feedback` | The enrollment's participant only. No body. Deletes their answer, also after the closing. `204`, `404` when there is none or it is somebody else's, `409` when another request changed it first. |
| `GET` | `/Feedback/{trainingSessionId}` | The session's trainer only. `200` with `closesAt` and the `trainer` and `training` averages, both absent until somebody has answered. Neither the comments, nor the number of answers, nor who gave them. `404` without a survey. |
| `GET` | `/FeedbackRight` | Any member, about themselves alone. `200` with `canAnswer`, `suspendedUntil`, null without a suspension, and `activeWarnings`, each with `decidedAt`, `endsAt` and `ground`. Never the removed words, the session or who decided. Sent with `Cache-Control: no-store`. |
| `GET` | `/Administration/feedback` | Administrator only. One page of surveyed sessions, the latest survey to close first, each with the same reading. |
| `POST` | `/CommentReport/{commentId}` | Anybody, without a token. Body: `ground`, `Insulting` or `Discriminatory`. The comment stays readable. `204` also when it already waits, `400` (`FeedbackAnswer.UnknownGround`), `404` without such a comment, `409` when the administration kept it as it stands (`FeedbackAnswer.CommentKept`) or it changed at the same time. |
| `GET` | `/Administration/comment-reports?status={status}` | Administrator only. One page of reported comments: `Pending`, the default, the oldest first, or `Kept` or `Removed`, the latest decision first. Each with both comments of its answer, who decided and the searches made. Never who wrote it. |
| `GET` | `/Administration/comment-reports/{commentReportId}` | Administrator only. `200` with one of them and its `ETag`, `404`. |
| `POST` | `/Administration/comment-reports/{commentReportId}/decision` | Administrator only, with the `ETag` in `If-Match`. Body: `decision`, `Kept` or `Removed`. Removing takes the whole answer and warns its author. `200` with the report, `400` (`FeedbackAnswer.UnknownDecision`), `404`, `409` when it was already decided (`FeedbackAnswer.ReportAlreadyDecided`), `412` when the answer changed since it was read, `428` without `If-Match`. |
| `POST` | `/Administration/comment-reports/{commentReportId}/author-searches` | Administrator only. Body: `reason`, 1 to 500 characters. Records the search. `201` with its ID and its `Location`, `400` (`AuthorSearch.InvalidReason`), `404`, `409` for a comment that was not removed (`AuthorSearch.CommentNotRemoved`) or whose author is no longer known (`AuthorSearch.AuthorForgotten`). |
| `GET` | `/Administration/comment-reports/{commentReportId}/author-searches/{authorSearchId}` | The administrator who made that search only. `200` with `memberId`, `404` for anybody else's search and once the account is erased. |
| `GET` | `/Administration/room-closures` | Administrator only. One page of closures, the latest period first, each with its author, its reason and the classes still booked in its rooms. |
| `POST` | `/Administration/room-closures` | Administrator only. Body: `rooms` (1 to 50 codes), `firstDay`, `lastDay` and `reason`. Closes the rooms for those whole days and moves no class. `201` with the closure's ID and its `Location`, `400` (`RoomClosure.InvalidRooms`, `RoomClosure.InvalidPeriod`, `RoomClosure.InvalidReason`, `RoomClosure.AlreadyOver`). A booking of a closed room is then refused with `RoomClosure.RoomClosed`. |
| `GET` | `/Administration/room-closures/{roomClosureId}` | Administrator only. `200` with one closure, `404`. |
| `POST` | `/Administration/room-closures/{roomClosureId}/lift` | Administrator only. No body. Opens the rooms again. `204`, `400`, `404`, `409` when it was already lifted (`RoomClosure.AlreadyLifted`), is over (`RoomClosure.AlreadyOver`) or changed meanwhile. |
| `POST` | `/Administration/trainers/{trainerId}/suspend` | Administrator only. The body carries the reason. `204`, `400` when the reason is empty or over 500 characters, `404`, `409` when the trainer was already suspended |
| `POST` | `/Administration/trainers/{trainerId}/reinstate` | Administrator only. No body. `204`, `400`, `404`, `409` when the trainer was not under sanction |
| `POST` | `/Administration/trainings/{trainingId}/withhold` | Administrator only. The body carries the reason. Takes the training out of public view where its owner cannot put it back (ADR 0052). `204`, `400`, `404`, `409` when it was already withheld |
| `POST` | `/Administration/trainings/{trainingId}/release` | Administrator only. No body. Lifts the interdiction; the training is a draft again, and publishing is the owner's call again. `204`, `400`, `404`, `409` when it was not withheld |
| `GET` | `/Administration/attendance/teaching-times` | Administrator only. Find reviewable teaching time by Brussels date (`day`, YYYY-MM-DD). The page lists titles, schedules and current durations without participant details. |
| `POST` | `/Administration/attendance/occurrences/{trainingOccurrenceId}/taught-minutes/corrections` | Administrator only. Send `expectedMinutes` (null for a presumption), corrected `minutes` and a private `reason` (1–500 trimmed characters). Returns `204`, `400` for an invalid correction, `404` for a missing sheet or `409` for a stale value or concurrent write. |
| `GET` | `/Administration/attendance/participants` | Administrator only. Find participants with recorded marks by exact `firstname` and `lastname`. Email distinguishes namesakes. |
| `GET` | `/Administration/attendance/participants/{participantId}/marks` | Administrator only. One page of recorded marks with training title and occurrence times. |
| `POST` | `/Administration/attendance/occurrences/{trainingOccurrenceId}/enrollments/{enrollmentId}/corrections` | Administrator only. Send `expectedMark`, a different `mark` and a private `reason` (1–500 trimmed characters). Returns `204`, `400` for invalid corrections, `404` for a missing sheet or entry, `409` for a stale mark or concurrent write. |
| `GET` | `/Administration/trainers` | Administrator only. One page of trainers, newest first. `?status=` (`Active`, `Suspended`), `?search=` on the name or the contact address, `?page=`, `?pageSize=`. `200`, `400` when the status names nothing or the page is out of range |
| `GET` | `/Administration/trainings` | Administrator only. One page of trainings across every trainer, newest first. `?status=` (`Draft`, `Published`, `Withheld`), `?search=` on the title, `?page=`, `?pageSize=`. The term is a `LIKE '%term%'` over the write model, which the title had to stop being a value-converted column to allow ([ADR 0060](docs/adr/0060-look-inside-the-column-a-search-has-to-read.md)); the search that seeks is the catalog's, and it cannot answer this one. `200`, `400` when the status names nothing, the term is too long, or the page is out of range |
| `GET` | `/Catalog/trainings` | **Anonymous.** One page of the offered catalog, by title and shelf. `?term=` matched against the words of a title, each by prefix, through the search index rather than the trainings table — every word must match; `?topic=` naming a shelf and repeatable, `?topic=Design&topic=Programming` answering whatever sits on **at least one** of them, each refused when the domain does not spell it (ADR 0069, ADR 0080); `?sort=` choosing one of the two published orders — `newest`, by the first publication and the default since the catalog became the front door, or `title` (ADR 0071, ADR 0074, ADR 0226); `?page=`, `?pageSize=`. `200`, `400` when the term is longer than a title, a topic or the sort is unknown, or the page is out of range (ADR 0059) |
| `GET` | `/Catalog/trainings/{trainingId:guid}` | **Anonymous.** One offered training in full: its title, its topics, its description, its prerequisites, its acquired skills, the price its trainer suggests with and without VAT when there is one, and the trainer who offers it — named for printing, identified so the name links to their page (ADR 0070). Whether it may be shown comes from the search index; what it says comes from the write model, read now rather than copied — no fact carries a trainer's rename, so an indexed name would be one nothing refreshes. `200`, `400`, `404` for a training that does not exist **and** for one that is no longer on offer, which are deliberately the same answer ([ADR 0062](docs/adr/0062-let-the-proxy-forward-one-family-of-paths-without-a-token.md)) |
| `GET` | `/Catalog/trainings/{trainingId:guid}/photo/{photoId:guid}` | **Anonymous.** The portrait of the trainer who offers this training. The address names a training and a photo and never a person, which is both what a visitor can have been given and what makes `immutable` true — a replacement mints a new photo identity, so these bytes never change. Four ways to answer `404` and they are one answer: no such training, none on offer, a photo that is not the owner's current one, and a portrait carrying no proof that the camera's metadata was ever stripped from it. `200`, `304`, `400`, `404` ([ADR 0063](docs/adr/0063-strip-the-metadata-before-the-bytes-are-stored.md)) |
| `GET` | `/Administration/Outbox/poison` | Administrator only. One page of the integration events delivery gave up on, oldest fact first, each with its last error and the consumers a retry would skip. The payload is deliberately not published. `?page=`, `?pageSize=`. `200`, `400` when the page is out of range ([ADR 0061](docs/adr/0061-give-the-poison-a-url-and-an-operator-a-way-back-in.md)) |
| `GET` | `/Catalog/topics` | **Anonymous.** The catalog's facets: each topic at least one matching training declares, with its count, alphabetically. `?term=` counts them under the search a visitor has typed, read exactly as `/Catalog/trainings` reads it — both narrow through one method, so a facet never promises a shelf the search would answer empty. It takes no topic: under a widening filter every ticked shelf would report the size of the whole selection. A topic nothing matching declares is absent rather than zero (ADR 0069, ADR 0080). `200`, `400` when the term is longer than a title |
| `POST` | `/Administration/Outbox/poison/{messageId}/requeue` | Administrator only. No body. Hands one poison message back to the delivery worker with a fresh budget; the delivery ledger is untouched, so the retry runs only the consumers still owed (ADR 0034). `204`, `400`, `404`, `409` when the message is still owed or was already delivered |
| `GET` | `/Catalog/trainers/{trainerId:guid}` | **Anonymous.** One offering trainer's public page: first name, last name, bio, the sanitized portrait's identity, and the offered trainings as catalog rows, alphabetically. Answers if and only if the search index holds at least one entry for this trainer — offered or invisible, so a person nobody registered, a suspended one and one with nothing published are the same `404`. `200`, `400`, `404` ([ADR 0070](docs/adr/0070-open-a-trainers-public-page.md)) |
| `GET` | `/Catalog/trainers/{trainerId:guid}/photo/{photoId:guid}` | **Anonymous.** The same sanitized portrait as the per-training address, at the profile's own: the trainer and the photo, which is what that page has in hand. The same four refusals in one `404` and the same forever-cache — the identity in the path is what makes `immutable` true (ADR 0063, ADR 0070). `200`, `304`, `400`, `404` |
| `POST` | `/Catalog/trainers/{trainerId:guid}/contact` | **Anonymous.** Carries a visitor's message to an offering trainer through the platform, never telling the visitor where it went: the body names the sender — `senderFirstname`, `senderLastname`, `senderEmailAddress` — the `message` and, from a training's page, the `trainingId` that prompted it. The trainer's address is read only at delivery, and the trainer answers by pressing reply. A filled honeypot is accepted and dropped; through the BFF, a configured Turnstile challenge is judged first ([ADR 0083](docs/adr/0083-ask-the-visitor-for-proof-where-their-address-is-real.md)). `202`, `400` when the message is malformed or its address is not one the domain accepts (`Trainer.InvalidEmail`), `404` for a trainer the catalog does not show or a training they do not offer ([ADR 0153](docs/adr/0153-open-the-catalogs-doors-only-to-what-the-catalog-shows.md)), `429` once this trainer has been written to twenty times in a minute ([ADR 0082](docs/adr/0082-let-a-visitor-reach-a-trainer-without-learning-their-address.md)) |

For onsite enrollment, invitation acceptance and seat changes, a short trip can return
`400` with `TrainingSession.TravelWarning`. Show the participant the private
`domainErrors[0].errorMessage`. If they agree, retry with `domainErrors[0].acknowledgment`
as the body's `travelAcknowledgment` or the `X-Travel-Acknowledgment` header for
invitation acceptance. The server checks again. A changed session version or trip requires a new
confirmation and an overlap always prevents the change (ENR-60).

164 endpoints, and not one of them lets a trainer open another trainer's private
attendance sheet. The two participant history reads expose eligible evaluations and refusals across
trainers without granting access to the underlying session (ADR 0171). The
forty-two under `/Administration` act on something that is not the caller's by authority, and are the
only ones that do — behind a role that is granted by hand and by no endpoint at all (ADR 0051). They are
grouped by the authority they exercise rather than by the resource they act on, which is what that
record says an administrator is: a permission, not a context. Six of them drive `Trainer` and
`Training`. Three support administrative attendance corrections (ADR 0169). One corrects attendance times (ATT-32). Seven cover participant lookup, reprimands, exclusion, documents and corrections (ADR 0181). Two list and review advance absence requests. Two handle attendance challenges (ATT-31), two cover teaching time, three arrange temporary cover and two decide on one occurrence, held elsewhere or canceled (ADR 0194, ADR 0195). One reads the practical needs shared for a session (ADR 0202). One reads the averages of the surveys (ADR 0220). Five read the reported comments, decide about one and look for an author (ADR 0222). Four close rooms, open them again and read the closures (ADR 0205). The last two drive no aggregate at all and administer the platform's own delivery
tables, the Catalog's outbox and Scheduling's read as one (ADR 0061, ADR 0132). Everything under `/Catalog`, `/OfferedSession` and `/Review` answers anybody, as do `/CommentReport` and the `/Auth`
doors that open or recover an account; what a visitor may be shown is decided by the search index,
by a training being on offer and by a session being open to newcomers, never by who asks
(ADR 0059, ADR 0128, ADR 0223), which is what makes
an anonymous read a different thing from the catalog reads below. There used to be
five more — `/Trainer/all`, `/Trainer/{id}`, `/Training/all`, `/Training/by-trainer/{id}` and
`/Training/by-topic/{topic}` — and between them they handed out every trainer's name, contact email
and bio to any authenticated caller, enumerable. Nothing in the application asked for them: the
front end reads the signed-in trainer's profile and that trainer's own trainings — and, on the two
administrative screens, every trainer and every training, which it asks for at `/Administration` and
is answered `403` anywhere else. They were removed rather than restricted, because a catalog read
scoped to one caller is not a catalog read.

**Two of them have come back, and the difference is the audience rather than the shape**
(ADR 0055). The two
`/Administration` listings serve the same columns `/Trainer/all` served — a name, a contact address
— to the one role that can act on them, and to nobody else: a trainer's token is answered `403` on
both, which is the whole of what makes them a different read. They are paged under the same cap as
every other list, filtered by a state the domain declares, and they exist because the four
administrative decisions take an identifier the catalog hands out only for what is on offer — and a
suspended trainer or a withheld training, which reinstating and releasing act on, never is (ADR 0059,
ADR 0070).

What could not be removed was locked instead. `GET /Training/{trainingId}` is what the edit form loads and
what a creation's `Location` points at, so it stays — with the owner written into the query rather
than checked after it. A training belonging to somebody else answers `404`, not `403`: a `403`
would confirm that the identifier names something real, which is itself what is being withheld.

The photo is the one read addressed by identifier rather than by `me`, and it answers the caller's
own portrait alone: a colleague's answers `404`, and is read where a visitor reads it, through the
catalog, while something of theirs is on offer
([ADR 0153](docs/adr/0153-open-the-catalogs-doors-only-to-what-the-catalog-shows.md)). It stayed
authenticated when the catalog opened, which turned out to be the
right shape rather than a step short of one: the public portraits are different addresses on a
different controller, each naming a photo beside the training or the offering trainer a visitor
already holds ([ADR 0063](docs/adr/0063-strip-the-metadata-before-the-bytes-are-stored.md), ADR 0070).
Only those say `immutable`, because only their addresses change when the picture does; this one says `max-age` with an
`ETag`, so a stale cache revalidates instead of being told a year-long lie. Writing is one verb,
`PUT`, because there is no third thing to do to a photo and because its idempotence makes a retried
five-megabyte upload safe.

A body past the request size limit answers `400`, not `413`, and that is a finding rather than an
oversight. The limit does stop the server reading an arbitrary payload — which is the property
worth having — but a body-read failure inside model binding never reaches an exception handler:
MVC folds it into model state and answers with an unbound file. A handler was written to publish
`413` in this API's problem shape, the integration suite established that nothing ever calls it,
and it was deleted rather than left to suggest a status the API cannot produce. No `If-Match`:
nothing is being edited against a version the caller read, so a lost race answers `409` rather than
a `412` no precondition was asked for.

Trainers are created only by a member choosing to become one, through `POST /Auth/become-trainer` —
there is no `POST /Trainer` — and the one door
out is the account's own: `POST /Auth/erase-account`, behind the caller's password
([ADR 0085](docs/adr/0085-let-the-account-erase-itself-trainings-and-all.md)). The administration
still deletes nobody, and that is the decision rather than a gap: what it holds is suspension,
which is reversible, and erasing a trainer is a right the account holds, not a sanction the
administration applies. The two endpoints acting
on a trainer's own profile are addressed as `me` rather than by identifier, which is also where
becoming a trainer's `Location` points, as registration's points at `/Auth/me`: the address of what
was created, from its creator's side.

**The word changes where the thing changes.** `me` names an identity: `/Auth/me` reads as the
account that is calling, and `/Trainer/me` as the trainer that account became ([ADR 0126](docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)). Under `/Training` it
named nothing, a caller not being a training, and the route said `me` regardless until a second one
appeared: two endpoints ending in the same word rewarded a careless reading with the wrong one.
Hence `GET /Training/my-trainings`. The asymmetry is the result and not an oversight — one addresses
a resource by who it is, the other selects a collection by whose it is, and one word for both is
what made the first of them ambiguous.

### Health

Beside the API's own operations, every host answers for its own health at two anonymous endpoints —
anonymous because their consumers are orchestrators and probes that hold no token, and because the
body carries nothing worth one:

- `GET /health/live` runs no checks: a `200 Healthy` means the process is up and routing, which is
  all a container restart decision should ever read.
- `GET /health/ready` runs five probes — the database, a signed single-key read of the object
  store, an SMTP connect-and-quit, one poison gauge over every outbox the host maps, and the pending migrations of every
  context the host registers, Identity's, the Catalog's and Scheduling's (ADR 0114) — and answers `{ "status": …, "checks": [{ "name": …, "status": … }] }`. Names and
  statuses, nothing else: no description, no exception, no duration ever leaves on this route, and
  a unit test holds the writer to that. `Degraded` means poison messages are waiting for an
  operator while the host still serves; the failure of any other probe is `Unhealthy`. The gauge says
  *how many*, and `/Administration/Outbox/poison` says *which* — the listing an operator acts on
  (ADR 0061).

  The schema probe is what makes ADR 0003 enforceable rather than merely logged: outside
  Development a host applies no migration, and one whose database is behind now stops receiving
  traffic instead of announcing it to a log nobody is reading. It re-reads on every poll and caches
  nothing, so readiness goes green on its own once the schema is applied out of band — no restart.
  See [ADR 0045](docs/adr/0045-fail-readiness-while-a-migration-is-pending.md).

The pair is wired once in `Shared.Api` (`AddApiHealth`/`MapApiHealth`), so neither API host can
answer less than the other; the BFF, whose world is the layered API, answers `/health/live` only.
The serving surface ships entirely in the ASP.NET Core shared framework and costs no package.

In **Development only** — the same bargain as Scalar's reference UI — each API host also serves a
dashboard at `/healthchecks-ui` (the Xabaril `AspNetCore.HealthChecks.UI` packages, the one place
they may be named): a page polling the same five probes every ten seconds through its own
detailed endpoint, `/health/ui`, whose richer body — descriptions, durations, exceptions — is
exactly what stays off the anonymous production surface. Its history is in-memory and forgets on
restart, deliberately. See
[ADR 0037](docs/adr/0037-answer-for-the-hosts-health-at-two-endpoints.md).

---

## Observability

Every host exports traces, metrics and logs over OTLP, wired once in `Shared.Api`
(`AddApiTelemetry`) and switched by one setting: a blank `Telemetry:OtlpEndpoint` registers no
pipeline at all, which is what CI and the test suites run under. The BFF carries its own small
counterpart, because the proxy propagates the W3C trace context to the API whether or not anything
records — an untraced BFF would leave every API trace pointing at a parent span no backend ever
received. Custom instrumentation everywhere speaks the BCL's `ActivitySource` and `Meter`; only
the seam references OpenTelemetry, and an architecture rule keeps it there. See
[ADR 0095](docs/adr/0095-observe-every-host-with-opentelemetry-through-one-seam.md).

What travels is deliberate ([ADR 0096](docs/adr/0096-name-the-operation-once-and-bound-every-tag.md)):

- **Traces.** The platform's request, dependency and SQL spans; a span per command and query on
  the CQRS host, named by the message type and opened by one pipeline behavior ahead of
  validation, so a rejected command counts as a failed command with its `error.code` — the
  layered host's operations are its HTTP routes, deliberately. Health probes and the outbox's
  empty polls are filtered out, so what remains is signal.
- **Metrics.** `traininghub.*` duration histograms for commands, queries, outbox deliveries and
  SMTP sends — each carrying count, failure rate and latency at once — a poison counter, and
  `traininghub.facts.delivered` by wire name, which is the business surface: trainings created,
  trainers suspended, verifications requested, read where every committed fact already passes.
  Every tag comes from a set the code closes; no identifier, address or URL is ever a tag.
- **Logs.** The same Serilog pipeline as ever (ADR 0026), with an OTLP sink beside the console
  and the files: structured properties, the caller stamp of ADR 0027, and the trace identifiers
  that make a log line findable from its span. Identity lives here and only here — spans and
  metrics stay identity-free.

The outbox carries the story across the asynchronous gap
([ADR 0097](docs/adr/0097-link-the-delivery-to-the-trace-that-committed-the-fact.md)): each
envelope stores the `traceparent` of the operation that committed it, and every delivery attempt
is a new trace whose root span links back — never a child, because a retry minutes later is not
part of a request that has long answered. Below the delivery root, one span per consumer shows
what the ledger settled and what a retry still owes, with the SMTP send inside.

To see it: name a relay for the CQRS host ([Sending real email](#sending-real-email)), run
`./scripts/start-dependencies.sh` and the host, register with an address you read, open the verification
link it receives, become a trainer and create a training, then open the Aspire Dashboard at
<http://localhost:18888>. The request trace holds the command span and its SQL; the linked
`Deliver TrainingCreated` trace holds the consumer span that indexes it, and `Deliver TrainerCreated`
the welcome email's `SendEmail`. Stop the `aspire-dashboard` container and create another training
to see the failure behavior: the request answers exactly as before — telemetry is an observer here,
never a dependency.

Sampling is `Telemetry:TracesSampleRatio` through the standard parent-based ratio sampler — one
in Development, a dial in production; spans continuing a sampled trace stay sampled, so a trace
is always whole.

---

## Tech stack

| Package | Role |
|---|---|
| `Microsoft.EntityFrameworkCore.SqlServer` | Persistence, complex properties, JSON complex collections and documents, value conversions, `rowversion` concurrency token |
| `Mediator` (`Mediator.Abstractions` + source generator) | Source-generated dispatch for domain events, commands and queries — no reflection at runtime |
| `FluentValidation` | Request validation in the CQRS stack, wired as a pipeline behavior |
| `EmailValidation` | Email format checking inside the `Email` value object |
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | User accounts, password hashing, lockout |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | Bearer token authentication |
| `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore` | The OpenAPI document and its reference UI |
| `MudBlazor` | Component library of the Blazor WebAssembly front end |
| `Serilog.AspNetCore` | The API hosts' logging — console and rolling text files, tuned by the typed `ApiLogging` options ([ADR 0026](docs/adr/0026-log-with-serilog-to-console-and-files-through-typed-options.md)) |
| `OpenTelemetry.Extensions.Hosting`, the OTLP exporter, and the ASP.NET Core, HttpClient, runtime and SqlClient bridges | The telemetry pipeline — traces and metrics over OTLP, wired by the one seam allowed to name the library, off while `Telemetry:OtlpEndpoint` is blank ([ADR 0095](docs/adr/0095-observe-every-host-with-opentelemetry-through-one-seam.md)) |
| `Serilog.Sinks.OpenTelemetry` | The OTLP sibling of the two text sinks — log lines reach the aggregator with their properties, their caller stamp and the trace identifiers that make them findable from a span ([ADR 0095](docs/adr/0095-observe-every-host-with-opentelemetry-through-one-seam.md)) |
| `AspNetCore.HealthChecks.UI`, `.UI.Client`, `.UI.InMemory.Storage` | The health dashboard at `/healthchecks-ui`, Development only, with `IdentityModel` beside them because the collector needs it and its package does not declare it — the probes it watches stay hand-rolled ([ADR 0037](docs/adr/0037-answer-for-the-hosts-health-at-two-endpoints.md)) |
| `Yarp.ReverseProxy` | The BFF's proxy — forwards `/api` to the REST API and attaches the access token from the session cookie |
| `bunit` | Renders a Blazor component in-process, so the profile page's client-side decisions are tested rather than only clicked |
| `xunit`, `AwesomeAssertions`, `Moq` | Testing — `AwesomeAssertions` is the Apache 2.0 community fork of FluentAssertions, whose 8.x line moved to a commercial license |
| `Microsoft.CodeAnalysis.CSharp` | Binds the sources again for the architecture rules that need a local variable's type, which a `var` leaves unsaid ([ADR 0131](docs/adr/0131-say-result-in-the-name-of-a-variable-that-holds-one.md)) |
| `Microsoft.EntityFrameworkCore.Sqlite` | A relational store without a server, for the unit-side persistence suites |
| `SkiaSharp` | Re-encodes an uploaded portrait without its metadata ([ADR 0063](docs/adr/0063-strip-the-metadata-before-the-bytes-are-stored.md)) |
| `NetArchTest.eNhancedEdition` | The engine of the dependency half of the architecture rules — the maintained fork of NetArchTest, which is how the records become the executable rules in `TrainingHub.Architecture.Tests` |
| `Microsoft.EntityFrameworkCore.InMemory` | A `DbContext` without a server, for the unit-side tests that need EF's change tracker but not SQL Server — and, pinned to the EF 11 build, the provider the health dashboard's store runs on |
| `AWSSDK.S3` | The object store photos live in — pointed at a SeaweedFS container locally, and at any S3-compatible provider by configuration |
| `MailKit` | The SMTP client the emails leave through — pointed at whatever relay the `Smtp` section names ([ADR 0031](docs/adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md), [ADR 0217](docs/adr/0217-name-a-relay-and-ship-no-mail-server.md)) |
| `Testcontainers`, `Testcontainers.MsSql` | A real SQL Server and a real object store per integration test run |
| `Respawn` | Database reset between integration tests |

Versions are managed centrally in `Directory.Packages.props` — projects reference packages
without a version attribute, every version is exact, and transitive pinning is enabled.

---

## Getting started

### Prerequisites

- **.NET SDK 11**
- **Docker** — for SQL Server, the object store and the telemetry dashboard, for the three
  application images, and required by the integration tests
- **An SMTP relay** — only to receive the emails the application sends. The hosts start and serve
  without one, and [Sending real email](#sending-real-email) says what is out of reach until then
- **A TLS certificate for the BFF container** — only when running the whole stack in containers
  (the full profile below); the dependencies-only workflow needs none. Exported once from the
  certificate the SDK already installed on this machine:

  ```bash
  dotnet dev-certs https --trust                                        # once per machine
  dotnet dev-certs https -ep docker/https/traininghub.pfx -p 'Password@'
  ```

  It is never versioned — `.gitignore` and `.dockerignore` both exclude it, for the reason they
  exclude `appsettings.Local.json`. Without it the `bff` container refuses to start, which is the
  right way round: its session cookie is `__Host-` prefixed and `Secure`, so a browser stores none
  of it over plain HTTP, and a container serving HTTP would render every page and sign nobody in.
  See [ADR 0065](docs/adr/0065-ship-every-host-as-an-image-and-build-them-in-the-pipeline.md).

  On Linux, `chmod 644` the exported file: the export writes it readable by its owner alone, the
  container runs the host as a non-root user, and the bind mount carries the host's permissions —
  so the `bff` container dies on startup with `UnauthorizedAccessException` reading a certificate
  that is right there. Docker Desktop's file sharing relaxes permissions, which is why the same
  compose file starts on a Mac and crashes on a Linux box.

### Run the dependencies

```bash
./scripts/start-dependencies.sh      # or: docker compose up -d --wait
```

This is the daily command, and it is the bare compose up on purpose: the three host services sit
behind the `full` profile, so what starts is the three dependencies alone — no image is built and
no application container is created ([ADR 0075](docs/adr/0075-give-the-bare-compose-up-to-the-developer.md)).
The script adds `--wait`, so it returns only once every healthcheck has passed, and prints where
each dependency listens:

| Dependency | Container | Ports on the host |
|---|---|---|
| SQL Server 2025 | `sqlserver` | `1433` (`sa` / `Password@`) |
| SeaweedFS, the object store photos live in | `seaweedfs` | `8333` (S3), `9333` (the master's own UI) |
| The Aspire Dashboard, the telemetry sink | `aspire-dashboard` | `4317` (OTLP), `18888` (web UI) |

The hosts are then run from an IDE or `dotnet run` (below) and reach the containers over those
ports — every `appsettings.Development.json` already points at `localhost`. To check the
dependencies by hand: `docker compose ps` shows every checked dependency `healthy` (the telemetry
dashboard carries no probe — its image is shell-less, and nothing waits on it anyway), the store's
own view is <http://localhost:9333>, and the telemetry lands at <http://localhost:18888>. Stopping
them is `docker compose down`; the SQL Server and SeaweedFS volumes survive it, so the data is still
there on the next start. The dashboard forgets on restart, deliberately: telemetry history belongs
to a production deployment's backend.

SQL Server 2025 sometimes crashes while its process starts, a defect of the image whose fix is
announced for CU12. The command then ends with `container sqlserver exited (1)`, and the crash
leaves damaged files in the volume. Run `docker compose down -v`, which empties the local database
and the photo store, then start again.

None of the three is a mail server. The relay the emails leave through is each developer's to name
([Sending real email](#sending-real-email)).

SeaweedFS rather than MinIO, whose community repository was archived in April 2026 and publishes
no binaries; both speak S3, and the API talks to whichever through `AWSSDK.S3`, so the provider is
four configuration values rather than a rewrite. The bucket is created at startup when
`ObjectStorage:CreateBucketOnStartup` says so, which the committed Development settings and the
compose file do, in the same spirit as the migrations below. See
[ADR 0021](docs/adr/0021-store-a-photo-beside-the-row-that-names-it.md).

### Or run everything

```bash
docker compose --profile full up -d --build
```

Same three dependencies, plus an image per host: the layered API on <http://localhost:5085>, the
CQRS API on <http://localhost:5086>, and the BFF — the one a browser opens — on
<https://localhost:7068>. Six containers, and each checked one answers for itself: since
ADR 0037 the compose file polls the dependencies and the hosts alike, so `docker compose ps`
shows `healthy` rather than merely running. This is the profile that needs the TLS certificate
from the prerequisites, because the BFF runs in a container here. The two APIs take their mail relay
from the shell or from a `.env` file ([Sending real email](#sending-real-email)).

Two things are worth knowing before the first run. The CQRS host waits for the layered one rather
than starting beside it, because in `Development` both apply their migrations at startup against one
database, and starting together is the race on DDL [ADR 0003](docs/adr/0003-apply-migrations-on-startup-in-development-only.md)
exists to avoid. And only the BFF serves TLS: the two APIs speak plain HTTP, which is all a caller
inside the compose network needs. See
[ADR 0065](docs/adr/0065-ship-every-host-as-an-image-and-build-them-in-the-pipeline.md).

The pipeline builds all three images on every commit — building is the whole check, since what goes
wrong in a Dockerfile of this shape fails at build time or never — and pushes none of them: no
registry is chosen, and neither is a deployment target. They are built in a job of their own, one
runner per image, beside the build and the tests rather than after them, since no test reads them
([ADR 0133](docs/adr/0133-build-the-images-beside-the-tests-one-runner-per-image.md)).

### Run an API

```bash
dotnet run --project src/DDD/TrainingHub.DDD.Host                    # https://localhost:7249
dotnet run --project src/DDDWithCqrs/TrainingHub.DDDWithCqrs.Host    # https://localhost:7048
```

**In `Development`**, both hosts apply their EF Core migrations at startup, for every context they
register — the Catalog's, Scheduling's and Identity's alike — so no manual `dotnet ef database update` is needed — and each host serves
its OpenAPI document at `/openapi/v1.json`, a Scalar reference UI alongside it, and the health
dashboard at `/healthchecks-ui`.

Everywhere else they apply nothing: the schema is brought up to date out of band, as a step of the
release, and startup names any pending migration in the log, while `/health/ready` answers
`Unhealthy` until it is applied
([ADR 0045](docs/adr/0045-fail-readiness-while-a-migration-is-pending.md)). Migrating from the process that
serves requests means concurrent instances racing on DDL, standing DDL rights for the application,
and a schema change that stopping the process cannot undo. See
[ADR 0003](docs/adr/0003-apply-migrations-on-startup-in-development-only.md).

The Blazor front end runs with:

```bash
dotnet run --project src/Web/TrainingHub.Blazor   # https://localhost:7067
```

It needs the layered API above to be running, since it forwards to it. **HTTPS is not optional
here**: the session cookie is `Secure` and uses the `__Host-` prefix, so it is simply not set over
plain HTTP and sign-in would appear to do nothing. There is only an `https` launch profile for that
reason.

### Configuration

Each API expects:

| Key | Purpose |
|---|---|
| `ConnectionStrings:TrainingContext` | SQL Server connection, used by every context — the Catalog's, Scheduling's and Identity's — because they share one database ([ADR 0114](docs/adr/0114-give-each-bounded-context-a-persistence-of-its-own.md)) |
| `Jwt:Key` | Signing key. The host **fails fast at startup** with an explicit message when it is missing |
| `Jwt:Issuer`, `Jwt:Audience` | Token validation parameters |
| `Jwt:ExpireMinutes` | Token lifetime |
| `Cors:AllowedOrigins` | Origins allowed to call the API from a browser. Absent or empty means no cross-origin caller is accepted, and the host logs a warning at startup |
| `ObjectStorage:ServiceUrl` | The S3 endpoint photos are stored at. The host **fails fast at startup** when it is missing |
| `ObjectStorage:BucketName` | The bucket they go in. Also required at startup |
| `ObjectStorage:AccessKey`, `ObjectStorage:SecretKey` | Credentials. They must match an identity in `docker/seaweedfs-s3.json`: started without that file SeaweedFS accepts anonymous requests and **refuses signed ones**, so an SDK — which signs everything — gets a 500 per upload from a container that reports itself healthy |
| `ObjectStorage:CreateBucketOnStartup` | Creates the bucket when absent. On for the local container, which comes up empty; off elsewhere, where a bucket is provisioned once by whoever owns the account |
| `Smtp:Host`, `Smtp:Port`, `Smtp:SenderAddress` | The mail server the outbox consumers deliver through, and the identity messages are sent as. All three **fail fast at startup** when missing ([ADR 0031](docs/adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md)) |
| `Smtp:SenderName`, `Smtp:Username`, `Smtp:Password`, `Smtp:UseStartTls` | Optional: a display name, credentials for a relay that wants them (they travel as a pair or not at all), and STARTTLS for one reached across a real network. The committed Development values name a relay on `localhost:587` that wants STARTTLS, and no credentials |
| `ApiLogging:*` | The Serilog pipeline both hosts share: `Path`, `RollingInterval`, `RetainedFileCountLimit`, `MinimumLevel`, `LevelOverrides`, `WriteToFile`. Every key has a working default — a host with no section logs to the console and to daily files under `logs/` ([ADR 0026](docs/adr/0026-log-with-serilog-to-console-and-files-through-typed-options.md)) |
| `Telemetry:OtlpEndpoint`, `Telemetry:TracesSampleRatio` | Where the OTLP exporter sends — the committed Development value names the local dashboard, and blank or absent turns telemetry off entirely, which is the default everywhere else — and the fraction of new traces sampled, one by default. A wrong value **fails fast at startup** even while telemetry is off. The BFF reads the same section ([ADR 0095](docs/adr/0095-observe-every-host-with-opentelemetry-through-one-seam.md)) |
| `Outbox:*` | How eagerly each host's delivery workers — one per outbox, the Catalog's and Scheduling's — drain them, and how patiently they retry: `PollInterval`, `BatchSize`, `MaxAttempts`, `LeaseDuration`, `RetryDelay` — the base of the doubling schedule a failed attempt books its next try on — and `RetentionPeriod`, past which delivered rows are swept while poison stays for the operator. Every knob has a working default (5 s, 20, 5 attempts, 30 s, 30 s, 14 days) and all fail fast at startup when non-positive ([ADR 0025](docs/adr/0025-deliver-the-outbox-with-a-hosted-service-in-each-host.md), [ADR 0033](docs/adr/0033-back-off-between-retries-log-the-poison-and-sweep-the-delivered-history.md)). `BatchSize` is the most messages one pass delivers, claimed one at a time, and `LeaseDuration` how long a claim holds once its worker stops renewing it ([ADR 0228](docs/adr/0228-claim-a-message-when-delivering-it-and-keep-the-claim-until-its-outcome.md)) |
| `OccurrenceReminder:*` | How often each host's reminder worker looks for the reminders owed, how many it settles per batch, and how long before an occurrence its reminder is owed: `PollInterval`, `BatchSize` and `LeadTime`, by default a minute, a hundred, and twenty-four hours, all failing fast at startup when non-positive ([ADR 0140](docs/adr/0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)) |
| `EnrollmentSettlement:*` | How often each host's settlement worker holds the sessions whose enrollment has closed to their minimum, and how many it settles per batch: `PollInterval` and `BatchSize`, by default a minute and fifty, both failing fast at startup when non-positive. `PollInterval` also decides how soon the place of a make-up proposal left without an answer is free again ([ADR 0121](docs/adr/0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md), [ADR 0211](docs/adr/0211-hold-a-place-for-a-make-up-class-from-its-proposal.md)) |
| `AttendanceSettlement:*` | How often each host's attendance worker presumes given the occurrences nobody attested seven days after they ended and completes the sessions whose every occurrence has an outcome, and how many it settles per batch: `PollInterval` and `BatchSize`, by default a minute and fifty, both failing fast at startup when non-positive ([ADR 0145](docs/adr/0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)) |
| `PublicSite:BaseAddress` | The public origin every emailed link is built on — the reset link, the verification link and the training a cancellation notice names — the BFF's address as a browser reaches it, which the API cannot derive from anything it knows about itself ([ADR 0084](docs/adr/0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md), [ADR 0137](docs/adr/0137-build-every-emailed-link-on-one-public-address.md)). Required, checked whole at startup: the committed Development value names the BFF run from an IDE, and the compose file overrides it for the containerized stack |

#### Local overrides

`appsettings.Local.json` is where a developer's machine says what the repository must not: an
optional, git-ignored file that every host — both APIs and the Blazor BFF — loads from its own
project directory **after every other source**, so whatever it says wins
([ADR 0035](docs/adr/0035-give-every-developer-a-git-ignored-local-overrides-file.md)). The
committed `appsettings.Development.json` describes a machine that runs the three dependencies from
`docker compose` and holds no secret; the local file adapts that description to one machine
without touching anyone else's.

It serves three purposes:

- **Secrets the repository leaves empty on purpose.** This repository is public, and a key
  committed to it is harvested within minutes. So the committed files carry no credential worth
  stealing: `Smtp:Username` and `Smtp:Password` are `null`, and so are `Turnstile:SiteKey` and
  `Turnstile:SecretKey`. A developer who names a mail relay, or turns the contact form's challenge
  on, writes those values here (see [Sending real email](#sending-real-email) and the Turnstile row
  below).
- **Values that differ from one machine to the next.** Another SQL Server instance, port or
  database, an object store installed without Docker, a relay of one's own, another origin for the BFF
  or the APIs, another username for the default administrator. Here the file replaces a committed
  value rather than filling an empty one.
- **Design time.** `dotnet ef` boots the host passed as `--startup-project` in the Development
  environment, so it reads `appsettings.Development.json` and then this file: a connection string
  declared here is the one the migrations are applied to.

The order the hosts read their configuration in, the last one winning:

1. `appsettings.json`
2. `appsettings.{Environment}.json`
3. user secrets, in Development
4. environment variables
5. the command line
6. `appsettings.Local.json`

A local file can therefore hold one key or a whole section; whatever it leaves out keeps its
committed value. One file per host, beside that host's `appsettings.json`: a key only the BFF reads
goes in `src/Web/TrainingHub.Blazor/appsettings.Local.json`, and one both APIs read goes in each of
their two project directories. The name is exact, a capital `L` included: the file is looked up
case-sensitively on Linux.

```jsonc
// src/DDD/TrainingHub.DDD.Host/appsettings.Local.json — never committed
{
  "ConnectionStrings": {
    "TrainingContext": "Server=localhost,1434;Database=TrainingHub;User Id=sa;Password=<yours>;TrustServerCertificate=True;MultipleActiveResultSets=True"
  },
  "Smtp": {
    "Host": "smtp-relay.brevo.com",
    "Port": 587,
    "UseStartTls": true,
    "SenderAddress": "the-address-you-verified",
    "Username": "your-relay-login",
    "Password": "<the SMTP key>"
  }
}
```

What it never reaches is deliberate. The file is git-ignored and excluded from the Docker build
context, so a container never sees it: the compose services take their values as environment
variables instead, `ConnectionStrings__TrainingContext`, `Smtp__Password` and so on. The
integration suites remove it before they start, so a local override never changes what the tests
prove. And a value every developer needs belongs in `appsettings.Development.json`, where the next
person finds it, not in a file only one machine holds. User secrets remain an alternative for a
secret that should live outside the working tree altogether.

#### The default administrator

There is one already, and it needs no setup:

| | |
|---|---|
| Username | `admin` |
| Password | `administrator-dev` |

A start-up seeder creates the account if it is missing and grants it the `Administrator` role,
reading `Administrator:Username` and `Administrator:Password` from the committed
`appsettings.Development.json`. Name another username in `appsettings.Local.json` to override it; an
account that already exists **keeps its password**, because this is a seeder and not a reset.

**It is a fixture, not a secret, and the environment gate is the whole of its safety.** The seeder
runs in **Development only** — the shape [ADR 0003](docs/adr/0003-apply-migrations-on-startup-in-development-only.md)
chose for applying migrations, and for the same reason — and two independent things must both hold
before it creates anything: the host runs as Development, and a configuration section that exists in
no other committed file names a password. Everywhere else the grant is a documented database
operation, and there is deliberately no endpoint that grants a role
([ADR 0051](docs/adr/0051-give-the-administrator-authority-not-a-context.md)).

It refuses nothing either: a password Identity rejects, or a username with no password to create it
from, is reported in the log and the host starts anyway.

**`admin` is nobody's trainer** — that is the point of it, not an omission. Its token carries no
`trainer_id`, so the trainer endpoints answer it `403`. What it can reach is its own: signing it into
the Blazor front end lands it on `/administration`, and its menu offers doors nobody else sees:
`/administration`, `/administration/trainers`, `/administration/trainings`,
`/administration/outbox`, `/administration/attendance`, `/administration/replacements`,
`/administration/feedback`, `/administration/comment-reports` and `/administration/room-closures`. The same authority is reachable through the API, `/scalar/v1` in
Development being the quickest way in.

#### A catalog to look at

An empty database proves nothing. Every screen in this product is correct over one row and exercised
by none of it: the pagination fits on one page, the search matches whatever was just typed into it,
the facets offer a single subject and nothing to combine it with, a trainer's profile holds one
training, and the newest-first order sorts a set of one. So a host running in Development writes a
catalog at start-up **while the database holds fewer than five hundred trainings**, and nothing has to
switch it on. Turning it off is one key, which no committed file names:

```bash
# in appsettings.Local.json, or as an environment variable for the compose stack
DevelopmentData__Enabled=false      # absent means on
```

It places **five hundred trainings**, across as many trainers as it takes to give each of them
between one and five — about a hundred and sixty people, with names, biographies written for their
area of expertise, generated portraits, and courses whose prerequisites match what their titles
promise. Around eight percent of the trainings are drafts their owner took back, another four percent
are drafts their owner never finished, four percent are withheld by the administration with a reason, and five percent of the trainers are under sanction, so every
administrative filter has something to show. The creation dates are spread over eighteen months.
Every training suggests a price drawn at random, from 200 to 3,000 euros excluding VAT at one of the
four Belgian rates, so the public page shows it and a new session starts from it
([ADR 0219](docs/adr/0219-give-every-training-of-the-development-catalog-a-random-price.md)).

**Every seeded account signs in with the password `traininghub-dev`**, a fixture the seeder holds as a
constant, so there is nothing to set up first. The usernames are `firstname.lastname`. Nothing about
Identity is relaxed to allow that word: the configured policy asks for twelve characters and neither a
digit nor a letter of either case nor a symbol, so it passes as written, through the production hasher.

Four things are worth knowing
([ADR 0079](docs/adr/0079-build-the-development-catalog-with-the-domain.md),
[ADR 0229](docs/adr/0229-seed-the-development-catalog-while-it-holds-fewer-than-five-hundred-trainings.md)):

- **It is idempotent and deletes nothing.** The accounts are named deterministically, so a trainer
  who already exists is skipped whole. A second run is a no-op; an interrupted one resumes, and two
  hosts started together share the work. A database seeded before the prices therefore keeps its
  trainings without one: start from an empty database to get them.
- **It builds the data with the domain.** Every trainer goes through `Trainer.Create`, every training
  through `Training.CreateAsync`, or `CreateDraftAsync` for an unfinished one, with the ports the application layer resolves, every
  portrait through the sanitizer and the object store. Nothing is inserted behind the aggregates'
  backs except the audit stamp, which the interceptor makes unreachable any other way.
- **About a hundred and sixty welcome emails are really sent**, and some twenty sanction notices
  beside them, one SMTP connection each, once the outbox worker starts. Every one goes to an address
  under `@traininghub.local`, where nobody receives mail, so **turn the seeding off before you name a
  real relay** on a database short of five hundred trainings:
  a relay holds undeliverable mail against its sender. Without a relay the messages are retried,
  then become poison and wait at `/administration/outbox`, which is the system working rather than
  failing. Name a relay on that database only once they are poison, and do not requeue them.

- **The first start takes longer**, since the catalog is written before the host answers.

It never runs outside Development, nor during the OpenAPI generation pass, which loads a host for
real.

#### Sending real email

The hosts deliver through the relay the `Smtp` section names, and this repository ships no mail
server ([ADR 0217](docs/adr/0217-name-a-relay-and-ship-no-mail-server.md)). The committed Development
settings name `localhost:587`. Until something answers there, or you name another relay, the hosts
start and serve, and three things differ:

- **The emails wait.** Each one stays in the outbox, is retried on the schedule `Outbox:*` sets, five
  attempts by default, and then becomes a poison message. An administrator can requeue it from
  `/administration/outbox` once a relay answers.
- **`/health/ready` answers `Unhealthy`**, because its SMTP probe reaches nothing. `/health/live`
  still answers `Healthy`.
- **Nobody can open a link that travels by email.** A new account cannot prove its address, so its
  holder can neither enroll in a session nor create a training, and a forgotten password cannot be
  reset. The default administrator and the accounts of
  [the sample catalog](#a-catalog-to-look-at) are created with a proven address and need no link.

Naming a relay is configuration, not a code change: that is the claim
[ADR 0031](docs/adr/0031-send-email-over-smtp-and-prove-it-against-a-real-server.md) makes. A relay
delivers for real, so register with addresses you own, and set `DevelopmentData__Enabled=false` first
if the database is short of five hundred trainings, or the sample catalog's emails go through it. With [Brevo](https://www.brevo.com)'s free
tier as the worked example (sign up, verify a sender address, generate an SMTP key — no domain, no
DNS):

```jsonc
// src/DDD/TrainingHub.DDD.Host/appsettings.Local.json — git-ignored, so the key never leaves the machine
{
  "Smtp": {
    "Host": "smtp-relay.brevo.com",
    "Port": 587,
    "UseStartTls": true,
    "SenderAddress": "the-address-you-verified",
    "Username": "your-brevo-login",
    "Password": "<the SMTP key>"
  }
}
```

The CQRS host reads the same section from its own `appsettings.Local.json`. When both hosts run, name
the relay in both: they deliver from the same outboxes, and whichever claims a message sends it.

Or, for secrets kept outside the working tree, the user-secrets alternative:

```bash
cd src/DDD/TrainingHub.DDD.Host
dotnet user-secrets init
dotnet user-secrets set "Smtp:Host" "smtp-relay.brevo.com"
dotnet user-secrets set "Smtp:Password" "<the SMTP key>"
# …and the remaining Smtp keys the same way.
```

The containers of the full profile see neither. `docker-compose.yaml` lists the `Smtp__` variables of
both APIs by name alone, and Compose gives them the values it finds in the shell or in a `.env` file
at the root of the repository, which is git-ignored and excluded from the Docker build context:

```bash
# .env — never committed; the single quotes keep a $ or a # in the key as it is
Smtp__Host=smtp-relay.brevo.com
Smtp__Port=587
Smtp__UseStartTls=true
Smtp__SenderAddress=the-address-you-verified
Smtp__Username=your-brevo-login
Smtp__Password='<the SMTP key>'
```

A variable set in neither place is not passed, and the container keeps the committed Development
value. Its `localhost` is then the container itself, where no relay answers.

Whichever you choose, never `appsettings.Development.json`: this repository is public and an SMTP key
committed to a public repository is harvested within minutes. Run the host and register, and the
link that proves the address arrives for real — check the junk folder, where an unknown sender's
first message often lands. Any relay speaking SMTP works the same way; Brevo is only the example
because its free tier asks for nothing beyond a verified sender address.

The Blazor **host** expects one key of its own, beside the optional Turnstile pair and the
`Telemetry` section it shares with the APIs:

| Key | Purpose |
|---|---|
| `Api:BaseAddress` | Address of the REST API the BFF forwards to |
| `Turnstile:SiteKey`, `Turnstile:SecretKey` | The BFF's Cloudflare Turnstile pair, guarding the contact form ([ADR 0083](docs/adr/0083-ask-the-visitor-for-proof-where-their-address-is-real.md)). Optional, and they travel as a pair or not at all: both absent — the default everywhere — runs the form without the challenge, and half a pair **fails fast at startup**. A deployment that wants the challenge creates its pair in a free Cloudflare account and supplies both keys together — `appsettings.Local.json` for a developer, environment variables for a container — and verification is then a real HTTPS call to `challenges.cloudflare.com` |

It lives in the host's `appsettings.Development.json` and **never reaches the browser**. The
WebAssembly application has no API address at all: it calls the origin that served it, and the host
decides what sits behind `/api`. That is the visible half of
[ADR 0009](docs/adr/0009-hold-the-access-token-in-the-bff-instead-of-the-browser.md) — the front end
cannot be pointed at the wrong backend, because it is not pointed at one. Like the API settings
above, the value sits in the environment-specific file — or in the host's own
`appsettings.Local.json` when a developer's backend lives elsewhere: a `localhost` address is a
development fact, and the host fails fast with an explicit message when the key is missing rather
than falling back to a default that would be wrong in production.

---

## Testing

```bash
# Unit tests — no infrastructure required
dotnet test --filter "FullyQualifiedName!~IntegrationTests"

# Integration tests — requires Docker
dotnet test --filter "FullyQualifiedName~IntegrationTests"
```

The two filters are exact inverses, so between them every test runs exactly once.

| Project | Scope |
|---|---|
| `TrainingHub.Shared.Catalog.Domain.Tests` | Aggregates, value objects, typed identifiers, `Result`, specifications, the page vocabulary's bounds and arithmetic |
| `TrainingHub.Shared.Scheduling.Domain.Tests` | The Scheduling domain: a session from draft to publication and back, and to cancellation, held once to its minimum when its enrollment closes, what the first enrollment freezes, the two kinds of reschedule on the exact edge of their notice, the seats of the room held to its capacity beside a remote room that has none, a participant's seat changed for one occurrence up to the second its forty-eight hours end and the room counted per occurrence, the trainer's calendar, a member enrolled at the session's price of the moment and refused for each reason the model gives, withdrawn until the first occurrence starts, and ended with a session that is canceled (ADR 0127, ADR 0135), a price held to the cent and to the four VAT rates and frozen by the first enrollment (ADR 0124), and every value object's refusals — the two nights a year the time in Brussels cannot be converted among them — what a session does when its training is withdrawn from its trainer: discarded, canceled, or kept for its participants and closed to anyone new, and what it announces — every cancellation with its cause and first occurrence, every moved occurrence with both schedules, never a note, and nothing when it refuses; and the attendance sheet: what an occurrence lists, the marks no one takes before it begins, the outcome that is recorded once, the presumption seven days on, a sheet that moves with its occurrence when the occurrence is rescheduled under way and stays put once it has its outcome (ADR 0150), and a session completed only when every occurrence has an outcome, which then refuses every change, a withdrawal or a change of seat included, as completed; and a missed class made up as a guest of another session, whose place is held from the proposal for three days and three proposals at most (ADR 0211) |
| `TrainingHub.DDD.Catalog.Application.Tests` | Application services, factories, mappers, domain event handlers — including the twelve that translate a domain event into an integration event — and seventeen of the sixty-nine post-commit consumers |
| `TrainingHub.DDDWithCqrs.Catalog.Tests` | Command handlers, validators, pipeline behaviors |
| `TrainingHub.DDD.Scheduling.Application.Tests` | The layered stack's Scheduling services against a real schema over SQLite: a session created for the caller's own training and refused for any other, an occurrence written to the session and the trainer's calendar together, and nothing written when either aggregate refuses; a session described on the version the caller read, and refused on any other; a session published only while its training is on offer, and unpublished back to a draft that keeps its hours; a session canceled for a cause or a draft discarded, its hours given back; an occurrence moved on the version read, removed, or rescheduled with its trace; a member enrolled, refused for each reason the model gives, withdrawn, and kept out of somebody else's enrollment, and the trainer's roster named from the accounts; a seat changed for one occurrence, counted for that occurrence alone, refused when the room is full for that occurrence or inside forty-eight hours, and a lost race for the room answered as a conflict (ADR 0142); and the sessions a training is offered in, with the seats left in the room (ADR 0128); and the attendance sheet opened, marked, closed or declared through the service, and read back, with somebody else's session answered as not found; and the status each refused survey answer leaves with |
| `TrainingHub.DDDWithCqrs.Scheduling.Tests` | Every Scheduling command handler of the CQRS stack under the same treatment, and its validators; enrolling, changing a seat for one occurrence and withdrawing through their handlers, read back through the enrollment, roster and offered-session query handlers; the attendance sheet through its four commands and its query; and the status each refused survey answer leaves with |
| `TrainingHub.Shared.Application.Tests` | The four consumers of the account's facts: the farewell an erasure leaves, the alarm a changed password rings, and the two links — reset and verification — each mailed in the language the account reads |
| `TrainingHub.Shared.Api.Tests` | Entity-tag encoding and parsing, the guard that keeps client generation away from a database, what the unhandled-exception handler is allowed to tell a caller, the transformers that describe an uploaded file inline and a served image as a file so a client generator recognizes each as one, the registration of the five policies about the account, the attribute that refuses an empty identifier, the administrator's seeder, the culture read from the header, the logging and telemetry options, the caller stamp the log enricher adds, the readiness writer held to names and statuses, the problem funnel, the current user read from the token's claims, and the token itself |
| `TrainingHub.Shared.Catalog.Api.Tests` | The catalog's side of the boundary: the standing policy's handler, the two policies registered beside the account's, the search request's mapping, the closed sets its contracts refuse to leave, the refusals read in the three languages, and the readiness probe read against the real migrations |
| `TrainingHub.Shared.Scheduling.Api.Tests` | Scheduling's side of the boundary: the calendar file a member downloads, its identifiers, sequence, instants, escaping and folded lines, in the three languages, and what it must never hold, and the refusals read in the same three languages |
| `TrainingHub.Shared.Infrastructure.Tests` | The auditable-entities interceptor — that it stamps, and reads the clock once per entity —, the outbox publisher observed through the change tracker, each context's outbox registered beside the others with a session, a publisher and a worker of its own, the table a claim reads from each context's model, one operator surface merging the poison of two outboxes and requeueing from either, the serializer's round trip for every registered event, the dispatcher held to its routing table, the envelope's state transitions, the notices about a session — a thank-you on completion, a cancellation told to its participants and to its trainer, a rescheduled occurrence, a seat taken or given back told to the trainer and confirmed to the member, a changed remote room, a reminder, and a seat changed for one occurrence told to the trainer and confirmed to the participant — in each reader's language and Brussels time (ADR 0132, ADR 0136, ADR 0139, ADR 0140, ADR 0143), the bucket bootstrapper, mostly for when it does nothing, and the reset credential's store: only a digest at rest, one row per account, a delete that consumes exactly once and refuses past the lifetime (ADR 0084); the verification credential's store and the account's language, the spans and metrics of an outbox delivery and an SMTP send, and the registry of migrated contexts |
| `TrainingHub.Shared.Scheduling.Infrastructure.Tests` | Scheduling's persistence, over SQLite, always written through one session and read through another: a session with every optional part and a draft with none, an occurrence added, moved, rescheduled and removed, a calendar's commitments, the session's own row written whenever one of its occurrences changes, a stored delivery the domain refuses failing the read by naming its column, each of Scheduling's seven consumers of what happens outside it — six of the Catalog's facts and the erasure of an account — delivered its fact against that store, the enrollments ended in the save that cancels their session, a cancellation stored as one document, the way in read from each participant's own seat, the sessions on offer, its own facts translated for its own outbox and its notices sent to the right addresses, the accounts holding a seat in a session, or in its remote room, read across the two stores, the remote room read as it stands when its change is announced, the reminders staged a day before each occurrence, once, and what one says read when it is written, an enrollment's mapping and named questions and the filtered index refusing a second seat, a change of seat written with its enrollment and counted on its day alone, the settlement of closed enrollments, the attendance sheet written and read back whole with its settlement worker's presumption and completion, the sheets a cancellation opens, the sheet a day moved while under way takes along with its marks, and the adapter that passes a session's question to the Catalog |
| `TrainingHub.Shared.Catalog.Infrastructure.Tests` | The catalog's persistence — over SQLite rather than a substitute — the names a page of trainings asks for by identifier, the read ports' adapters, the uniqueness of a title, the search index and its terms, the portrait sanitizer and the development dataset |
| `TrainingHub.Blazor.Bff.Tests` | The backend for frontend over HTTP: the cookie's flags and the expiry inside its ticket — unprotected and compared to the JWT's own —, the forgery guard on every method and origin attestation it distinguishes, the token attached to a forwarded call, the refusal to start without the API's address, its telemetry options, a denial rewritten as a status code, what signing out revokes and deletes, and the recovery door: both endpoints forwarding to the API, the forgery header demanded though they are anonymous, the per-visitor window's refusal that never reaches the API, and the problem document passed through on a refused reset (ADR 0084). And the account doors' own window, which a visitor's eleventh sign-in meets and a verification link shares (ADR 0156). And the erasure door: the session's own token attached by hand to the one call this host makes as somebody, the cookie deleted with the account on the 204, the refusal passed through with the session kept, and the anonymous or forged erasure that never reaches the API (ADR 0085) |
| `TrainingHub.Blazor.Client.Tests` | The front end, rendered in-process with bUnit: the sign-in page's refusal to redirect anywhere but a path of its own origin, the deep link a redirect to sign-in preserves, the header that makes a cookie-authenticated call unusable as a forgery, an unreachable BFF read as anonymous rather than as an exception, the per-field messages read out of a problem document, the training form's bounds tied to the ones the generated contract publishes, and — on the profile page — the size ceiling that refuses a file before it is uploaded, the image address that defeats a year-long cache, and the server's refusal shown in its own words. The administrative pages are here too: the coordinates each listing owns and the criteria it forwards unchanged, the reason a dialog collected reaching the call that carries it, the lifting that asks for no reason at all, and the training row that names its owner rather than showing an identifier. And the suspended trainer's space: the banner carrying the administrator's words, and every write control kept on screen and disabled — asserted together, because a control that is gone teaches nothing (ADR 0057), plus the withheld training its owner reads the reason for and is offered no lifecycle button on. The user menu opens onto the doors its caller owns — the trainer's by claim, the administrator's by role — names the person the token's claims name, and falls back to initials when there is no photo to show (ADR 0074); the unpublish dialog is rendered for its own copy — the one ADR 0050 rewrote — rather than only substituted. And the administrator's own path: signing in lands them on the administration rather than on a trainer's dashboard they have no standing on, a trainer's route reached from inside the application sends them there too, the administration's home reads its three totals, and what waits on a decision under each, off lists the API already publishes and shows a dash for the one it could not read, and the standing source asks the API nothing at all for an account that is nobody's trainer — which is one refused call per session that no longer happens (ADR 0078). And the recovery pages: the forgot-password page held to one generic confirmation whatever the address, the reset page that renders an explanation rather than a form when its token is missing, the token bound from the address bar and the address typed into the form, and the refusal that keeps the visitor where the retry is (ADR 0084). And the account's own exit: the danger zone a suspension does not disable, the dialog that collects the password and closes with it or with nothing, the password reaching the BFF as typed, the signed-out interface leaving for the catalog, and the wrong password said in the API's own words (ADR 0085). And the public side: the catalog, its topics and a training's page, a trainer's profile and the contact dialog, registration, the culture selector, and the delete dialog offered only once a training is withdrawn (ADR 0144). And Scheduling's screens: a trainer's sessions of a training, a session's planning, description and day tickets, a day somebody enrolled for rescheduled with a reason and kept beside its history, a session canceled for one of the trainer's causes and read back with why and when, the roster of its participants page by page, the sessions a training offers with the enrollment dialog, and a member's enrollments, with the seat of each day, the change to the other one and the break asked for, answered on the roster and ended early (ADR 0117, ADR 0127, ADR 0128, ADR 0142, ADR 0199); and the member's own doors — the account page, becoming a trainer, verifying the address (ADR 0090, ADR 0126) |
| `TrainingHub.DDD.Catalog.Api.IntegrationTests` | The layered host, HTTP end to end against a real SQL Server and a real object store — both contexts it serves, Scheduling's sessions included, down to two requests racing for one slot of a trainer's calendar, and an occurrence's attendance sheet taken from its start to its outcome on a host whose clock the test moves |
| `TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests` | The CQRS host, same treatment |
| `TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests` | Scheduling's persistence against a real SQL Server, composed by the module's own registration and its own migrations: the `scheduling` schema holding its tables and its own migrations history, a session read back with the row version the server wrote, the two races a row version settles — two writers of one session, two reservations of one calendar —, a second calendar for one trainer refused by its index, two participants changing to the last seat of a room of whom only one is seated (ADR 0142), a withdrawal saved once more past the worker's invitation and past nothing else (ADR 0209), a class given back, taken back or given up against a rival decision (ADR 0212, ADR 0214), a fact staged by Scheduling's save in its own outbox and claimed from there, a reminder two hosts were owed, staged once because the ledger's key refuses the second, and the attendance sheets: one per occurrence, refused a second time by the index, two writers of one sheet settled by its row version, and the settlement's questions answered by the server, an occurrence presumed and its session completed; and the answers to a survey: one per enrollment, a second refused by the index, and a change refused after another change or a deletion (ADR 0220) |
| `TrainingHub.Architecture.Tests` | The decisions themselves: the dependency rule, the CQRS shape, the modeling conventions, and a rule that fails when a record is defended by nothing — see [ADR 0013](docs/adr/0013-make-every-record-answer-to-a-test.md) |
| `TrainingHub.Shared.Catalog.Api.TestKit` | Not a test project: the fixtures the two hosts' integration suites share, the host's `TimeProvider` among them, a `TravelingClock` a test may send to another instant and that comes back when the test ends |

No test count is quoted here on purpose: a `[Theory]` expands to as many cases as it has rows, so
the only honest figure is the one the two commands above print, and a figure written down goes
stale on the next commit that adds a test.

The integration tests start SQL Server — and beside it a real object store — through
**Testcontainers**: no manual setup, no shared environment. **Respawn** empties
the database before each test, so every one of them starts
from a known state. The test host wires the same EF Core interceptors as production, so domain
events really are dispatched: the trainer-deletion cascade is asserted on both hosts by
`DomainEventPipelineTests`.

**Both stacks are covered, and almost entirely over HTTP** — nearly every assertion crosses
routing, model binding, JWT authentication, the `TrainingOwner` policy and the shared exception
handlers. A few go further down, and three of them show why: `DomainEventPipelineTests` resolves the repositories and the unit of
work from the host's container, because the cascade it proves lost its endpoint when trainer
deletion left the API and a pipeline nothing exercises is a pipeline nobody notices breaking;
`TimestampPrecisionTests` reads the stored rows directly, because what it is about is what the
column kept, which no response can show; and `OutboxTests` drives a lost optimistic-concurrency
race through two service scopes, because the atomicity it proves — a failed save taking its staged
outbox row down with it — cannot be shown over HTTP: the stale-`If-Match` path is refused before
any event is raised. The same suite watches the delivery worker do its actual job against the real
database: a committed fact gets processed and stamped, and a message nobody can read spends its
attempt budget, keeps its error, and stops the line for no one. `EmailTests` follows two of those
facts one hop further: the welcome message and the address-change warning leave over a real SMTP
connection and are read back from `SmtpReceiver`, the listener the TestKit opens on a free loopback
port, subject, recipient and wording intact — the proof that the SMTP adapter ADR 0031 introduced
actually delivers (ADR 0217). Both hosts check the HTTP contract
before entering a use case. An empty identifier fails there with a field error (ADR 0046).
The shared domain returns business refusals under `domainErrors` on both hosts.
`ValidationPipelineTests` checks that an empty route ID leaves the aggregate untouched.
In CQRS the message validators also guard direct dispatch. `ValidationPipelineBehaviorTests`
exercises the pipeline independently of HTTP.

`TrainingHub.Shared.Catalog.Api.TestKit` holds the shared fixtures — the Testcontainers host, the Respawn
checkpoint, the registration and conditional-request helpers, and `TravelingClock`, the host's
`TimeProvider` a test may move — generic over the entry point.
Only the `Program` type differs between the two suites.

**It also holds the facts themselves, and that is the point of it.** A fact about the API is
written once as an abstract `*Test<TFactory>` and run twice, so the two hosts cannot answer it
differently without one of them going red; each suite carries a one-line derivation and nothing
else. `TrainerProfileTest` and `TrainingLifecycleTest` were the last two that were not shared —
twenty-one facts each suite spelled out for itself, already drifting in what they checked rather
than in what they expected. What a suite still declares on its own is a fact about *that host*: on
the CQRS side, that a message its validator refuses never reaches the aggregate.
`NoFact_IsAssertedByBothSuitesInTheirOwnCode` is what keeps a copy from reappearing — the three
older rules all read outward from the kit and could not see a fact that lived in both suites and in
neither.

**The BFF suite needs no infrastructure at all**, which is why it sits with the unit tests. It hosts
the real `Program.cs` — pipeline order included — and replaces only the far side of the proxy, with
a handler that records what the API was sent. Cookie authentication, the forgery guard, the
authorization on the proxied route and the token transform are the production ones. That is what
lets it assert the things [ADR 0009](docs/adr/0009-hold-the-access-token-in-the-bff-instead-of-the-browser.md)
claims and the code cannot show: the response to a sign-in carries a cookie and never the token, a
call arriving without the application's marker header is refused even when it carries a valid
session, and signing out revokes access rather than merely forgetting it.

---

## Continuous integration

| Workflow | Trigger | What it runs |
|---|---|---|
| `ci.yml` | Push on `master` and on `claude/**`, pull request on `master` | Two jobs side by side: `Build & Test` regenerates and commits the HTTP client, builds in Release and runs the unit tests; `Image` builds the three container images, one runner each ([ADR 0133](docs/adr/0133-build-the-images-beside-the-tests-one-runner-per-image.md)) |
| `integration-tests.yml` | Push on `claude/**`, manual dispatch, nightly at 03:17 UTC | The integration tests, naming every failed test as an annotation and publishing the TRX report as an artifact |
| `sonar.yml` | Push on `master`, pull request on `master` | Static analysis and coverage, reported to SonarQube Cloud |
| `pull-request.yml` | Pull request on `master`, its description edited included | `Linked issue` checks the description and `check-linked-issue` verifies the issue link through GitHub |

The whole solution is built by the first three — including the integration test projects, so a project that
no longer compiles fails the pipeline even when its tests are not run. `integration-tests.yml`
declares `permissions: contents: read`; `ci.yml` needs `contents: write` for one step of
`Build & Test`, and one only — the client commit described below. Its `Image` job only reads.

**The required checks** are `CI / Build & Test` and, since the images left that job, the three
`CI / Image (…)` checks: branch protection must name all four, or a broken Dockerfile can be merged.
Require `check-linked-issue` to enforce a GitHub issue link. Keep `Linked issue` to require a reference in the description too.

**A pull request names its issue.** Its description holds `Closes #<number>`, or a link to an issue
it delivers in part, and no reason stands for a missing one. Every piece of work has its issue before
its pull request, a reported bug before its fix, so that the backlog keeps what somebody asked or saw
and not only what was changed. `scripts/check-pull-request-issue.py` reads the description alone: it
cannot tell whether the issue exists. The separate `check-linked-issue` job reads GitHub’s
`closingIssuesReferences` with read-only permissions. For partial work, link the issue under
Development as well as in the description. Rerun the job after changing a sidebar link.

**One run per commit.** A `claude/**` branch fires both `push` and `pull_request` for the same
commit once a pull request is open, and the two land in different concurrency groups, so neither
cancels the other: the same build was being paid for twice to answer the same question. The
pull-request run of such a commit therefore builds nothing itself — each job always runs, looks up
the push run for the same SHA through `.github/actions/build-or-adopt`, waits for its conclusion
and adopts it as its own verdict, so every check is produced by something that ran (ADR 0047,
ADR 0133). Everything else is built by its
pull-request run: **a fork**, whose pushes fire nothing here, and any other branch of this
repository, whose pushes fire nothing either — `push` triggers only on `master` and `claude/**`,
and the delegation is scoped the same way, because a wider scope once let a `feature/*` branch
merge built by nobody. The two other workflows that build never doubled — `sonar.yml` pushes only on
`master`, and `integration-tests.yml` has no pull-request trigger at all.

**CI writes the HTTP client.** On a push, and on a pull request from a branch of this repository, it
regenerates the client from the API's own OpenAPI
document and commits the result, so a controller change carries its client with it. The API is the
source of truth and consumers are expected to follow — a regenerated client can rename a type and
break whatever calls it, which is accepted rather than prevented. See
[ADR 0008](docs/adr/0008-generate-the-http-client-from-a-script-and-verify-it-in-ci.md).

The integration suite stays off the pull-request path — it starts a real SQL Server through
Testcontainers — with one exception: pushes to an agent branch run it. The GitHub App an agent acts
through has no `actions: write` and cannot dispatch a workflow, so without that trigger its work
reached review having never met a database.

**The test containers are pulled logged in.** Testcontainers pulls Ryuk and SeaweedFS
from Docker Hub, which throttles anonymous pulls per address and once refused every pull of a run,
failing all its integration tests before one had started. `integration-tests.yml` and `sonar.yml`,
the two workflows that start containers, log in first with the `DOCKERHUB_USERNAME` and
`DOCKERHUB_TOKEN` secrets, the token a read-only access token, and skip the login when they are
absent, so a fork still pulls anonymously. The login action is a third party's and is handed the
token, so it is pinned to a commit rather than to a tag its owner could move.

### Static analysis

`sonar.yml` reports to [SonarQube Cloud](https://sonarcloud.io): coverage, security hotspots,
duplication and cognitive complexity — the things a rule cannot state as yes or no, and which the
architecture suite therefore cannot check. It runs in a workflow of its own so that `ci.yml` stays
fast and keeps its `contents: write` to itself. It runs the whole test suite, integration tests
included, because a coverage figure produced without them would be false: this repository's
assertions mostly cross the HTTP boundary. See
[ADR 0017](docs/adr/0017-measure-what-the-rules-cannot-with-sonarqube-cloud.md).

**Until the repository is connected, the analysis is skipped rather than failed.** A guard job reads
`SONAR_TOKEN`; when it is absent the analysis job never starts, so a repository without the secret
shows a neutral skip instead of a red check about a missing secret.

**What is measured, and what is not.** Two families are excluded, and both because nobody writes
them: the generated HTTP client, which NSwag rewrites on every API change, and the EF Core
migrations — together about a fifth of everything that would otherwise be counted as production
code. Their snapshots are
near-identical by construction, so they would decide the duplication figure; nothing hand-written
covers them, so they would decide the coverage figure; and an issue raised in either is fixed by
regenerating, never by editing. Test projects need no exclusion — the .NET scanner recognizes them
and keeps them out of the coverage denominator on its own, architecture tests included.

**One measure is narrowed rather than one family excluded.** The projects the API is written twice in — each context's two API
libraries, `src/DDD/<Context>/TrainingHub.DDD.<Context>.Api` and `src/DDDWithCqrs/<Context>/TrainingHub.DDDWithCqrs.<Context>.Api`,
for the Catalog and Scheduling alike, and the two hosts, `src/DDD/TrainingHub.DDD.Host` and
`src/DDDWithCqrs/TrainingHub.DDDWithCqrs.Host` — are named in `sonar.cpd.exclusions`, which removes them from the
*duplication* detector and from nothing else: their bugs, hotspots and coverage are read like any
other code, and they are the files every request passes through. What is exempt is the repetition,
because this repository publishes one API from two implementations and two rules require the two
copies to declare the same operations and the same shapes — so an endpoint's routing attribute,
`[ProducesResponseType]` run and action signature exist twice, identically, by decision. One more
entry is a table rather than code: `DevelopmentCatalog.cs`, one record shape repeated with different
prose, admitted by [ADR 0079](docs/adr/0079-build-the-development-catalog-with-the-domain.md) through
a registry that carries its argument. A rule derives the list from the hosts and that registry, and
fails if it grows past them, so the setting cannot become a
place to file an inconvenient figure. See
[ADR 0049](docs/adr/0049-measure-duplication-where-repetition-is-a-defect.md).

Test *results* are published alongside coverage, from the same run: `--logger trx` feeds
`sonar.cs.vstest.reportsPaths`, so the dashboard reports how many tests ran and how long they took,
not only which lines they reached.

The workflow also runs the Python script tests under coverage.py and sends their Cobertura
report to SonarQube through `sonar.python.coverage.reportPaths`. To run those tests locally
from the repository root, use `python3 -B -m unittest discover -s tests/scripts` with Python
3.11 or later. They simulate the Codex CLI and the events of GitHub, and require no account or model
access.

#### One-time setup

Everything below is done by hand, once, outside the repository.

1. Sign in to [sonarcloud.io](https://sonarcloud.io) with GitHub and install the **SonarQube Cloud**
   GitHub App on this repository. The app is what decorates a pull request — one summary comment,
   edited in place rather than repeated per run, and a `SonarCloud Code Analysis` check. The
   workflow alone cannot post either.
2. Import the repository as a project. Note the two keys it shows — they must match what
   `sonar.yml` passes on `begin`:

   | Setting in `sonar.yml` | Value | Where to read it |
   |---|---|---|
   | Organization (`/o:`) | `9c1eb57d24115cbbd103219f` | the organization URL: `sonarcloud.io/organizations/<this>/projects` |
   | Project key (`/k:`) | `maxime-poulain_BLRefactoring` | the project URL: `sonarcloud.io/project/overview?id=<this>` |

   Neither is a secret: a key names something, it does not authorize anything. Both therefore sit in
   the workflow, in the open, where a reader can see what is analyzed and where it is reported. Only
   the token is a secret. Note that the organization key is a generated string while the project key
   is the `owner_repo` form — the second is what a GitHub import produces, so the project is bound
   to this repository and pull-request decoration works.

   The project key still spells the name this repository carried before
   [ADR 0022](docs/adr/0022-name-the-repository-after-the-domain-it-serves.md), and that is
   deliberate rather than missed. A SonarCloud project key is immutable: the only way to change it
   is to delete the project and import it again, which discards every measurement taken against the
   old one — the coverage history and the baseline the new-code condition is compared with. The
   binding to the repository is by key, not by name, so it survives a repository rename untouched.

3. In the project's **Administration → Analysis Method**, turn **Automatic Analysis off**. It and
   the CI-based analysis are mutually exclusive, and leaving it on makes the workflow fail with a
   message that does not say so.
   A project created by hand rather than imported carries no binding to the repository, and without
   one the analysis still runs and reports — it simply decorates no pull request, which reads as the
   app being broken rather than as an unset field. **Administration → General Settings → DevOps
   Platform Integration** is where to check.
4. Generate a token under **My Account → Security** — a *Project Analysis Token*, scoped to this
   project, rather than a user token whose leak would carry a whole account. Add it under
   **Settings → Secrets and variables → Actions → New repository secret**, named `SONAR_TOKEN`.

   That is the only thing to configure. `GITHUB_TOKEN` is provided by Actions, and the two keys are
   in the workflow. Until the secret exists the analysis job is skipped rather than failed.

#### Making the gate block a merge

`sonar.yml` waits on the gate **for a pull request only**, so the job goes red where going red stops
something — a change about to enter `master`. On a push to `master` the analysis still runs and
still publishes its verdict, but does not fail the build: the code is already in, so a red cross
there prevents nothing and only makes the default branch look broken. The verdict is not lost, it
lives on the branch's dashboard and badge. See
[ADR 0018](docs/adr/0018-fail-on-the-gate-where-failing-stops-something.md).

To stop a failing pull request being merged, add a check to branch protection:
**Settings → Branches → Add rule** on `master`, tick **Require status checks to pass before
merging**, and select **`Analyze`**. The app's own `SonarCloud Code Analysis` check carries the same
verdict and would do as well; `Analyze` is named here because it fails for a broken *analysis* too —
a bad token, an unreachable server, an unparseable coverage report — not only for a failed gate.

Do that *after* the first analysis of `master` comes back green. The default gate requires 80%
coverage on new code, and switching the rule on before a baseline exists blocks every pull request
on a number nobody has seen yet. Note that a pull request touching no product code passes that
condition at 0.0% — there is nothing to cover, so it does not apply. The figure that matters is the
one the analysis of `master` produces.

---

## Repository conventions

- **Documentation.** Follow the [shared conventions](docs/conventions/README.md) to find
  the owning context, preserve historical IDs and trace local issue criteria to tested
  behavior in both stacks. Use the same procedure for Claude and Codex.

- **Codex.** [AGENTS.md](AGENTS.md) links to the guides for each stack, the shared model,
  the web application, tests and documentation. Try `$traininghub-use-case` to trace a use case
  through both hosts. [Codex skills](.agents/skills/) load the [same instructions](.claude/skills/)
  as Claude Code. Update the shared skill when a convention changes.
  Start Codex in this checkout so it discovers the skills and, in a trusted project,
  the [six agent roles](.codex/agents/). Roles are available for delegation on request.
  Run `python3 scripts/check-codex.py` with a CLI supporting `codex debug prompt-input`
  to check discovery without sending a model request.

  In Codex Cloud, launch the CLI with `codex -C /workspace/TrainingHub`. For sessions
  starting in `/workspace`, install the [workspace guide](scripts/codex-workspace.md)
  once with `ln -s TrainingHub/scripts/codex-workspace.md /workspace/AGENTS.md`
  if that path is free. Preserve any existing guide. Start a new session afterward.
  The guide directs the agent to read the project files explicitly. Changing the
  shell directory inside an existing session does not register new skills or roles.
- **Claude Code.** [CLAUDE.md](CLAUDE.md) maps tasks to [project skills](.claude/skills/), and a
  `CLAUDE.md` in each main directory loads that directory's guide and skills when Claude works there.
  Claude loads the skills of each kind of task as the work reaches them, a question included, reads
  each one with the references that apply and reports what it read before its first conclusion.
  The [plugin guide](.claude/references/plugins.md) covers project settings, local tools and
  what leaves the machine. Building and testing TrainingHub requires none of these plugins.

- **Central package management.** Every NuGet version lives in `Directory.Packages.props`; no
  project carries a `Version` attribute, no version is a wildcard, and no project overrides a pin.
  The one `VersionOverride` this repository had was the cost of a second target framework, and it
  went when the framework did ([ADR 0076](docs/adr/0076-target-one-framework-across-the-solution.md)).
- **Shared MSBuild properties.** `Nullable` and `ImplicitUsings` are enabled solution-wide from
  the root `Directory.Build.props`; the target framework stays per-project, one line each and the
  same line in every one.
- **A project names its bounded context.** Every project of a context is
  `TrainingHub.<Stack>.<Context>.<Layer>` — `TrainingHub.DDD.Catalog.Api`,
  `TrainingHub.Shared.Catalog.Domain` — and lives in a folder of the same name under
  `src/<Stack>/<Context>/`, its suites under `tests/<Context>/`. The host of a stack assembles
  every context of it and names none: `TrainingHub.<Stack>.Host`, at the root of its stack. The
  namespaces follow from the
  file name, never from `RootNamespace` or `AssemblyName`, and what belongs to no context names
  none and stays outside the context folders: the kernel and, beside it under `src/Shared/`, the
  three layers no context owns (`TrainingHub.Shared.Application`, `.Infrastructure` and `.Api`,
  their suites directly under `tests/`), the translations, the generated client, the Blazor pair.
  See [ADR 0108](docs/adr/0108-name-every-project-after-the-bounded-context-it-belongs-to.md) and
  [ADR 0109](docs/adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md).
- **An asynchronous port says so.** Every asynchronous method of a domain or kernel port ends in
  `Async` and takes a `CancellationToken` last.
- **American English, everywhere**: identifiers, comments, messages, documents, commits and pull
  requests. `EveryWordThisRepositoryWrites_UsesAmericanSpelling` fails the build on a British
  spelling, and a file neither read by that rule nor declared unread with a reason fails it too
  ([ADR 0064](docs/adr/0064-write-this-repository-in-american-english.md),
  [ADR 0066](docs/adr/0066-close-the-spelling-rules-selection-against-its-exemptions.md)).
- **A table row has the columns of its header.** GitHub hides the cells beyond the header and
  leaves the missing ones blank. `EveryTableRow_HasTheColumnsOfItsHeader` checks this README and
  `docs/`, except the architecture decision records, whose merged bodies are never rewritten.
- **Code style** is described in `.editorconfig`: file-scoped namespaces, `var`, Allman braces,
  naming conventions, and a hundred and ninety-four analyzer severities — those at warning or error
  enforced at build time, the formatting ones included, and the rest demoted with their reason.
- **Line endings** are normalized to LF by `.gitattributes`, in the repository and the working
  tree, whatever the contributor's platform.
- **Commits** carry a short imperative title, never a Conventional Commits prefix, then a blank line
  and a body saying what changed and why; they are squash-merged from a pull request.
- **Assertions are AwesomeAssertions**, in every test project including the shared test kit.
  `subject.Should().Be(…)` rather than `Assert.Equal(…)`: a failure names the subject and the
  expectation, where xUnit's message names neither. The license question behind the choice — and
  why not Shouldly — is in [ADR 0007](docs/adr/0007-assert-with-awesomeassertions.md).
- **Architecture decision records** live in [`docs/adr/`](docs/adr/), one numbered file per
  decision, each recording the alternatives and why they lost. A decision that changes gets a new
  record that supersedes or amends the old one, and one that stops applying with nothing in its
  place is deprecated: the [conventions](docs/adr/README.md#conventions) define the four statuses. A
  merged record's body is never rewritten; its status line is: an amending record declares
  `- **Amends:** NNNN`, the amended record's status names it back, and `docs/adr/README.md` repeats
  every status (ADR 0039). Every record in force is defended by an architecture rule, or excused in a
  ledger that says why none can be written (ADR 0013). What that protects is the
  reasoning — the options that were open and why the loser lost — and not the identifiers the
  reasoning happens to mention: when the repository was renamed, the project names inside every
  record were renamed with it, because a record pointing at a project that no longer exists cannot
  be read at all. See [ADR 0022](docs/adr/0022-name-the-repository-after-the-domain-it-serves.md).
- **The name this repository used to carry is gone, and a rule keeps it gone.**
  `NothingInTheRepository_StillCarriesTheFormerName` scans every file — source, workflows, compose,
  the records, this one — and permits the former name in one position only: immediately after
  `maxime-poulain_`, which is the SonarCloud project key and cannot be renamed from here. The name
  itself is written down in exactly two places, and
  [ADR 0022](docs/adr/0022-name-the-repository-after-the-domain-it-serves.md) is one of them.
- **The build fails on a warning.** `.editorconfig` sets a hundred and ninety-four analyzer rules on
  purpose, and `Directory.Build.props` turns a warning into an error, so the severities written
  there are rules rather than preferences — an architecture rule checks that they stay that way.
  Every rule is either enforced or demoted with the argument for lowering it written beside it;
  there is no third category, and that too is a rule rather than a promise. EF Core migrations are
  exempt, and the generated HTTP client with them, because nobody writes either.
  See [ADR 0019](docs/adr/0019-enforce-the-ruleset-this-repository-already-declared.md), which
  records the census that made enforcing them safe — including that the ruleset had been declaring
  a rule twice and silently demoting it — and
  [ADR 0020](docs/adr/0020-declare-every-rule-this-codebase-already-satisfies.md), which measured
  the four hundred rules nobody had asked about and declared the sixty this codebase already
  satisfied for nothing.

---

## License

[MIT](LICENSE).

