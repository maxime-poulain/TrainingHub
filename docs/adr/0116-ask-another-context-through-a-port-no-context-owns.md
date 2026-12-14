# 0116 — Ask another context through a port no context owns

- **Status:** Accepted — amended by [0119](0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md): the seam is two questions now, and the second reaches the aggregate through a port of its own; amended by [0120](0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md): the question answers the owning trainer rather than its account, through the Catalog's own `ITrainingOwnerQuery`
- **Date:** 2026-12-13
- **Amends:** [0109](0109-keep-what-no-context-owns-in-projects-that-name-none.md)

## Context

Scheduling serves its first use cases: a trainer creates a session for one of their trainings and
plans its occurrences. Two things it needs are known by the Catalog alone.

- **Whose the training is.** The trainer responsible for a session is the owner of the training it
  delivers, and a trainer may only plan their own. `Training` and its owner live in the Catalog's
  tables.
- **Whether the caller is suspended.** A suspended trainer is refused every write of their surface
  at the boundary (ADR 0053), and a session is part of that surface. The policy, its requirement
  and its handler were declared in `TrainingHub.Shared.Catalog.Api`.

One bounded context never references another (ADR 0109), so Scheduling can name neither the
Catalog's `ITrainingRepository` nor its `ActiveTrainerPolicy`. Reading the Catalog's tables from
Scheduling's own `DbContext` would take the same reference through the database, and is what
ADR 0114 refuses when it says no foreign key leaves a schema.

The repository already holds the shape of the answer. `ITrainerIdentityQuery` is declared in
`TrainingHub.Shared.Application/Queries/` and answered by the Catalog's infrastructure, so that
the token service, which belongs to no context, can ask who a trainer is. Nothing recorded it as
the way one context asks another, because until now there was only one context to ask.

## Decision

**What one bounded context needs to know of another, it asks through a port the context-free
application layer declares, and the context that knows the fact answers it in its own
infrastructure.**

- **The port speaks the kernel's vocabulary and primitives.** `ITrainingOwnerAccountQuery` takes
  the training's identifier as a `Guid` and answers a `UserId?`: each context declares its own
  `TrainingId` (ADR 0112), and the kernel's `UserId` is the one identifier both already share.
- **The port answers a fact; the asking context decides.** The Catalog says whose a training is,
  or that there is no such training. That the caller must be that owner is Scheduling's rule, and
  an unknown training and somebody else's are answered alike, so the refusal says nothing about
  what exists.
- **Exactly one adapter answers.** `TrainingOwnerAccountQuery` lives in
  `TrainingHub.Shared.Catalog.Infrastructure` and is registered by `AddCatalogInfrastructure`.
  Scheduling's layers hold the interface alone.
- **The answer is read, not copied.** Scheduling keeps the owner it was told at creation as the
  session's `TrainerId`. It keeps no copy of the training, and no foreign key points at it.
- **A policy a second context borrows is named where no context owns it.** `ActiveTrainerPolicy`,
  the constant an action writes in its `[Authorize]`, moves to `TrainingHub.Shared.Api` beside
  `VerifiedTrainerPolicy`. The requirement and the handler that decide it stay in the Catalog's
  API library, because a suspension is the Catalog's state, and `AddCatalogAuthorization` still
  registers them. A host that serves Scheduling without the Catalog would have to answer the
  policy some other way; no such host exists.

## Consequences

- **The Catalog is upstream of Scheduling, and the seam is two files.** One port and one policy
  name. Publishing a session will need a third fact, whether the training is on offer, and it
  arrives the same way.
- **The two contexts commit apart.** A training transferred or deleted after a session was created
  leaves the session with the owner it was created for. What Scheduling does about it is decided
  with the facts the Catalog already publishes to the outbox, not here.
- **`TrainingHub.Shared.Application/Queries/` is now a recorded place**, and a question declared
  there with no adapter, or with two, fails the build rather than the first request.
- **Five files changed a `using`** for the policy's new namespace. No behavior changed: the
  policy's name, its requirement and its handler are the ones they were.

## Alternatives considered

**Let Scheduling's infrastructure read `dbo.Trainings`.** One query, no port. Rejected: it is the
reference ADR 0109 refuses, taken through the database, and the Catalog could no longer rename a
column without breaking a context that never declared its dependency.

**Have the client send the trainer.** Rejected: the owner of a training is a fact, not an input,
and a boundary that trusts it lets one trainer plan another's catalog.

**Copy the owner into Scheduling from the Catalog's integration facts.** The shape a separate
database would impose. Rejected for now: both contexts share one database and one process
(ADR 0114), so a read at the moment of the decision is both simpler and fresher than a copy kept
eventually in step. The port is what would be re-implemented over such a copy, and nothing that
asks it would change.

**Declare a suspension policy of Scheduling's own.** Rejected: two policies for one sanction, and
the second would need the same fact the first already reads.

## Verification

`EveryQuestionAskedAcrossContexts_IsAnsweredByExactlyOneAdapter` and
`TheOwnerOfATraining_IsAnsweredByTheCatalog_AndAskedByScheduling` hold the port's half. They were
made to fail by declaring a second adapter in Scheduling's infrastructure. The policy's half is
held by rules that already existed: `EveryWriteOfTheTrainerSurface_IsRefusedToASuspendedTrainer`
now reads Scheduling's controllers, and failed on both until their writes carried the policy;
`NoBoundedContext_ReferencesAnother` refuses the reference the move avoids.
