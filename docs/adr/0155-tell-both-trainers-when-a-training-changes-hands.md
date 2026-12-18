# 0155 — Tell both trainers when a training changes hands

- **Status:** Accepted
- **Date:** 2026-12-18

## Context

`TrainingTransferDomainService` hands a training to another trainer when the recipient's catalog
allows it (ADR 0036). The recipient is not asked, and nobody is told: the training appears in the
recipient's list with no word about where it came from, and leaves the giver's without a trace
either of them could keep. The transfer commits `TrainingTransferredIntegrationEvent`, which only
the search index consumes. The functional rules recorded it as **OPEN-39**.

## Decision

**Both trainers are told when a training changes hands, each at their account's address and in
their own language.**

- **`SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler`**, in
  `Shared.Catalog.Application`, consumes the fact. It reads the training's title at delivery,
  through `ITrainingTitleQuery`, and each trainer's account through `ITrainerAccountQuery`, where
  their address and language are read (ADR 0091).
- **The giver reads whom it went to, and the recipient whom it came from**, through
  `INotificationComposer.TrainingHandedOver` and `TrainingReceived`, in English, French and
  Russian. When the other trainer's account is gone, the notice says "another trainer" in the
  reader's language rather than a name.
- **Each side is told on its own.** An account the query cannot find is logged and skipped, and the
  other side is still told. A training gone since is told to nobody, since there is nothing left to
  name. Nothing throws for an absence a retry would read again (ADR 0033, ADR 0034).
- **The recipient's consent is still not asked.** A transfer stays one act of its giver's; the
  notice tells the recipient what they received, and the recipient can hand it back.

## Consequences

- **Neither trainer learns of a transfer by surprise**, and each keeps a written trace of it.
- **One more consumer of the fact, and one more fact feeding Notification**, which the counted and
  named sentences of the README and the strategic design say.
- **A transfer the recipient did not want is undone by a second transfer**, which the notice
  invites, rather than by a refusal the transfer would have had to wait for.

## Alternatives considered

**Nobody told, as before.** Nothing to build. Rejected: a training appearing in a list unannounced
is a support question waiting to be asked, and the giver has no record that it left.

**Ask the recipient to accept.** The recipient decides. Rejected for now: it makes a transfer a
pending state with a lifecycle of its own — offered, accepted, declined, expired — for a case the
notice and a transfer back already answer.

**Carry the title in the fact.** The consumer would read nothing. Rejected: the fact is versioned in
its envelope (ADR 0024), and a title read at delivery is the one the trainers see, as every other
notice reads what it names (ADR 0056).

## Verification

`ATransfer_IsToldToTheTrainersByAConsumerThatWritesToThem` finds the Catalog's consumers of
`TrainingTransferredIntegrationEvent` and fails when none of them takes `IEmailSender`. It was made
to fail by removing the email sender from the consumer's constructor.
`TransferNoticeIntegrationEventHandlerTests`, `NotificationComposerTests` and the TestKit's
`TrainingTransferTest.ATransfer_IsToldToBothTrainers_ThroughRealSmtp` prove what each trainer reads,
the last through real SMTP against both hosts.
