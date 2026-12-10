# TrainingHub.DDD.Infrastructure — intentionally empty

This project contains no code. That is deliberate, and it is a rule.

Persistence is written once, and it lives in two places. What the catalog owns — its `DbContext`,
the entity configurations, the migrations, the repository implementations and the unit of work —
is in the catalog's module,
[`src/Modules/TrainingCatalog/TrainingCatalog.Infrastructure`](../../Modules/TrainingCatalog/TrainingCatalog.Infrastructure).
What no bounded context owns — the outbox, and the interceptors that dispatch domain events and
stamp audit columns — is in
[`src/TrainingHub.Shared.Infrastructure`](../../TrainingHub.Shared.Infrastructure). Both stacks
store the same aggregates in the same schema: two sets of mappings would be two things to keep in
step, and the first divergence would be a silent one
([ADR 0108](../../../docs/adr/0108-share-one-domain-model-between-the-two-styles-one-project-per-bounded-context.md)).

## Why keep an empty project at all

Because it names the layer and marks where a layered stack expects to find it, keeping the solution
tree faithful to the architecture it illustrates. What it holds is an edge of the project graph:
the reference to the module's infrastructure, through which the host reaches it.

Note the contrast with the CQRS side. `DDDWithCqrs.Infrastructure` is *not* empty — it holds the
query handlers and the Mediator pipeline behaviors, because a read side is infrastructure by
nature: it projects rows onto DTOs and carries no business rule. The layered stack has no read
side, so it has nothing to put here. That asymmetry is the point rather than an accident.

## What belongs here

Nothing today, and the build says so: a source file added to this project fails
`EveryProject_IsUnderInspection`, because no rule reads a project that was declared empty. Should
the layered stack ever need persistence of its own — its own, not the catalog's, which stays in
its module — this stops being a routing project in the same change: it joins a set of the
architecture suite's `Solution`, and leaves the list of the three projects that hold no source.
