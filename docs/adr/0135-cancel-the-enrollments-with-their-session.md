# 0135 — Cancel the enrollments with their session

- **Status:** Accepted — amended by [0173](0173-derive-full-refunds-in-scheduling.md) for the cancellation refund notice
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md), [0132](0132-stage-each-contexts-facts-in-an-outbox-of-its-own.md)
- **Date:** 2026-12-17

## Context

ADR 0127 left a decision open, on purpose:

> **A canceled session leaves its enrollments confirmed for now.** Cancellation reaching the
> enrollments, a payment awaited before confirmation, and switching seats in a hybrid session are
> decisions of their own, each with the state it brings.

ADR 0132 deferred the same question when it gave Scheduling its notices: the cancellation notice
tells participants the session will not take place, and does not say what becomes of their seat.

The result is a state nobody chose. A canceled session's enrollments stay `Confirmed`. Their
participants cannot withdraw, because a canceled session no longer gives a seat back. "My
enrollments" lists them as held, and only the session beside them says it is off. The functional
rules list it as an open question, OPEN-21 (ENR-21). The notice text the business decided
(OPEN-20) begins its second paragraph with "Your enrollment is canceled automatically", a sentence
the product could not yet make true.

A session is canceled on four roads, all through `TrainingSession.Cancel`: its trainer, the
settlement of its minimum (ADR 0121), and the Catalog withdrawing its training or its trainer
(ADR 0118).

## Decision

**A canceled session ends the enrollments that still held a seat in it, in the transaction that
canceled it.**

- **An enrollment gains a third state, `Canceled`, with `CanceledAt`.** It is final, like
  `Withdrawn`, and kept apart from it: a withdrawal is the participant's choice and a cancellation
  is not, and what is owed to them depends on which one it was. `CanceledAt` is the session's own
  cancellation instant, so every enrollment the session ended says the same.
- **The reaction is a handler of `TrainingSessionCanceledDomainEvent`**,
  `CancelEnrollmentsWhenTrainingSessionCanceledDomainEventHandler`. The unit of work dispatches it
  before its save, so the enrollments are written by the save that canceled the session
  (ADR 0002). One handler covers the four roads, because they all raise the event.
- **`EnrollmentDomainService.CancelWithItsSession` is the one door**, as for enrolling and
  withdrawing (ADR 0127). It refuses an enrollment whose session is not canceled, and one that no
  longer holds a seat.
- **The seats stay counted.** A canceled session takes nobody new, so a seat given back would serve
  no one. Kept, the count records how many held a seat when the session was called off. The rule
  ADR 0127 set, that a session's seats are its active enrollments, now reads: its active
  enrollments, or, once it is canceled, the enrollments that ended with it.
- **A session's participants include the enrollments that ended with it.** The trainer's list of
  participants and the recipients of the cancellation notice read `Confirmed` and `Canceled`
  alike. Otherwise a canceled session would have no participants left to tell. Every question about
  holding a seat (enrolling twice, "my active enrollments", the unique index) still reads
  `Confirmed` alone.
- **The cancellation notice now says it**, in the decided words: "Your enrollment is canceled
  automatically: there is nothing you need to do." The refund sentence stays out, because no
  payment exists (NOT-10).
- **The enrollments of sessions canceled earlier are brought in line by the migration.** It cancels
  each `Confirmed` enrollment of a `Canceled` session, at the session's recorded cancellation
  instant. A session canceled before cancellations were recorded has none, so its last change
  stands in. Going back down restores `Confirmed`.

## Consequences

- OPEN-21 is settled, and the functional rules ENR-21, NOT-10 and AC-CAN-05 change with it.
- A participant of a canceled session reads "Canceled with the session", with its cause when the
  session is read, and is offered no withdrawal. The HTTP contract's `status` may now say
  `Canceled`.
- A refund, when payment arrives, keys on `Canceled` and the `AgreedPrice` the enrollment kept.
  Nothing here computes one.
- A cancellation that fails to end an enrollment is a defect, not a refusal: the handler aborts the
  save rather than leave a participant holding a seat in nothing.
- A cancellation now loads the session's active enrollments in its transaction. A session holds at
  most its capacity, so the cost is bounded.

## Alternatives considered

- **Reuse `Withdrawn`.** No new state, but the history could no longer tell a participant's choice
  from the session's cancellation, which is the difference a refund turns on.
- **End the enrollments from the published fact**, in a consumer of
  `TrainingSessionCanceledIntegrationEvent`. Retried and decoupled, but it runs after the commit: for
  a moment the session is canceled and its participants still hold seats, and the notice might be
  composed in that moment. Both aggregates are Scheduling's, in one unit of work, so nothing calls
  for eventual consistency here.
- **Give the seats back.** That keeps the old rule word for word, but it erases how many held a
  seat, which the trainer's list and any refund still need.
- **Leave the enrollments confirmed, and close OPEN-21 that way.** No code changes, but the notice
  could never say what becomes of the seat, and a participant would hold a seat in a session that
  does not exist.

## Verification

- **`ACanceledSession_EndsItsEnrollments_InTheTransactionThatCanceledIt`**, in `EnrollmentRules`,
  requires a handler of `TrainingSessionCanceledDomainEvent` that takes `IEnrollmentRepository`. It
  also refuses any consumer of `TrainingSessionCanceledIntegrationEvent` that takes one. It was made
  to fail by turning the reaction into a consumer of the published fact.
- `EnrollmentDomainServiceTests` covers the refusals and the success, and that the seat stays
  counted. `EnrollmentCancellationTests` cancels a session through the real domain-event
  interceptor and reads the enrollments back. `ParticipantAccountQueryTests` shows that a seat
  ended with its session is still written to.
- The migration's data step runs only against SQL Server, which the integration suites start in
  CI.
