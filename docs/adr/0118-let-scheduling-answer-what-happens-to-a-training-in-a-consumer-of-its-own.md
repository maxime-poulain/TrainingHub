# 0118 — Let Scheduling answer what happens to a training, in a consumer of its own

- **Status:** Accepted — amended by [0120](0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md): the erasure is heard from `TrainerDeleted`, which names the trainer, rather than from `AccountErased`. Also amended by [0132](0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md) — the deletion guard applies to contexts that announce creation — amended by [0165](0165-preserve-a-session-after-its-first-enrollment.md) — amended by [0183](0183-confirm-temporary-teaching-per-occurrence.md) for temporary teaching assignments
- **Date:** 2026-12-14
- **Amends:** [0025](0025-deliver-the-outbox-with-a-hosted-service-in-each-host.md), [0056](0056-announce-the-sanction-and-let-the-index-compose-visibility.md), [0050](0050-retire-a-training-rather-than-delete-it.md)

## Context

A training session delivers a training of the catalog, given by the trainer who owns it. Both
facts belong to the Catalog, which can change them at any time: a trainer deletes a training,
transfers it to another trainer, or unpublishes it; the administration withholds it; an account is
erased, and every training it owned goes with it. Each of those already leaves the Catalog as an
integration fact (`TrainingDeleted`, `TrainingTransferred`, `TrainingUnpublished`,
`TrainingWithheld`, `AccountErased`). Until now Scheduling heard none of them, so a session went
on taking participants for a training nobody offered anymore, and a draft held its trainer's
calendar for a training that no longer existed.

The business answered what must happen, and the answer turns on one fact: **a participant has
already paid.**

1. **A session with at least one participant is delivered**, whatever happens to its training:
   deletion, transfer, unpublication or withholding.
2. **A session without participants follows its training.** A deletion or a transfer is final: a
   draft is discarded and a published session is canceled, and both free the trainer's calendar.
   An unpublication or a withholding can be undone: a draft stays, since publishing it is what
   will need the training on offer again, while a published session nobody joined is canceled.
3. **A session kept for its participants takes no new one.** It can still be rescheduled or
   canceled, and a participant can still release a seat. A transfer does not change that.
4. **After a transfer, the former owner delivers the sessions kept**; the new owner plans their
   own.
5. **An erased account cancels every session it gave, participants or not**, and discards its
   drafts: nobody is left to deliver them.
6. **A deleted training takes no new session.** That already holds: the owner port answers no
   owner (ADR 0116), and the planning use case refuses.

Two records stood in the way of writing that reaction where it belongs. ADR 0025 holds that a
consumer never commits, because it runs after the commit it reacts to and would open a
transaction nobody scoped (`NoIntegrationEventHandler_Commits`). ADR 0056 holds that a consumer
reads through a port that cannot write, never through a repository
(`NoIntegrationEventConsumer_ReadsThroughARepository`). Both were written for side effects of a
context's own facts — an email, an index entry — and for those both stay right. Scheduling's
answer is different in kind: it can only happen after the Catalog has committed, it changes
Scheduling's own aggregates, and it has nowhere else to run.

## Decision

**Scheduling answers each of those facts in a consumer of its own, declared in
`TrainingHub.Shared.Scheduling.Application`, which loads the sessions, decides through the domain,
and commits through `ISchedulingUnitOfWork`.**

- **One consumer per fact, shared by both stacks.** A consumer is no use case either stack
  exposes: neither a controller nor a command reaches it, and the outbox worker of each host calls
  the same class. Writing it twice would only be two copies of one reaction. The five are
  registered by `AddSchedulingInfrastructure`, beside the repositories they use, as the Catalog's
  infrastructure registers its own.
- **The admission is a ledger, not a relaxation.** `IntegrationEventRules.RecordedReactions` names
  each consumer this record admits, and the two rules of ADR 0025 and ADR 0056 still hold for
  every other. A consumer that commits takes its own context's unit of work and repositories —
  those its context's domain declares — and never a `DbContext`, never the bare `IUnitOfWork`,
  never what another context declares. So a reaction can never write the tables of the context
  whose fact it answers (`EveryConsumerThatCommits_CommitsItsOwnContextsReaction`).
- **The decision is the domain's, and goes through the planning service.** It changes a session
  and frees its trainer's calendar, so it is two methods of `TrainingSessionPlanningDomainService`
  (ADR 0117): `WithdrawTraining(session, calendar, withdrawal, now)` and
  `WithdrawTrainer(session, calendar, now)`. `TrainingWithdrawal` is a closed value object —
  `Final` for a deletion or a transfer, `Reversible` for an unpublication or a withholding — so
  the consumer says what happened and the session decides what it means.
- **A kept session says so.** `TrainingSession.KeptForItsParticipants` is set when a withdrawal
  finds participants, and `ReserveSeat` refuses it with `TrainingSession.TrainingWithdrawn`. It is
  never cleared: a training offered again is a training whose trainer plans new sessions, not one
  that reopens sessions it promised to its participants alone.
- **A discarded draft is removed by whoever discarded it.** `Discard` now leaves the session in
  `TrainingSessionStatus.Discarded`, a status that is never stored: the application layer reads it
  and deletes the session through its repository in the same commit. Scheduling announces no fact
  of its own yet, so nothing outside it ever saw the draft. `EveryDeletion_AnnouncesItself`
  (ADR 0050) is therefore restricted to the contexts that declare domain events, as its sibling
  `EveryStatusTransition_AnnouncesItself` already reads the Catalog alone; the restriction is
  derived from the domain assemblies, so the day Scheduling announces something, its deletions
  answer to the rule again.
- **A transfer is resolved when it is delivered.** `TrainingTransferred` carries the Catalog's
  trainer identifiers, which Scheduling does not speak. The consumer asks
  `ITrainingOwnerAccountQuery` who owns the training now and withdraws every session given by
  anyone else. Asking at delivery rather than trusting the payload also settles a second transfer
  delivered before the first: the sessions of the current owner are never touched. A training
  deleted since has no owner, and its sessions are withdrawn from everyone, as its deletion will
  withdraw them anyway.
- **Delivered twice, it does nothing twice.** A canceled session, a discarded draft already gone,
  a kept session kept again: each withdrawal answers success with nothing to change, so the
  outbox's at-least-once delivery needs no ledger of its own.
- **Each session root is updated, so its version is checked.** A participant who reserves a seat
  while the reaction runs makes one of the two commits fail; the outbox retries the reaction, which
  then finds the participant and keeps the session.
- **The domain is never handed a refusal it cannot explain.** A withdrawal that refuses means a
  rule of the domain changed without its reaction; the consumer throws, and the outbox keeps the
  fact for an operator (ADR 0061) rather than settle it half-applied.

## Consequences

- **What the Catalog does to a training now reaches its sessions.** A participant keeps the
  session they paid for, a trainer's calendar is freed of what nobody will attend, and nobody
  joins a session whose training was withdrawn.
- **An erased trainer's calendar row stays, empty.** The consumer frees every commitment but does
  not delete the calendar: it holds no personal data, and the identifier it is keyed by is the
  kernel's (ADR 0112).
- **Publishing a draft will have to ask whether its training is on offer.** A reversible
  withdrawal leaves drafts in place on purpose; the use case that publishes one is the place that
  refuses it while the training is unpublished or withheld. It does not exist yet.
- **An unpublication quickly undone can still cancel.** Facts are delivered after their commit, so
  a training unpublished and published again within a few seconds may lose the published sessions
  nobody had joined. The window is the outbox's, the loss is a session without participants, and
  a reaction that waited to see whether its fact would be undone would never be sure it could act.
- **`ITrainingSessionRepository` asks two more questions**, `GetByTrainingIdAsync` and
  `GetByTrainerIdAsync`, each backed by an index added in the migration
  `KeepASessionForItsParticipants`.
- **Erasure reaches a session twice, and the order does not matter.** An erased account also
  deletes its trainings, so `TrainingDeleted` and `AccountErased` both arrive. Whichever comes
  first cancels or discards; the other finds nothing left to do, and a session kept by the
  deletion is canceled by the erasure.

## Alternatives considered

**A use case per stack, behind a port the consumer calls.** The consumer would stay a
non-committing side effect and hand the fact to `TrainingSessionApplicationService` or to a
command. It keeps ADR 0025 and ADR 0056 as they were, at the price of writing a use case that no
endpoint exposes twice, and of a port in the shared application layer whose only job is to let a
consumer commit through someone else. The reaction would be the same code with a longer path.

**Mark the sessions instead of removing a discarded draft.** A soft delete would keep
`EveryDeletion_AnnouncesItself` unrestricted. Rejected: it would add a status every query of
Scheduling must filter, to announce a deletion to a reader that does not exist.

**Trust the transfer's payload.** Map the Catalog's former trainer to an account and withdraw
their sessions. Rejected: it needs a second question across contexts, and it is wrong whenever two
transfers are delivered out of order.

**Cancel every session, participants or not.** Simplest, and the answer for an erased account.
Rejected for the Catalog's facts: the participants have paid, and the trainer still exists to
deliver what they paid for.

## Verification

`TrainingSessionWithdrawalTests` prove each rule above on the aggregates — a draft discarded or
kept, a published session canceled or kept, a kept session refusing a new participant and still
releasing a seat, a finished session left alone, a second delivery changing nothing, a stranger's
calendar throwing. `SessionWithdrawalConsumerTests` deliver each fact to its consumer against a
real store and read back the sessions and the calendar. `TrainingSessionRepositoryTests` prove the
two new questions and the new column. The rules were broken before they were trusted:
`EveryConsumerThatCommits_CommitsItsOwnContextsReaction` went red when a recorded consumer took
the bare `IUnitOfWork` and when the ledger named a consumer that does not exist, and the
consumer tests went red when the consumers stopped committing.
