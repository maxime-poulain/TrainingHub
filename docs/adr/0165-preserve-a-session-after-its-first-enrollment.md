# 0165 — Preserve a session after its first enrollment

- **Status:** Accepted
- **Amends:** [0118](0118-let-scheduling-answer-what-happens-to-a-training-in-a-consumer-of-its-own.md), [0161](0161-preserve-the-enrollment-verdict-at-the-close.md)
- **Date:** 2026-12-20

## Context

A participant withdraws and frees the last seat. The trainer could then return the
session to draft and discard it. The participant still saw the withdrawn enrollment
in My enrollments, but its session was gone (#260). Deleting or transferring the
training or deleting the trainer could also discard that draft.

## Decision

The first enrollment prevents the session from returning to draft. A withdrawal
releases capacity and leaves the session available under its usual enrollment
rules. The trainer can still cancel it. A draft can be discarded only if nobody
ever enrolled.

Scheduling already persists `EnrollmentHasBegun` on the session. Reserving the
first seat and returning to draft compete on the same row version. The aggregate
can decide locally in both application styles.

## Consequences

A draft stored under the earlier rule may already have enrollment history. A
manual discard fails. A reversible withdrawal preserves the draft. A final
withdrawal frees the calendar and cancels such a draft with the existing system
cause and cancellation event unless all its occurrences have ended. An expired
draft keeps its history without a late cancellation. No draft is automatically
republished. This change cannot reconstruct sessions deleted before deployment.

## Alternatives considered

Deleting withdrawn enrollments loses the agreed price and the participant's
history (ADR 0127). Blocking only the discard would still let the trainer hide
a session whose schedule is frozen. Canceling on the last withdrawal would deny
other members a seat while enrollment is open.

## Verification

`EnrollmentSettlementRules.AWithdrawalCannotMakeASessionDisposable` checks the
transition. The shared HTTP scenario in `EnrollmentTest` follows a withdrawal
through the refused requests, a new enrollment and cancellation. The SQL Server
test `OnlyOneOfEnrollmentAndUnpublishCanCommit` exercises both commit orders.
