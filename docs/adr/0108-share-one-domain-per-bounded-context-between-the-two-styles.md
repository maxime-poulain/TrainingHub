# 0108 — Share one domain per bounded context between the two styles

- **Status:** Accepted
- **Amends:** [0012](0012-finish-the-one-error-shape-and-name-its-members-apart.md)
- **Date:** 2026-12-10

**What this changes in 0012.** That record kept the command and query contracts in the kernel and
recorded that eight kernel types inherit a Mediator interface, declining to move `Shared/CQS` for a
benefit it placed on the day the messaging library is replaced. The six contracts that speak of
commands and queries now live in the shared application layer; the kernel keeps the two that speak
of domain events. The rest of 0012 — the one error shape, and the trade that leaves `IDomainEvent`
on `Mediator.INotification` — stands as written.

## Context

This repository shows one business domain under two application styles: application services in
`src/DDD`, commands and queries in `src/DDDWithCqrs`. Every aggregate exists once, and both styles
reach it through the same references. That premise was true of the code and invisible in the
layout, in three ways.

**Each style carried a domain project with nothing in it.** `TrainingHub.DDD.Domain` and
`TrainingHub.DDDWithCqrs.Domain` held no source file. Each existed to mark the slot a layered
solution expects, and each carried a README explaining that the domain it stood for lived somewhere
else. A reader opening `src/DDD` saw a `Domain` folder and had to read a page to learn that it was
not the domain; a reader counting projects counted two that compiled to nothing.

**The domain project was named for nothing but being shared.** `TrainingHub.Shared.Domain` said
what the project is shared *between* and not what it *models*. The strategic design names the
context — the Training Catalog — and lists two more under *Not decided*, scheduling and enrollment.
The day one of them becomes code, a single domain assembly would hold two contexts, and
`Training.TransferTo`, which is `internal` so that only `TrainingTransferDomainService` can call it
(ADR 0036), would be callable by a scheduling type. A boundary between two contexts drawn by a
folder inside one assembly is a boundary nothing enforces.

**The kernel carried one style's vocabulary.** `TrainingHub.Shared` holds the base classes a domain
model is built on — `Entity`, `AggregateRoot`, `ValueObject`, `Result` — and held, beside them,
`ICommand`, `IQuery`, their handler contracts and their dispatchers. The domain references the
kernel, so the domain could name a command. A model that is the common ground of two styles should
not be able to see the vocabulary of one of them, and the layered stack, which dispatches nothing,
was compiled against contracts it has no use for.

## Decision

**The domain is written once per bounded context, in a project of its own that both styles
reference, and each style writes its application and infrastructure layers once per context.**

```
src/
  TrainingHub.Shared/                     the kernel
  TrainingHub.Shared.Domain.Catalog/      the Catalog context's domain, shared by both styles
  DDD/
    Catalog/Application/                  TrainingHub.DDD.Catalog.Application
    Catalog/Infrastructure/               TrainingHub.DDD.Catalog.Infrastructure
    Api/                                  TrainingHub.DDD.Api
  DDDWithCqrs/
    Catalog/Application/                  TrainingHub.DDDWithCqrs.Catalog.Application
    Catalog/Infrastructure/               TrainingHub.DDDWithCqrs.Catalog.Infrastructure
    Api/                                  TrainingHub.DDDWithCqrs.Api
```

- **`TrainingHub.Shared.Domain` becomes `TrainingHub.Shared.Domain.Catalog`.** The name now says
  both things: shared between the two styles, and the model of one context. It references the
  kernel and nothing else, which is also what keeps one context's domain from reaching another's.
- **The two empty `Domain` projects are deleted.** The slot they marked is filled by a project that
  holds the domain, and each style's application layer references it directly.
- **Under a style, a layer sits beneath its context**: `src/{Style}/{Context}/{Layer}`, in a project
  named `TrainingHub.{Style}.{Context}.{Layer}`. A second context arrives as a sibling folder and a
  sibling domain project, without moving anything that exists.
- **Each style keeps one host**, at `src/{Style}/Api`. A host is a composition root, and composing
  the contexts of its style is its job; one host per context would publish two APIs where the
  comparison this repository makes needs one per style.
- **The command and query contracts move to `TrainingHub.Shared.Application`**, namespace
  `TrainingHub.Shared.Application.CQS`. The kernel and the domain no longer declare, and can no
  longer see, a command or a query.

Seven rules hold it. `EveryContextsDomain_ReferencesTheKernelAndNothingElse`,
`EveryStyleProject_SitsUnderTheContextItServes` and `NoContext_ReferencesAnother` read the project
files. `OnlyTheTwoRecordedKernelTypes_TouchTheMessagingLibrary`,
`TheCommandAndQueryContracts_AreDeclaredByTheApplicationLayer` and
`NeitherTheKernelNorTheDomain_DeclaresACommandOrAQueryContract` read the compiled contracts, and
replace `OnlyTheEightRecordedKernelTypes_TouchTheMessagingLibrary`. The existing
`NeitherStack_ReferencesTheOther` keeps the two styles apart as before.

## Consequences

- **The layout states the premise.** The domain appears once, under a name that says whose it is,
  and neither style's folder suggests it owns a copy.
- **Two projects fewer**, and two READMEs that explained an absence are gone with them.
  `TrainingHub.DDD.Catalog.Infrastructure` is still empty and still says why: the layered stack has
  no read side, and that asymmetry with the CQRS stack is part of what the repository shows.
- **Every namespace that named one of the moved projects changed**, the entity names in the
  migrations' designer files included. Those are strings EF Core compares with the model, so they
  move with the types; no table, column or stored value carries a namespace, and no migration is
  added.
- **The Catalog code both styles share stays in `TrainingHub.Shared.Application` and
  `TrainingHub.Shared.Infrastructure`** — the DTOs, the event handlers, the repositories, the
  `DbContext` and its migrations. Those two projects therefore still hold one context's code under
  a name that does not say so. That is the open half of this decision, deliberately left for the
  record that introduces a second context, which is when the line between *the Catalog's* and
  *anybody's* can be drawn against something real.
- **The domain still reaches Mediator through `IDomainEvent`.** ADR 0012's trade is narrowed from
  eight types to two, not removed.

## Alternatives considered

**Keep the empty `Domain` projects under each style.** It preserves the familiar three-layer
silhouette in each folder. Rejected because the silhouette was the misleading part: a folder named
`Domain` that holds a README saying the domain is elsewhere teaches the layout by contradiction.

**One domain project with a folder per context.** Fewer projects, and no rename today. Rejected
because `internal` is the only access boundary the language offers a domain service, and it stops
at the assembly: two contexts in one assembly can call each other's internals.

**Write the domain once per style.** It would make each style's folder self-contained. Rejected
because it removes what makes the two hosts comparable — a rule written twice drifts, and the
repository would then compare two domains instead of two ways of driving one.

**One module per context, holding its own application, infrastructure and API projects.** A
modular-monolith layout, with the two styles as hosts over shared modules. Rejected because the
style, not the context, is this repository's first axis: what differs between the two halves is how
a use case is written, and that difference lives in the application and infrastructure layers, so
those are the layers each style must own.

**Decouple `IDomainEvent` from the messaging library in the same change.** It would finish what
moving the CQS contracts starts. Deferred rather than rejected: it needs a notification wrapper and
an adapter handler, changes how every domain event is dispatched, and deserves a record and a
review of its own.
