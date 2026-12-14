# 0112 — Keep the identifier of an account in the kernel

- **Status:** Accepted — amended by [0120](0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md): a trainer is not an account; Scheduling names one by the catalog's trainer, and the kernel's identifier only an account that acts
- **Date:** 2026-12-13
- **Amends:** [0109](0109-keep-what-no-context-owns-in-projects-that-name-none.md)

## Context

`UserId` identifies an identity account. It was declared in `TrainingHub.Shared.Catalog.Domain`,
because the Catalog was the only bounded context and a trainer was the only thing that named an
account.

Scheduling names accounts too: the participant of an enrollment and the trainer responsible for a
session are both accounts, and its vocabulary says `UserId` for each. One bounded context never
references another (ADR 0109). Left in the Catalog's domain, the type was unreachable from
Scheduling, and the only way around was a second `UserId` declared there, two types for one
identifier.

An account belongs to neither context. Identity is a concern of its own, which ADR 0109 left in
the shared layers until it gets a context.

## Decision

**The identifier of an account is declared once, in the kernel, and no bounded context declares
another.** `UserId` moves to `TrainingHub.Shared`, in the namespace `TrainingHub.Shared`, beside
`ICurrentUserService`.

- **It stays an opaque identifier.** Nothing about the account travels with it: no name, no
  address, no role. A context that needs one of those asks the port that answers it.
- **No context declares a `UserId`, an `AccountId` or a `MemberId` of its own.** A participant is
  an account, and so is a trainer's owner.
- **`TrainerId` and `TrainingId` do not move.** They identify aggregates of the Catalog and stay
  in its domain. A context that refers to one of them declares its own identifier for the
  reference; that is decided with the model that needs it, not here.

## Consequences

- **Eight files changed a `using`**, and the type its namespace. No behavior changed, and neither
  did the database: the column is mapped from the property, not from the type's namespace.
- **The kernel gained a type that is not a building block.** It already held
  `ICurrentUserService`, which answers whose request this is; the identifier it speaks of now sits
  beside it.

## Alternatives considered

**Declare a second `UserId` in Scheduling's domain.** No project moves. Rejected: two types for
one identifier, and a conversion at every seam between the contexts.

**A project of its own for identity.** The honest place once Identity & Access is a context.
Rejected for now: ADR 0109 deferred that context, and one type does not make it.

**Let Scheduling reference the Catalog's domain.** Rejected: it is the edge ADR 0109 refuses.

## Verification

`TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse` holds both halves. It was made to fail
by declaring a `MemberId` in the Catalog's domain.
