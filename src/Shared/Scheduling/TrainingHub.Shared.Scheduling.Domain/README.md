# TrainingHub.Shared.Scheduling.Domain — the Scheduling domain model, written once

This project is the home of the Scheduling context's domain model: its aggregates, entities, value
objects, domain events and ports. Both application styles build on it — the layered one under
`src/DDD` and the CQRS one under `src/DDDWithCqrs` — so a business rule is written once and the two
stacks are compared at equal business scope.

## What it holds

- **`TrainingSession`**, the aggregate of one planned delivery of a training: its occurrences
  (`TrainingOccurrence`, each with the history of its reschedules), how it is delivered
  (`DeliveryConfiguration` — a place, a remote room, or both, each with its own capacity), when it
  can be enrolled in (`EnrollmentPeriod`) and how many seats are taken (`SeatOccupancy`). A draft
  changes freely; so does a published session until somebody enrolls. The first enrollment freezes
  the schedule, the delivery mode, the place, the enrollment period and the minimum number of
  participants. From then on an occurrence moves through a reschedule: planned, at least
  forty-eight hours ahead, or unforeseen, with no notice owed.
- **`TrainerCalendar`**, one per trainer and identified by the trainer's account: the commitments
  of that trainer, and the rule that no two of them overlap. A session cannot see the other
  sessions of its trainer, so the rule lives here. The calendar is opened alone and changes only
  beside the occurrence a commitment answers to.
- **`TrainingSessionPlanningDomainService`**, the one path to every change that concerns a session
  and its trainer's calendar: planning, moving, removing or rescheduling an occurrence, canceling or
  discarding a session. The aggregates' halves of those changes are internal; the service runs the
  session's checks first, then the calendar's, and either both change or neither does
  ([ADR 0117](../../../../docs/adr/0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md)).
  The application layer loads both aggregates, hands them the present instant and commits them in
  one transaction.
- **`TrainingId`**, Scheduling's own identifier for a training of the Catalog. The value is the
  same; the type is not shared, because one bounded context never references another.

- **The ports its persistence answers**: `ITrainingSessionRepository` and
  `ITrainerCalendarRepository`, each beside its aggregate, and `ISchedulingUnitOfWork`, the unit of
  work a Scheduling use case commits through
  ([ADR 0114](../../../../docs/adr/0114-give-each-bounded-context-a-persistence-of-its-own.md)).
  Their adapters live in `TrainingHub.Shared.Scheduling.Infrastructure`.

Every behavior that depends on the present instant receives it as a parameter
([ADR 0113](../../../../docs/adr/0113-hand-the-domain-the-present-instant-never-a-clock.md)).
Nothing here raises a domain event yet: each one arrives with its first handler.

## What it may reference

The shared kernel, [`TrainingHub.Shared`](../../TrainingHub.Shared), and nothing else. Nothing about
persistence, HTTP or messaging belongs here, and no project of another bounded context is ever
referenced: Scheduling names a neighbor's aggregate by an identifier and hears of it through the
published facts
([ADR 0109](../../../../docs/adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md)).
