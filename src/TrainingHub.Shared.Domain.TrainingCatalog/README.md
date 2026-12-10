# TrainingHub.Shared.Domain.TrainingCatalog

The Training Catalog's domain model: the `Trainer` and `Training` aggregates, with their value
objects, domain events, specifications, ports and the one domain service.

## Shared by the two styles, owned by one context

*Shared* in this project's name means one thing: shared by the two application styles. The model
is written once, and both the layered stack under `src/DDD` and the CQRS stack under
`src/DDDWithCqrs` reference this same assembly — which is what lets the repository compare two
ways of driving one model, rather than two models. Neither stack declares an aggregate, a value
object or an event of its own, and `NeitherStack_DeclaresADomainModel` holds them to it.

It is not shared *between bounded contexts*. This project is one context's model and nothing
else. The next context arrives as a project of its own beside this one,
`TrainingHub.Shared.Domain.<Context>`, and the two never reference each other: a context names a
neighbor's aggregate by an identifier of its own, the way this one already names an account by
`UserId`, and hears of it through published facts.

## What it may reference

The kernel, [`TrainingHub.Shared.Domain`](../TrainingHub.Shared.Domain) — the base classes a model
is built on — and one format-checking package, used inside the `Email` value object. Nothing
else: no persistence, no HTTP, no application contract, no general error code, no command or
query, and no other bounded context. Two rules hold that line:
`EveryContextsDomain_ReferencesTheKernelAndNothingElse` for projects, and
`TheDomain_ReferencesNoPackageButTheRecordedOnes` for packages.

## Layout

One folder per aggregate — `Trainers/`, `Trainings/` — each with its `ValueObjects/`, its
`DomainEvents/` and, where it has any, its `Specifications/`. A specification sits beside the
aggregate whose rule it names (ADR 0028), and an error code is declared by the aggregate that
raises it (ADR 0015).

What the context owns beyond its model — its use-case contracts, its persistence, its published
contracts — is in its module, [`src/Modules/TrainingCatalog`](../Modules/TrainingCatalog). See
[ADR 0108](../../docs/adr/0108-share-one-domain-model-between-the-two-styles-one-project-per-bounded-context.md).
