# 0119 — Bring a fact of another context to the aggregate through a port of its own

- **Status:** Accepted — amended by [0120](0120-name-a-sessions-trainer-by-the-catalogs-trainer-not-by-an-account.md): the owner question it stood beside is `ITrainingOwnerQuery` now
- **Date:** 2026-12-14
- **Amends:** [0116](0116-ask-another-context-through-a-port-no-context-owns.md)

## Context

A training session is offered for enrollment only while its training is on offer. The business
said so when it answered what happens to a session whose training is unpublished or withheld: the
draft stays, and publishing it is what has to ask whether the training is on offer again (ADR 0118).
"On offer" is the Catalog's public visibility: the training is published — neither withdrawn by its
trainer nor withheld by an administrator — and its trainer is not suspended (ADR 0050, ADR 0056).

The rule is `TrainingSession`'s. The fact it turns on is held by another bounded context. Two
accepted records each settle half of that, and neither settles both:

- **ADR 0030** brings a fact the aggregate cannot see to the aggregate, through a port declared
  beside it, so the rule stays in the domain and a behavior that needs the fact cannot be called
  without it: `Training.PublishAsync(ITrainerStanding, ITrainingCounter, …)`. Every port of that
  family is answered by its own context's infrastructure.
- **ADR 0116** declares a question one context asks another in `TrainingHub.Shared.Application`,
  where no context is named, and has it answered by the context that knows. Its first question,
  whose a training is, is asked by Scheduling's application layer, which settles the answer itself:
  an unknown training and somebody else's are both "not found".

The domain may reference the kernel and nothing else, so `TrainingSession` cannot name ADR 0116's
port. And this fact is not the application's to settle: it is one of the rules a draft is held
to when it is published, which the session reports together in one answer.

## Decision

**The session asks through a port of its own, and its adapter passes the question to the port no
context owns.**

- **`ITrainingOffer`**, declared in the Scheduling domain beside `TrainingSession`, speaks
  Scheduling's `TrainingId` and answers the bare fact. `TrainingSession.PublishAsync(ITrainingOffer,
  now, …)` asks it about **its own** training and refuses with `TrainingSession.TrainingNotOnOffer`
  among every other missing piece. Publishing without answering the question does not compile, and
  no caller can answer it about the wrong training — the two things ADR 0030 wants of the shape.
- **`ITrainingOfferQuery`**, declared in `TrainingHub.Shared.Application/Queries/` beside
  `ITrainingOwnerAccountQuery`, speaks a `Guid` and answers the same fact. ADR 0116's rule holds it
  to exactly one adapter: `TrainingOfferQuery`, in the Catalog's infrastructure.
- **`TrainingOffer`**, in Scheduling's infrastructure, implements the first by calling the second.
  It translates an identifier and nothing else: it decides nothing, so no half of the rule leaks
  into it.
- **The Catalog answers from its write model**, one join between a training and its trainer, and
  not from the search index that also composes this visibility. The index learns of a change after
  the commit, through the outbox; a session published on it could follow a training withdrawn a
  moment earlier, and the publication commits at once.

A rule, `TheOfferOfATraining_ReachesTheSessionThroughAPortOfItsOwn`, holds the three ends: the
session's behavior asks the domain port, the domain port is answered only in Scheduling's
infrastructure, by an adapter that asks the context-free port, and that port is answered only by
the Catalog.

## Consequences

- **Two interfaces for one fact.** That is the price of the two records together, and the reason
  for this one: a reader who meets `ITrainingOffer` and `ITrainingOfferQuery` side by side should
  find why both exist written down rather than infer a duplicate.
- **ADR 0116's seam grows.** It said the seam between the two contexts was two files, one port and
  one policy name, and that publishing would bring a third fact "the same way". It came the same
  way to `Shared.Application`, and by this record's shape to the session: the seam is now two
  questions, one policy name and the adapter that brings the second question to the domain.
- **The check is a pre-check.** A trainer can withdraw a training between the question and the
  commit, and the session is then published for a training no longer on offer. The Catalog's
  `TrainingUnpublished` or `TrainingWithheld` fact then reaches it through the outbox, and ADR 0118's
  consumer cancels it, since nobody has joined it yet. Serializing the two contexts would need a
  transaction across them, which this platform does not coordinate.
- **The next fact of another context a Scheduling rule needs comes the same way**: a port beside
  the aggregate, a question in `Shared.Application`, an adapter between them.

## Alternatives considered

**Let the application ask ADR 0116's port and hand the session a boolean.**
`PublishAsync(trainingIsOnOffer: …, now)` keeps the decision in the domain and needs one interface
instead of two. Rejected: the boolean can be computed for any training and passed to any session,
which is exactly the mistake a port asked by the aggregate about its own training cannot make, and
it would make this the one publication rule whose input the caller prepares.

**Refuse in the application layer, before publishing.** As the owner question is answered.
Rejected on ADR 0030's ground: the rule would exist twice, once per stack, and the domain — where
the README says publication rules live — would not hold it. It would also be reported apart from
every other missing piece, which the domain reports in one answer.

**Let the Scheduling domain reference `TrainingHub.Shared.Application`.** One interface, no adapter.
Rejected: the domain references the kernel and nothing else, and that layer carries the outbox, the
notifications and every other question no context owns — a domain that can see them is one that
will use them.

**Answer from the search index.** It already composes exactly this visibility, and reading it
needs no join. Rejected for the race described above: the index is eventually consistent by design
(ADR 0025, ADR 0059), and a decision committed at once should read what is committed.

## Verification

- `TrainingSessionPublicationTests` proves the rule in memory: a complete draft is refused while
  its training is not on offer, an empty one hears of everything it lacks at once, and the session asks
  about its own training and no other.
- `TrainingOfferQueryTests` proves the Catalog's answer against SQLite: published and offered by
  an active trainer is on offer; unpublished, withheld, a suspended trainer, an unknown identifier
  and the empty identifier are not.
- `TrainingSessionTest` in the shared TestKit proves the chain on both hosts against SQL Server: a
  session whose training was unpublished is refused with the session's own code.
