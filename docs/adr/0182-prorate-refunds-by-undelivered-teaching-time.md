# 0182 — Prorate refunds by undelivered teaching time

- **Status:** Accepted — amended by [0194](0194-cancel-one-occurrence-and-go-on-with-the-others.md): an occurrence canceled after a participant enrolled still counts in what their price covers; amended by [0196](0196-let-a-participant-decline-one-moved-occurrence.md): an occurrence a participant declined counts as not delivered to them; amended by [0227](0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md): a withdrawal made seven days before the first class is refunded, and settled when it is made
- **Amends:** [0173](0173-derive-full-refunds-in-scheduling.md)
- **Date:** 2026-12-20

## Context

A participant agrees to one VAT-inclusive price for a seat in a session. A three-hour
class and a ninety-minute class have different shares of that price. The second may
be lost to cancellation, or the trainer may declare it not given and never make it up
before completion. In either case the participant missed a third of the instruction.
A personal absence during a class that was held changes nothing (FIN-07–13).

## Decision

**Scheduling computes one refund on the agreed price for the total share of teaching
not delivered. Round the final amount up to the cent.**

Use each scheduled duration once, including after a move. A future occurrence lost
to cancellation contributes its whole duration. A recorded `Given` or `PresumedGiven`
contributes nothing to the refund. A `NotGiven` contributes the entire duration unless
an earlier sitting had begun before a move. An interrupted sitting requires evidence
of the instruction delivered. Neither elapsed time nor a missing historical sheet
can supply that evidence. A replacement given in full settles that occurrence once.

An active trainer declares the total minutes taught on the existing sheet after
an interruption, including a sitting interrupted before a missed replacement.
Exclude breaks. Accept zero only when entered. Cap delivery at the planned duration
of that occurrence, even if instruction ran over. A disputed seven-day presumption
counts as full delivery until an administrator records the corrected minutes.

Administrators find eligible occurrences by Brussels date without loading a roster.
A mark search would miss a presumed occurrence with no recorded marks. Require the
reviewed value and a confidential reason to correct either the presumption or an
existing declaration. Reject stale reviews. Keep each `TeachingRecord` with its
author and instant in the outcome document. The original verdict and marks remain
intact. Older documents have no teaching records and need no backfill.

For a canceled seat, the cancellation must match its session. On completion, the
participant must still hold a confirmed seat. When all the teaching is accounted
for, multiply the agreed price including VAT by undelivered time, divide by total
scheduled time and round up once (FIN-16). One third of €100 yields €33.34.
Two thirds yield €66.67. There is no payment.

Both stacks and the existing cancellation email use `IEnrollmentRefundQuery`.
The port loads schedules and outcomes together for the requested enrollments.
`EnrollmentStatus.RefundDue` returns a `RefundEntitlement`. The two enrollment
reads expose `FullRefundDue`, `PartialRefundDue` and `RefundPending`. A partial
refund can round to the whole price and still be partial. Zero identifies a free
session. No amount and a false pending flag indicate no claim from delivery.

## Consequences

The member can see a pending decision without an amount. The cancellation email
mentions only an established amount. Later evidence changes the next read without
another email. The cancellation event carries no amounts or attendance records.
Withdrawing a catalog offer creates no entitlement if the session continues.
A cancellation following withdrawal, suspension or removal uses the same calculation
for undelivered teaching (OPEN-05 and OPEN-11). Refusal and voluntary withdrawal
retain their own rules (FIN-23 and FIN-14).

## Alternatives considered

- Counting days would refund half the example price for a missed ninety minutes.
- Rounding each occurrence up would refund €66.68 for two thirds of €100.
- Inferring teaching time from the cancellation instant would count breaks and
  delays. Presuming old missing sheets would also invent delivery evidence.
- Persisting the amount would require reconciliation each time a sheet is settled.

## Verification

`PriceRules.PartialRefundsKeepTheAmountAndPendingStateSeparate` guards both
contracts. A nullable `RefundPending` on `EnrollmentHttpResponse` violates the rule.
`PriceRules.CancellationRefundsShareOneDecisionAcrossBothHostsAndNotices` guards
the common port. `RefundEntitlementTests` covers the arithmetic and the missing
evidence. Both application styles exercise cancellation and completion.
`AttendanceTest.InterruptedMinutes_AreDeclaredOnceAndCorrectedAfterReview` checks
permissions, stale writes and amounts on both hosts. `TeachingRecordTests` checks
that the teacher makes the first declaration and the reason stays in the audit history.
