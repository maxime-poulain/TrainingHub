# 0227 — Refund a withdrawal made seven days before the first class

- **Status:** Accepted
- **Amends:** [0173](0173-derive-full-refunds-in-scheduling.md), [0182](0182-prorate-refunds-by-undelivered-teaching-time.md)
- **Date:** 2026-12-27

## Context

A participant may give their seat back until the first class starts (ENR-10). ADR 0173 and ADR 0182 say that a voluntary
withdrawal creates no refund, so somebody who withdrew three months ahead was owed nothing, while the trainer had three
months to find somebody else. Enrolling early was a risk nobody had a reason to take.

The owner changed that ([#502](https://github.com/maxime-poulain/TrainingHub/issues/502)). A participant who withdraws
seven days or more before the training is refunded, without asking anybody.

The refunds of ADR 0173 and ADR 0182 are derived at each read, because what was taught may still be established or
corrected later. A withdrawal depends on dates that move: the trainer may postpone the first class the day after somebody
left. Reading the present schedule would then change what a person who is gone is owed.

## Decision

**A participant who withdraws at least seven days before the first class is owed the full agreed price, and that is settled when they withdraw.**

- **The refund deadline is seven times 24 hours before the first class that has a date**, that instant included. Hours are
  counted, not calendar days, as ADR 0142 counts the forty-eight hours of a seat change. Across a change of clocks, the
  deadline of a class at 9:00 is 8:00 or 10:00. `Enrollment.RefundDeadlineOf` and `Enrollment.IsBeforeRefundDeadline`
  hold it for the withdrawal and for the reads that announce it.
- **While every class awaits a new date, a withdrawal is refunded.** No deadline can be counted, and the participant did
  not cause the wait. This answers OPEN-55.
- **What is owed is settled when the participant withdraws, and nothing changes it afterward.** `Enrollment` stores
  `WithdrawnWithRefund`, and `WithdrawalRefundDue` answers the agreed price including VAT from it. A class moved or a
  session canceled later changes nothing.
- **An erased account is refunded as a withdrawal at that instant would be.** Its seats are given back the same way
  (ADR 0127), and leaving the platform is no reason to lose the money. Scheduling learns of the erasure through the
  outbox, so `AccountErasedIntegrationEvent` says when it happened (`ErasedAt`): a late delivery costs nobody a refund.
- **A transfer refunds nothing.** The new seat replaces the former one at the same price. A transfer made after the refund
  deadline of the session it leaves also loses the refund in the next one, and in those after it:
  `Enrollment.RefundLostByTransfer`. Otherwise a transfer to a session far ahead, followed by a withdrawal, would get
  around the deadline. What a late transfer lost stays lost, even when every class of the new session loses its date.
- **A promise no longer due refuses the withdrawal.** My enrollments reads `withdrawalRefund` before it asks for a
  confirmation, and sends back `refundExpected` when it announced a refund. If the deadline passed or a class moved
  meanwhile, the answer is `409` with `Enrollment.RefundNoLongerDue`, the seat is kept, and the page shows the new
  situation. A transfer keeps the same promise: its dialog says whether the refund of a later withdrawal is kept, sends
  `refundExpected`, and a refusal changes neither session. A caller that promises nothing goes on without this check.
- **Nothing is announced for a free session**, which owes nothing (FIN-02). The confirmation email of ADR 0136 states the
  amount owed, or that nothing is refunded. It says nothing of a refund for a free session or a transfer.

## Consequences

- A trainer can lose several participants eight days before the start, with little time to fill the seats. The seven days
  reduce that risk without removing it.
- The withdrawals recorded before this record keep the former rule. The migration gives both columns `false`, and nothing
  is computed again. A transfer made late before this record is not marked either, so its participant is refunded if they
  withdraw in time from the session they moved to.
- Two columns are added to the enrollments. The contracts gain `withdrawalRefund` on both member reads and
  `refundExpected` on the withdrawal and on `POST /Enrollment`, and `fullRefundDue` is now read on a withdrawn enrollment
  too.
- An erasure staged before this record carries no `ErasedAt`. Its refund is judged at the delivery.
- The dialog of a transfer does not say whether the deadline of the new session has already passed. It names the rule,
  seven days before the first class, beside the dates of that session.
- No money moves. Scheduling establishes what is owed, as ADR 0173 and ADR 0182 do.

## Alternatives considered

**No refund for a withdrawal**, as the code did. The trainer keeps the money whoever leaves. Rejected: the owner chose to
refund whoever leaves the trainer time to fill the seat.

**Derive the refund at each read**, as ADR 0173 and ADR 0182 do. Nothing is stored and one query answers for every refund.
Rejected: the answer would follow the present dates of a session the participant left. A first class moved to next month
would turn a late withdrawal into a refunded one, and a class moved closer would take back money already announced.

**Store the amount, or the deadline in force at the withdrawal.** The row would explain itself. Rejected: the amount is the
agreed price, which never changes, so a copy could only disagree with it. `WithdrawnAt` already says when.

**Count seven calendar days**, up to the end of the day in Brussels. People count that way. Rejected: the owner confirmed
the exact instant, and a second way of counting beside the forty-eight hours of ADR 0142 would have to be explained on
every screen.

**Withdraw anyway when the promised refund is no longer due.** The participant asked to leave, and one click fewer is
simpler. Rejected: they decided on an amount they read. Leaving without it is another decision, and only they can take it.

**Compare the version of the enrollment, or of its session, instead of asking what was promised.** The unit of work already
settles races that way. Rejected: the deadline passes without any row changing, so a version sees nothing. It would also
refuse a withdrawal for changes that leave the refund as it was.

**Refund a transfer like a withdrawal and charge the new seat.** One rule for every departure. Rejected: nothing is paid
here, the two prices are the same by rule (ENR-62), and both reads would show an amount owed to somebody who still holds a seat for it.

**Keep the refund after a late transfer.** Nothing to store and nothing to explain. Rejected: the deadline would bind
nobody who has another session of the same training to move to for a minute.

## Verification

`PriceRules` holds the decision with two rules that read the compiled calls:

- `EveryAnswerOnAWithdrawalRefund_ComesFromTheEnrollmentsOwnDeadline` finds the domain service and the projection of the
  member reads behind `Enrollment.IsBeforeRefundDeadline`, and the confirmation email behind the shared refund query. It
  was made to fail by a projection that compared the dates itself.
- `TheRefundOfAWithdrawal_IsSettledByTheWithdrawalAlone` accepts one writer of each stored answer. It was made to fail by a
  `CancelWithItsSession` that cleared `WithdrawnWithRefund`.

What a rule cannot read is tested: `WithdrawalRefundTests` in the domain for the instants, the dates that move and the
transfers, `WithdrawalRefundReadTests` for what is stored, and one scenario of the shared TestKit over both hosts for the
refused promise.
