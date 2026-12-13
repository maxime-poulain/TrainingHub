# TrainingHub.Shared.Scheduling.Domain — the Scheduling domain model, written once

This project is the home of the Scheduling context's domain model: its aggregates, entities, value
objects, domain events and ports. Both application styles build on it — the layered one under
`src/DDD` and the CQRS one under `src/DDDWithCqrs` — so a business rule is written once and the two
stacks are compared at equal business scope.

It holds no source file yet. The project marks the slot before the model arrives.

## What it may reference

The shared kernel, [`TrainingHub.Shared`](../../TrainingHub.Shared), and nothing else. Nothing about
persistence, HTTP or messaging belongs here, and no project of another bounded context is ever
referenced: Scheduling names a neighbor's aggregate by an identifier and hears of it through the
published facts
([ADR 0109](../../../../docs/adr/0109-keep-what-no-context-owns-in-projects-that-name-none.md)).
