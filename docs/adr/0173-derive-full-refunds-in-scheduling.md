# 0173 — Derive full refunds in Scheduling

- **Status:** Accepted — amended by [0182](0182-prorate-refunds-by-undelivered-teaching-time.md) for partial refunds and completion; amended by [0227](0227-refund-a-withdrawal-made-seven-days-before-the-first-class.md): a withdrawal made seven days before the first class is refunded, and settled when it is made
- **Amends:** [0135](0135-cancel-the-enrollments-with-their-session.md)
- **Date:** 2026-12-20

## Context

A participant whose session is canceled before any teaching took place is owed the
agreed price including VAT (FIN-07, FIN-11). A participant who missed a class that
was held has no such right from absence alone. The cancellation fact names the session.
It cannot establish each enrollment's amount.

## Decision

**Scheduling determines the full amount owed. No money changes hands.**

Use the price the enrollment kept at confirmation. Both enrollment reads and the
cancellation notice ask the same `ICancellationRefundQuery` for amounts by enrollment
ID in batches. The query gathers schedules and outcomes. The domain decides eligibility.
No participant name, amount, grade or mark is added to the cancellation fact.

For a canceled enrollment, check that the cancellation matches its session. Before
every first start, no occurrence has been delivered. Once an occurrence begins, it must
have ended by cancellation with an explicit *not given* outcome to prove non-delivery.
A replacement date does not erase the earlier start. Missing, open or interrupted
outcomes provide insufficient evidence. A trainer's removal or suspension (OPEN-11)
and a training withdrawn after the start (OPEN-05) await separate policies.
Cancellation below the minimum follows the same eligibility rule. OPEN-13 concerns
how to pay.

The nullable `FullRefundDue` field represents an established amount in euros. Zero
means the session was free. A missing amount makes no statement on partial eligibility.
The participant sees the same distinction in My enrollments and the cancellation
email. A refusal keeps its existing entitlement (FIN-23). A voluntary withdrawal
creates none (FIN-14).

## Consequences

The amount follows the evidence available when the participant reads the enrollment
or the worker sends the notice. If an outcome is established later, the next read can
show a refund. No second email is sent. No payment ledger or migration is required.
Splitting prices and rounding partial refunds remain open (OPEN-04).

## Alternatives considered

- Persisting an amount at cancellation would miss later evidence and require reconciliation.
- Computing the amount in the mail composer would duplicate the rule in both member reads.
- A separate payments context would require transporting schedules and outcomes across
  a boundary before any funds are collected or transferred.

## Verification

`PriceRules.CancellationRefundsShareOneDecisionAcrossBothHostsAndNotices` checks the
four readers for the common port. `CancellationRefundTests` checks the first start,
replacement dates and uncertain outcomes. SQLite tests exercise the shared query.
