# TrainingHub.Shared.Catalog.Domain — the Catalog domain model, written once

This project is the home of the Catalog context's domain model: its aggregates, value objects,
domain service, domain events, specifications and ports. Both application styles build on it — the layered one under
`src/DDD` and the CQRS one under `src/DDDWithCqrs` — so a business rule is written once and the two
stacks are compared at equal business scope.

It is shared between the two stacks, never between two contexts. Scheduling has a domain model of
its own, in
[`TrainingHub.Shared.Scheduling.Domain`](../../Scheduling/TrainingHub.Shared.Scheduling.Domain/README.md),
and neither references the other
([ADR 0108](../../../../docs/adr/0108-name-every-project-after-the-bounded-context-it-belongs-to.md),
[ADR 0109](../../../../docs/adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md)).

## What it holds

- **`Trainer`**, the professional profile a member opens by choice: a name, a contact address, a bio
  and a portrait (`TrainerPhoto`, whose bytes go through `ITrainerPhotoStore`). A trainer is
  `Active` or `Suspended`, and a suspended trainer keeps every read and loses trainer writes. Member actions remain available
  ([ADR 0053](../../../../docs/adr/0053-a-suspended-trainer-reads-and-does-not-write.md),
  [ADR 0126](../../../../docs/adr/0126-register-a-member-and-make-a-trainer-by-choice.md)).
- **`Training`**, a catalog entry: a title unique to its trainer, a description, what a participant
  needs beforehand, what they leave with, topics drawn from a closed set, and the price
  it may suggest to a new session
  ([ADR 0125](../../../../docs/adr/0125-start-a-session-from-the-price-its-training-suggests.md)).
  It is a `Draft`, which needs a title alone, until its owner publishes it, and it is complete whenever
  it is `Published`
  ([ADR 0226](../../../../docs/adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)).
  Its owner can take it back to a draft; the administration withholds it and releases it, and a
  released training is a draft
  ([ADR 0050](../../../../docs/adr/0050-retire-a-training-rather-than-delete-it.md),
  [ADR 0052](../../../../docs/adr/0052-make-an-administrative-removal-a-state-of-its-own.md)).
  It has no date, no session and no capacity: those belong to Scheduling.
- **`TrainingTransferDomainService`**, the one decision no aggregate can own: handing a training to
  another trainer, whose catalog and titles both have a say
  ([ADR 0036](../../../../docs/adr/0036-model-the-decision-that-has-no-home-as-a-domain-service.md)).
- **The specifications that name a business rule** — `TrainingOwnedBySpecification`,
  `TrainingTitleExistsForTrainerSpecification`, `TrainingCountsTowardTheQuotaSpecification`,
  `TrainingIsWithheldSpecification` — each
  one expression that answers in memory and as a query criterion
  ([ADR 0028](../../../../docs/adr/0028-a-specification-names-a-business-rule-or-it-does-not-exist.md)).
- **The ports through which a fact reaches a rule**: `IUniquenessTitleChecker`, `ITrainingCounter`,
  `ITrainerStanding` and `ITrainerVerification` answer the fact, and the aggregate makes the decision
  ([ADR 0030](../../../../docs/adr/0030-bring-the-fact-to-the-aggregate-not-the-decision-to-a-service.md)).
  `ITrainerRepository` and `ITrainingRepository` sit beside their aggregates. The adapters live in
  `TrainingHub.Shared.Catalog.Infrastructure`.
- **The domain events** each aggregate raises when it changes, dispatched inside the unit of work so
  that a handler's writes commit with the change
  ([ADR 0002](../../../../docs/adr/0002-keep-domain-reactions-in-the-transaction-and-deliver-integration-events-through-an-outbox.md)).

Every behavior that changes an aggregate answers a `Result`, even when nothing can refuse it today
([ADR 0130](../../../../docs/adr/0130-answer-every-change-to-an-aggregate-with-a-result.md)).

## What it may reference

The shared kernel, [`TrainingHub.Shared`](../../TrainingHub.Shared), and nothing else. Nothing about
persistence, HTTP or messaging belongs here, and no project of another bounded context is ever
referenced: the Catalog announces what changed through the integration facts its application layer
commits to the outbox.
