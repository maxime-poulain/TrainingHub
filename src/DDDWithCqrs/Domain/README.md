# TrainingHub.DDDWithCqrs.Domain — intentionally empty

This project contains no code. That is deliberate, and it is a rule.

The domain model is written once. Both stacks — the CQRS one under `src/DDDWithCqrs` and the
layered one under `src/DDD` — drive the same aggregates, value objects, domain events and
repository ports, which live in one project per bounded context:
[`src/TrainingHub.Shared.Domain.TrainingCatalog`](../../TrainingHub.Shared.Domain.TrainingCatalog)
today. That is the premise of the whole repository: the two stacks are compared at equal business
scope, so a rule written twice would make every comparison meaningless
([ADR 0108](../../../docs/adr/0108-share-one-domain-model-between-the-two-styles-one-project-per-bounded-context.md)).

## Why keep an empty project at all

Because separating reads from writes is a decision about the *application* layer, not about the
model. Keeping this slot empty is what makes that visible: the CQRS stack adds commands, queries,
handlers and a read side, and changes nothing about the aggregates. Deleting the project would blur
the boundary the repository exists to show. What the slot holds is the reference to the context's
shared model, through which this stack's application layer reaches it.

It is a deliberate trade, not an oversight: one assembly compiled for nothing, in exchange for a
solution tree that matches the architecture it illustrates.

## What belongs here

Nothing, and the build says so. A source file added to this project fails
`EveryProject_IsUnderInspection`, and an aggregate, a value object, a typed identifier, a domain
event or a specification declared anywhere under `src/DDDWithCqrs` fails
`NeitherStack_DeclaresADomainModel`. A business rule belongs in the domain project of its bounded
context, where both stacks read the same type. A second bounded context adds a reference here,
not a file.

The read side is not a candidate either: the queries and their contracts live in
`DDDWithCqrs.Application`, the handlers that translate them to SQL live in
`DDDWithCqrs.Infrastructure`, and the page vocabulary they answer with (`PageRequest`,
`PagedResult`) is the kernel's, shared with the layered stack since ADR 0029. None of it is domain.
