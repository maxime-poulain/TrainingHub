# 0123 — Never cancel a session for its minimum once it has started

- **Status:** Accepted
- **Date:** 2026-12-15
- **Amends:** [0121](0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)

## Context

ADR 0121 settles a session's enrollment once, when it closes. Below its minimum the session is
canceled. One case was left to the worker: a session the settlement reaches only after an outage.
The record said that a session already *over* is settled without being canceled, so that it does not
stay due for ever.

That left the case in between. Enrollment closes no later than the first occurrence starts, and may
close at the very instant it does. If the worker is down across that instant, it can meet a session
whose first occurrence has begun and whose last has not ended. ADR 0121 then canceled the rest:
participants who sat through the first day learned on the second that the session was over.

Asked which outcome they wanted, the business chose to finish a session that has begun rather than
cut it short.

## Decision

**A session whose first occurrence has started is settled without being canceled for its minimum.**

- `TrainingSession.SettleEnrollment` cancels a session below its minimum only when none of its
  occurrences has started yet. Otherwise the session is settled, stays published, and keeps its
  trainer's hours.
- **The record it amends keeps the rest.** Settling still happens once, at the close, in the worker
  each host runs. A session that is over is a session that has started, so the case ADR 0121 named
  is the narrow end of this one.
- **The cancellation cause `BelowMinimum` is only recorded when the session is canceled**, so a
  session under way carries none.

## Consequences

- A participant never loses the rest of a session they already began attending because a worker
  was down. The minimum is a decision about whether to start, not about whether to stop.
- A session under way below its minimum is delivered to the participants it has. Calling it off is
  still the trainer's to do, for a cause of their own.
- The case still needs an outage of the settlement to arise. It was rare before and stays rare; what
  changes is that its outcome is the one the business chose.

## Alternatives considered

- **Cancel what remains, as ADR 0121 did.** Rejected by the business: it cuts short a session
  participants are already attending, for a rule meant to decide whether it takes place at all.
- **Make the enrollment close at least some time before the first occurrence.** Rejected: the
  business wants the trainer to choose the close freely, and a gap would only narrow the window, not
  remove it.

## Verification

- `SettleEnrollment_ASessionUnderWayBelowItsMinimum_SettlesItWithoutCanceling` settles a session
  during its first occurrence. It stays published and settled, and keeps both of its trainer's
  commitments.
- `NoSessionUnderWay_IsCanceledForItsMinimum` asks the domain the same question from the
  architecture suite. Restoring "over" in place of "started" makes it fail.
