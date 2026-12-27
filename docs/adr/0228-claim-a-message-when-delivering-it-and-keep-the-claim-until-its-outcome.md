# 0228 — Claim a message when delivering it, and keep the claim until its outcome

- **Status:** Accepted
- **Amends:** [0025](0025-deliver-the-outbox-with-a-hosted-service-in-each-host.md)
- **Date:** 2026-12-27

## Context

ADR 0025 claims a whole batch in one statement and delivers it message by message under the one
lease that statement wrote. Three tests against SQL Server showed what follows when the first
delivery outlasts the lease.

- A rival claims the batch again and delivers it. The first worker, which still holds the rows in
  memory, then runs a consumer for a message the rival had already delivered.
- The first worker saves its outcome by identifier alone. A success clears the rival's lease, and
  so does a failure, which also spends an attempt that was not the rival's.

Refusing the late write is not enough by itself. A consumer slower than the lease would lose its
message to another worker on every attempt, have every outcome refused, and be run without end,
because a refused outcome is never counted as an attempt.

## Decision

**A worker claims a message when it is about to deliver it, keeps the claim while it delivers, and
records nothing once another worker has claimed the message.**

- **One claim, one message.** The claim is the same `UPDATE … OUTPUT` under `UPDLOCK, READPAST,
  ROWLOCK`, over the oldest row owed. `OutboxOptions.BatchSize` is the most messages one pass
  delivers.
- **The lease is renewed while the consumers run.** `OutboxProcessor` renews `ClaimedUntil` every
  third of `OutboxOptions.LeaseDuration`, on the outbox's own session, through
  `OutboxMessage.RenewLease`. A lease lapses when its worker stopped or could no longer write.
- **The claim is the envelope's concurrency token.** `ClaimedBy` and `ClaimedUntil` are mapped as
  concurrency tokens, so every write of the envelope states the claim it was read under. A refused
  save writes neither the envelope nor the ledger rows that travel with it.

## Consequences

- **A message a rival delivered is left alone,** and so are the rival's claim, its attempt count and
  its ledger.
- **Delivery stays at least once.** A consumer already running when its worker loses the claim
  finishes, and the worker that took the message runs it again (NOT-07).
- **A consumer that never answers keeps its message claimed** for as long as its worker runs. Before,
  another worker took the message after one lease and met the same dependency. A time limit on a
  consumer would be a decision of its own.
- **One claim per message** costs one round trip per message where a batch cost one. A message was
  already saved on its own, so a delivery makes the same number of writes or one more.
- **No migration.** A concurrency token is a property of the model and adds no column.

## Alternatives considered

**Keep the batch claim and renew each row before delivering it.** One claim statement stays one
round trip for the batch. Rejected: every message then needs a conditional write before its
delivery, which is the cost of claiming it, and the rows waiting behind a slow delivery stay
reserved by a worker that is not delivering them.

**Lengthen the lease.** No code changes. Rejected: a longer lease makes the overlap rarer without
removing it, and keeps the messages of a stopped worker waiting that much longer.

**Refuse the late write without renewing the lease.** The smallest change that stops the
overwriting. Rejected: a consumer slower than the lease would never be recorded, and would run again
on every expiry.

**Let a worker that lost its claim still record a success.** The delivery did happen. Rejected: the
worker cannot tell what the present claimant has done since, so only the claimant writes the row.

**A `rowversion` on the envelope.** The token the aggregates use. Rejected: it needs a column and a
migration in every context that maps an outbox, and the claim already changes on every takeover.

## Verification

`EveryOutbox_RefusesAWriteFromAStaleClaim` reads each context's model and asks for both concurrency
tokens. It was made to fail by removing `IsConcurrencyToken()` from `ClaimedUntil`. The behavior is
held against SQL Server by `OutboxLeaseTests`: a stale worker writes nothing while the rival delivers
and after it delivered, an expired batch is not replayed, and a delivery longer than the lease keeps
its claim.
