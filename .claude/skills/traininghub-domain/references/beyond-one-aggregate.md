# Beyond one aggregate

What to do when a rule needs something the aggregate does not hold: a fact, a second aggregate,
another context. The neighbor named on each line holds the real code, and it wins if this page ever
disagrees with it.

## Contents

1. A fact the aggregate lacks: a port beside it
2. A decision with no home: a recorded domain service
3. A session and its trainer's calendar
4. A specification
5. Another bounded context
6. The kernel

## 1. A fact the aggregate lacks: a port beside it

The fact comes to the aggregate; the decision does not leave it (ADR 0030).

- The port is an interface declared in the aggregate's own folder: `IUniquenessTitleChecker`,
  `ITrainingCounter`, `ITrainerStanding`, `ITrainerVerification`, `ITrainingOffer`,
  `IParticipantVerification`.
- **It answers a fact and decides nothing**: nearly always a count, a yes or a no.
  `Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)`.
  It never answers a `Result`, and it never answers "may this trainer publish?".
- The behavior or the factory takes the port as a parameter, asks, and makes the decision itself,
  with its own code and its own sentence. It becomes `async` and answers `Task<Result>` or
  `Task<Result<T>>`.
- The order of the questions is part of the rule, and it is commented where it matters.
  `Training.CreateAsync` asks about the trainer's standing before capacity, on purpose.
- The adapter lives in the context's infrastructure. The domain never names how the fact is found.
- A port speaks typed identifiers and value objects.

## 2. A decision with no home: a recorded domain service

The domain names no service by default (`TheDomain_NamesNoService`). One exists only when a
decision belongs to no single aggregate, and it arrives with its record (ADR 0036).

- Named `*DomainService` in full, never a bare `*Service`. A `static class` with no state, beside
  the aggregate it serves.
- Pinned by name with its record in `RecordedDomainServices`, in `DomainModelingRules`
  (`EveryDomainService_ExistsByRecord`). Three exist: `TrainingTransferDomainService` (ADR 0036),
  `TrainingSessionPlanningDomainService` (ADR 0117), `EnrollmentDomainService` (ADR 0127).
- Its parameters are either the ports that answer a fact, as for a transfer, or the aggregates it
  changes together, already loaded by the use case that will save them, as for planning.
- It answers `Result` or `Task<Result>`, like the behaviors it calls, or `Result<T>` or
  `Task<Result<T>>` when its decision starts an aggregate, as `EnrollmentDomainService.EnrollAsync`
  answers the enrollment (ADR 0127).
- The aggregate's side of the decision is `internal`, so the service is the only door.
- Before proposing a fourth, check that a port beside the aggregate would not do. If a service is
  still the answer, it is a record, a pin and a rule, not only a class.

## 3. A session and its trainer's calendar

A trainer cannot be in two places at once, and that rule spans two aggregates. It is held by one
domain service (ADR 0117).

- `TrainerCalendar` changes only through `TrainingSessionPlanningDomainService`
  (`TheTrainersCalendar_ChangesOnlyThroughThePlanningService`), and every change the service makes
  is made by nothing else (`EveryChangeThePlanningServiceMakes_IsMadeByNothingElse`).
- The use case loads both aggregates, hands them to the service with the instant, and saves both
  in one unit of work.
- The session's behavior decides first and reaches the calendar only once its own rules have
  passed, so a refusal leaves both aggregates untouched.
- The whole calendar is one row so that two reservations of one slot cannot both win; that part
  belongs to the `traininghub-persistence` skill.

### A fact handed as data, a factory that reads other aggregates, and a reaction in the same save

Three shapes need no port and no domain service, and the attendance sheet uses all three (ADR 0145,
ADR 0149).

- **A fact handed as data.** When the use case can read the fact itself, the behavior takes it as a
  parameter: `TrainingSession.Complete(occurrencesWithAnOutcome)` is handed the days that have an
  outcome, read by the settlement from `IAttendanceSheetRepository.GetOccurrencesWithAnOutcomeAsync`,
  and decides whether every day has one.
- **A factory that reads other aggregates.** `AttendanceSheet.Open` is handed the loaded session and
  its enrollments, reads them to copy the day's schedule and roster, and keeps only identifiers.
- **A reaction in the save that caused it.** A domain event handler may add an aggregate of another
  kind in the same transaction: `OpenSheetsForBegunOccurrencesWhenTrainingSessionCanceledDomainEventHandler`
  opens the sheets of the days a canceled session held. It commits nothing (ADR 0002).

## 4. A specification

A specification names a business rule, or it does not exist (ADR 0028).

- A sealed class deriving `Specification<T>`, in the aggregate's `Specifications/` folder, holding
  one expression: `TrainingOwnedBySpecification`, `TrainingCountsTowardTheQuotaSpecification`,
  `TrainingTitleExistsForTrainerSpecification`
  (`EverySpecification_IsDeclaredInTheDomain`).
- The one expression answers both in memory, through `IsSatisfiedBy`, and as a query criteria,
  through `Criteria`. That is the reason to write one: the rule is the same on both sides.
- It is not a query language. No repository contract takes one, and no query handler touches one
  (`NoRepositoryContract_TakesASpecification`, `NoQueryHandler_TouchesASpecification`).
- `Training.IsOwnedBy` delegates to `TrainingOwnedBySpecification`. The
  [rule for public aggregate questions](aggregates.md#7-no-data-out) allows this method by name.

## 5. Another bounded context

- A context's domain never references another's (`NoBoundedContext_ReferencesAnother`).
- What the other context owns is named by value, with an identifier of this context's own.
- A fact of another context that feeds a rule of an aggregate reaches it through a port beside the
  aggregate, whose adapter passes the question to a port no context owns.
  `TrainingSession.PublishAsync` asks `ITrainingOffer` about its own training (ADR 0116, ADR 0119).
- What happens in another context reaches this one as a fact after the commit, answered by a
  consumer of its own. The domain raises domain events only; turning one into an integration event
  is a handler of the application layer, such as
  `PublishIntegrationEventWhenTrainingPublishedDomainEventHandler`, which stages it through the
  publisher of its own context's unit of work: `IIntegrationEventPublisher<IUnitOfWork>` in the
  Catalog, `IIntegrationEventPublisher<ISchedulingUnitOfWork>` in Scheduling (ADR 0132).

## 6. The kernel

`src/Shared/TrainingHub.Shared` holds what every context builds on: `AggregateRoot<TId>`,
`Entity<TId>`, `ValueObject`, `EntityId<T>`, `Result`, `Result<T>`, `Error`, `ErrorCode`,
`ErrorCollection`, `Specification<T>`, `IDomainEvent`, `UserId`, `PageRequest`, `PagedResult<T>`.

- Adding to the kernel is a decision, because every context then depends on it. A type one context
  needs stays in that context.
- `Result` and `Result<T>` are `closed`: a `Match` names both cases and nothing else can derive
  them (ADR 0101).
- Nothing in the kernel or a domain project references EF Core, ASP.NET Core or a host.
