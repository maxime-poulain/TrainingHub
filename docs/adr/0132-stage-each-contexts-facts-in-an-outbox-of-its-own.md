# 0132 — Stage each context's facts in an outbox of its own

- **Status:** Accepted — amended by [0135](0135-cancel-the-enrollments-with-their-session.md): the cancellation notice says the enrollment is canceled with the session
- **Amends:** [0025](0025-deliver-the-outbox-with-a-hosted-service-in-each-host.md), [0061](0061-give-the-poison-a-url-and-an-operator-a-way-back-in.md), [0114](0114-give-each-bounded-context-a-persistence-of-its-own.md), [0118](0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md)
- **Date:** 2026-12-16

## Context

Scheduling cancels sessions and moves their days, and nobody is told. A trainer cancels from the
session page; the settlement worker cancels a session below its minimum when its enrollment closes
(ADR 0121); a training or a trainer leaving the catalog cancels the sessions planned for it
(ADR 0118). Every road ends in `TrainingSession.Cancel`, whose own comment kept the cause "for the
notice its participants will one day receive". Moving a day goes through
`TrainingSession.RescheduleOccurrence` and is recorded in the day's history, which only the trainer
reads.

Telling a participant is a fact leaving the transaction, which is the outbox's job (ADR 0002). The
outbox had one home. `TrainingContext` called `ApplyOutbox()`, `AddOutbox<TrainingContext>`
registered one `OutboxSession`, one unkeyed `IIntegrationEventPublisher` and one
`OutboxDeliveryWorker`, and the claim statement named the table `OutboxMessage` in the default
schema. ADR 0114 gave Scheduling a context, a schema and a unit of work of its own, and left the
rest for this change: "Scheduling publishes no fact yet, and where its facts are staged is decided
with the first one."

A fact is atomic with its change only when the save that commits the change writes the fact. A
Scheduling use case saves through `ISchedulingUnitOfWork`, so a fact staged through the Catalog's
publisher would sit in `TrainingContext`'s change tracker, and Scheduling's save would never write
it. The worst case is a Scheduling consumer of a Catalog fact, such as
`WithdrawSessionsWhenTrainerSuspendedIntegrationEventHandler`: it cancels sessions inside the
Catalog outbox's own delivery, where a second save would be a second commit.

Registering the outbox a second time does not work either. The second `AddOutbox` replaced the
unkeyed publisher, so the Catalog's facts would have gone to Scheduling's table. The container also
drops a second `AddHostedService` of the same type without a word.

## Decision

**Each bounded context stages the facts it publishes in an outbox of its own, mapped by its own
context in its own schema, written by the save of its own unit of work, and a publisher names that
unit of work.**

- **The envelope and the ledger live with the context's tables.** `SchedulingDbContext` calls
  `ApplyOutbox()`, so Scheduling's facts sit in `scheduling.OutboxMessage` and
  `scheduling.OutboxMessageConsumer`, created by the migration
  `StageSchedulingFactsInItsOwnOutbox`. The Catalog's stay in the default schema.
- **A publisher names its unit of work.** The port is `IIntegrationEventPublisher<TUnitOfWork>`.
  - The Catalog, and the account's facts that ride its transaction (ADR 0040), ask for
    `IIntegrationEventPublisher<IUnitOfWork>`.
  - Scheduling asks for `IIntegrationEventPublisher<ISchedulingUnitOfWork>`.
  - Registration pairs a context with its unit of work: `AddOutbox<TContext, TUnitOfWork>`.
  - A Scheduling type cannot name the bare `IUnitOfWork` (ADR 0114), so it cannot reach the
    Catalog's outbox by mistake.
- **One worker per outbox.** `OutboxDeliveryWorker<TContext>` drains the table of its own context,
  and builds its `OutboxProcessor` over that context for each batch.
  - The claim stays the one raw statement of ADR 0025. Its table is read from the context's model
    (`OutboxSession.MessageTable`) and delimited by the provider; every value is a parameter.
  - The options, the dispatcher and the routing switch of ADR 0102 are registered once and shared.
- **One operator surface over every outbox.** The contract of ADR 0061 does not change.
  `IOutboxOperations` merges the poison of every outbox into one list, oldest fact first, the
  identifier settling the ties. A requeue finds its message in whichever outbox holds it. The
  health probe counts the poison of every outbox.
- **Scheduling publishes two facts.**
  - `TrainingSessionCanceledIntegrationEvent` is raised by `TrainingSession.Cancel`, so every road
    to a cancellation announces it.
  - `TrainingOccurrenceRescheduledIntegrationEvent` is raised by
    `TrainingSession.RescheduleOccurrence`.
  - Each is first a domain event, `TrainingSessionCanceledDomainEvent` and
    `TrainingOccurrenceRescheduledDomainEvent`, translated by a handler as the Catalog's are.
- **A fact carries the cause or the reason of a change, never the note written about it.** The
  domain declares `CancellationNote` and `RescheduleNote` confidential: a note may say why a trainer
  could not come. The fact names the cause or the reason, which is all a notice reads, and so does
  the domain event it is translated from.
- **Who to tell is read when the notice is sent.** A fact carries no list of participants, as a
  sanction carries no address (ADR 0056).
  - `IParticipantAccountQuery` answers the accounts holding a seat, with their address, name and
    language.
  - `ITrainerAccountQuery` moves to the ports no context owns, `Shared.Application/Queries`, and the
    Catalog still answers it (ADR 0116).
- **Three notices.**
  - Every participant learns of a cancellation and of a moved day.
  - The trainer learns of a cancellation only when the system decided it: below the minimum, or a
    training or a trainer withdrawn.
  - Each is written in its reader's language (ADR 0091). Times are written as the clocks in Brussels
    read them.

## Consequences

- **A participant hears of every cancellation and every moved day**, once the save that decided it
  has committed, and never of one that rolled back.
- **The outbox is no longer one table.**
  - A host that assembles both contexts runs two workers, each polling its own table on the same
    interval.
  - An operator still reads one list. Paging it asks each outbox for the rows up to the end of the
    requested page, so a deep page costs more than a shallow one. That suits a list an operator
    reads from the top and keeps short by acting on it.
- **The claim's text is built rather than written once.** The table name enters the statement from
  the model, delimited by the provider. No value a caller sends ever reaches it. A scanner that
  flags any SQL built from a variable may still ask for a review.
- **Seventeen publishers changed their injected type** from `IIntegrationEventPublisher` to
  `IIntegrationEventPublisher<IUnitOfWork>`: the twelve domain event handlers of the Catalog and
  the five direct publishers, with the two controllers that hand one to the account's base
  controller.
- **A notice to several participants is sent at least once each.** A send that fails halfway
  retries the whole consumer, and the participants already written to may be written to again. The
  delivery ledger settles per consumer (ADR 0034), not per recipient.
- **A notice about a vanished training still goes out.** When the Catalog no longer holds the
  training's title, as after a deletion, the notice says "a session" rather than fail.
- **`EveryDeletion_AnnouncesItself` now reads the contexts that announce something exists**, not
  every context that declares a domain event. A deletion owes a fact because a reader was told the
  thing existed. Scheduling announces cancellations and moves, never a session's existence, so the
  drafts it discards stay out of that rule, as ADR 0118 left them.
- **Deferred: whether a canceled session's enrollments end.** The notice tells participants the
  session will not take place and does not say what becomes of their seat or of any payment. That
  belongs to the payment work, whose open questions it joins.

## Alternatives considered

**Map the Catalog's table in Scheduling's context too.** One table and one worker. Rejected: two
contexts would own one table, and Scheduling would depend on a table whose migrations the Catalog
writes. ADR 0114 exists so that the database says whose a table is.

**Write Scheduling's facts through the Catalog's unit of work, in a shared transaction.** The least
machinery: the outbox stays as it was, and a Scheduling use case would open an ambient transaction
across both contexts, as registration does across the Catalog and Identity (ADR 0040). Rejected:
every Scheduling use case that publishes would commit through two units of work. Scheduling's
consumers already run inside the Catalog outbox's own delivery, where the transaction is not theirs
to open.

**Keyed services instead of a generic port.** `AddOutbox<TContext>(configuration, key)`, and
`[FromKeyedServices("Scheduling")]` on Scheduling's handlers, with the Catalog keeping the unkeyed
registration. Fewer files change. Rejected: a key is a string the compiler does not read, the
unkeyed default would quietly belong to one context, and a wrong key fails at run time. The generic
port fails at compile time, and an existing rule already keeps Scheduling away from the bare unit
of work.

**One operator surface per outbox.** A route that names the module, such as
`/outbox/{module}/poisoned`. Explicit about where a message sits. Rejected: the HTTP contract of
both hosts, the generated client and the BFF would change for a distinction the operator does not
act on. A requeue reads the same whichever table holds the message.

**Carry the participants, or their addresses, on the fact.** The notice would need no read port.
Rejected for the reason ADR 0056 gave for a sanction's address: who to tell is routing, not part of
the fact. A list of participants is also not a primitive, and ADR 0024 keeps the wire primitive.

## Verification

Three rules carry the number of this record.

- **`EveryBoundedContext_MapsAnOutboxOfItsOwn`** builds `TrainingContext` and `SchedulingDbContext`
  without a connection, and asks each model for the envelope and the ledger in its own schema. It
  was made to fail by removing `ApplyOutbox()` from `SchedulingDbContext.OnModelCreating`.
- **`EveryPublisher_NamesTheUnitOfWorkOfItsContext`** reads every constructor of the backend that
  asks for a publisher, and compares the unit of work it names with the context its namespace
  belongs to. It was made to fail by giving
  `PublishIntegrationEventWhenTrainingSessionCanceledDomainEventHandler` an
  `IIntegrationEventPublisher<IUnitOfWork>`.
- **`NoFact_CarriesAConfidentialNote`** reads every integration event and every domain event for a
  property named, or typed, as a note. It was made to fail by adding a `CancellationNote? Note` to
  `TrainingSessionCanceledDomainEvent`.

The merged list and the cross-outbox requeue are held by `OutboxOperationsTests`, the table a
claim reads by `OutboxSessionTests`, and the pairing of each context with its publisher and its
worker by `OutboxServiceCollectionExtensionsTests`.
