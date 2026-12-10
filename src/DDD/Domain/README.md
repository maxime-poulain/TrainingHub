# TrainingHub.DDD.Domain — intentionally empty

This project contains no code. That is deliberate, and it is a rule.

The domain model is written once. Both stacks — the layered one under `src/DDD` and the CQRS one
under `src/DDDWithCqrs` — drive the same aggregates, value objects, domain events and repository
ports, which live in one project per bounded context:
[`src/TrainingHub.Shared.Domain.TrainingCatalog`](../../TrainingHub.Shared.Domain.TrainingCatalog)
today. That is the premise of the whole repository: the two stacks are compared at equal business
scope, so a rule written twice would make every comparison meaningless
([ADR 0108](../../../docs/adr/0108-share-one-domain-model-between-the-two-styles-one-project-per-bounded-context.md)).

## Why keep an empty project at all

Because the shape of a layered architecture is part of what this repository demonstrates. Deleting
it would leave `src/DDD` with an Api and an Application layer and no visible domain, which reads as
if the layered stack had none — the opposite of what it shows. The empty project marks the slot,
names the layer, and holds one thing: the reference to the context's shared model, through which
this stack's application layer reaches it.

It is a deliberate trade, not an oversight: one assembly compiled for nothing, in exchange for a
solution tree that matches the architecture it illustrates.

## What belongs here

Nothing, and the build says so. A source file added to this project fails
`EveryProject_IsUnderInspection`, and an aggregate, a value object, a typed identifier, a domain
event or a specification declared anywhere under `src/DDD` fails
`NeitherStack_DeclaresADomainModel`. A business rule belongs in the domain project of its bounded
context, where both stacks read the same type. A second bounded context adds a reference here,
not a file.
