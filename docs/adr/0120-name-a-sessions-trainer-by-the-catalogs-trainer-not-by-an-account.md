# 0120 — Name a session's trainer by the catalog's trainer, not by an account

- **Status:** Accepted
- **Date:** 2026-12-14
- **Amends:** [0112](0112-keep-the-identifier-of-an-account-in-the-kernel.md), [0114](0114-give-each-bounded-context-a-persistence-of-its-own.md), [0116](0116-ask-another-context-through-a-port-no-context-owns.md), [0118](0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md), [0119](0119-bring-a-fact-of-another-context-to-the-aggregate-through-a-port-of-its-own.md)

## Context

Scheduling has named the trainer of a session by an account since its first use case.
`TrainingSession.TrainerId`, the key of `TrainerCalendar` and every repository question about a
trainer were typed with the kernel's `UserId`, and the question Scheduling asks the Catalog,
`ITrainingOwnerAccountQuery`, answered the account behind the training's owner. ADR 0112 wrote the
premise down in its context — "the trainer responsible for a session [is an] account, and its
vocabulary says `UserId`" — and ADR 0116 made it the port's shape: "it answers an account rather
than a trainer on purpose".

That premise mixes two things the rest of the system keeps apart.

- **`UserId` identifies an ASP.NET Core Identity account**: who signs in, whose request this is.
  It is an identity concern, and ADR 0112 put it in the kernel because no bounded context owns one.
- **A trainer is a role the Catalog models**: an aggregate with a profile, a standing, a portrait
  and trainings, identified by the Catalog's `TrainerId`, and linked to an account by one property.

And the facts disagree with the premise. Every fact the Catalog publishes about a trainer or a
training speaks the Catalog's trainer — `TrainingDeleted`, `TrainingTransferred`,
`TrainingUnpublished`, `TrainingWithheld`, `TrainerSuspended`, `TrainerReinstated`,
`TrainerDeleted` — and only `AccountErased`, which is Identity's, speaks an account. A token already
carries the trainer as a claim, `ICurrentUserService.TrainerId`, behind `TrainerPolicy`, which every
Scheduling route sits behind. So each reaction Scheduling has, or will have, to a trainer had to
translate the Catalog's trainer into an account through the Catalog first, and the next one — the
cancellation of a suspended trainer's sessions — would have been one more.

ADR 0112 had already said how a context refers to one of the Catalog's aggregates: "a context that
refers to one of them declares its own identifier for the reference". Scheduling did that for the
training, with a `TrainingId` of its own, and not for the trainer.

## Decision

**A session's trainer is named by the Catalog's trainer, through a `TrainerId` Scheduling declares
for the reference, as it declares `TrainingId`.**

- **`TrainerId`** lives in `TrainingHub.Shared.Scheduling.Domain`. Its value is the Catalog's
  trainer identifier; its type is Scheduling's, because one bounded context never references
  another (ADR 0109). `TrainingSession.TrainerId`, the key of `TrainerCalendar`, the repositories'
  questions about a trainer and the guard both stacks change a session through all take it.
- **`UserId` stays where an account acts.** The one such place today is
  `OccurrenceReschedule.RescheduledBy`: who recorded a move is an account, and may one day be an
  administrator's rather than the trainer's. ADR 0112's decision is unchanged — an account is named
  by the kernel's identifier and by no other — only its premise that a trainer is one.
- **The question across contexts answers the owning trainer.** The Catalog already asked itself
  exactly that, for its own ownership policy, through `ITrainingOwnerQuery`. It moves to
  `TrainingHub.Shared.Application/Queries/`, where no context is named, and becomes the question
  Scheduling asks too: one fact, one port, one adapter. `ITrainingOwnerAccountQuery` and its adapter
  are removed.
- **The use cases read the caller as a trainer**, from `ICurrentUserService.TrainerId`, and never
  from `UserId`.
- **A trainer leaving the catalog is heard from the Catalog's own fact.** The consumer that
  canceled every session of an erased account now answers `TrainerDeleted`, which the Catalog
  publishes when an account erases itself and at no other time (ADR 0085), and which names the
  trainer the sessions were written with. It changes name to
  `WithdrawSessionsWhenTrainerDeletedIntegrationEventHandler`, under the consumer name
  `WithdrawSessionsOfDeletedTrainer`, since what it answers changed; what it does does not.
- **No migration.** The columns keep their names and stay `uniqueidentifier`; only what their values
  mean changes, and no environment holds Scheduling rows worth converting. A row written before
  this record names an account no trainer answers to, and is reached by nobody.

A rule, `NoSchedulingType_NamesATrainerByAnAccount`, reads every member and parameter whose name
speaks of a trainer, in every Scheduling assembly, and refuses one typed with `UserId`.

## Consequences

- **The Catalog's facts are used as they are.** The transfer consumer still asks who owns the
  training now, since a later transfer may have moved it again, but compares trainers with
  trainers; the coming reaction to a suspension needs no translation at all.
- **The compiler now tells the two apart.** Two tests passed a session's trainer as the account
  recording a reschedule; with one type for both, nothing noticed. They now pass an account.
- **ADR 0116's port is the Catalog's own question, published.** The Catalog's ownership policy and
  Scheduling's session creation ask it alike, and the rule that each question across contexts has
  exactly one adapter still holds, with one fewer question.
- **ADR 0118's erasure reaction listens to a different fact**, with the same effect. Its ledger of
  consumers that may commit names the new handler under this record.
- **ADR 0119's seam loses a file**: the owner question it stood beside is now `ITrainingOwnerQuery`.

## Alternatives considered

**Keep the account.** The status quo, and coherent in isolation: an account is stable across
contexts, and ADR 0112 made it reachable from any of them. Rejected because a trainer is not an
account in this model, every fact Scheduling consumes names the trainer, and each reaction would
pay a round trip to the Catalog to translate one into the other.

**Declare a Scheduling `TrainerId` whose value is the account.** The type would read correctly and
nothing else would move. Rejected: it is a second identifier of an account under another name,
which ADR 0112 refuses, and it leaves the translation where it was.

**Keep a second port for Scheduling, `ITrainingOwnerTrainerQuery`.** Rejected: it would answer
exactly what `ITrainingOwnerQuery` answers, through a second adapter running the same query.

**Convert the stored rows in a migration.** Possible only by reading the Catalog's `Trainers` table
from Scheduling's migration, the reference through the database ADR 0116 refuses, for rows that
nothing depends on.

## Verification

- `NoSchedulingType_NamesATrainerByAnAccount` was made to fail by declaring, in Scheduling's
  infrastructure, a method whose `trainerId` parameter was a `UserId`.
- `SessionWithdrawalConsumerTests` delivers `TrainerDeleted` and finds every session of that trainer
  canceled or discarded, and a colleague's untouched.
- Both stacks' application suites create sessions as the trainer the Catalog names owner, and
  refuse a training another trainer owns.
