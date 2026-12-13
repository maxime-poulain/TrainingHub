# TrainingHub.DDD.Scheduling.Domain — intentionally empty

This project contains no code, and that is deliberate.

The Scheduling domain model is centralized in
[`TrainingHub.Shared.Scheduling.Domain`](../../../Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/README.md).
No aggregate, entity, value object or business rule of Scheduling is declared here.

## Why the model is shared

Both stacks — the layered one under `src/DDD` and the CQRS one under `src/DDDWithCqrs` — build on
the same domain model. That is the premise of the whole repository: classic DDD and DDD with CQRS
are compared at equal business scope, so a rule written twice would make every comparison
meaningless.

## Why keep an empty project at all

Because the shape of a layered architecture is part of what this repository demonstrates. Without
it, `src/DDD/Scheduling` would show an API, an application and an infrastructure layer and no
visible domain, which reads as if the layered stack had none. The empty project marks the slot, names the layer, and points to where
the model lives.

## The project reference is deliberate

This project references `TrainingHub.Shared.Scheduling.Domain` although it declares no type. The
stack's application and infrastructure layers reference this project and reach the shared domain
types through it, without referencing the shared domain directly. Do not remove the reference on
the grounds that nothing here uses it.
