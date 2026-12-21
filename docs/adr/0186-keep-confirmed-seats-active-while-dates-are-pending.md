# 0186 — Keep confirmed seats active while dates are pending

- **Status:** Proposed
- **Amends:** [0166](0166-separate-enrollment-activity-from-attendance.md), [0172](0172-offer-a-place-in-a-full-room-to-the-next-waiting-member.md)
- **Date:** 2026-12-21

## Context

A trainer postpones Monday and Tuesday without assigning new dates. On Wednesday
the participant still holds a confirmed seat. The original times remain visible
as references (NOT-27). Using Tuesday's end to expire that seat would also start
the participant retention clock while the session was still awaiting teaching.

## Decision

**Keep confirmed enrollments active in a published session while any date is pending.**
This proposal for #310 requires business review before release.

- Calculate activity on each read. A pending occurrence grants no access. Return
  directions only for seats on dated occurrences while a scheduled end is still
  ahead. Never use an obsolete slot to start retention or establish attendance.
- Suspend public offers and new enrollments until every date is known. Keep
  waiting positions. Replace each live invitation with a waiting entry at the
  same position and a fresh identifier. An old link or delivery retry cannot
  accept or announce the next offer. Resume in order within the original
  enrollment period, with the usual 24-hour limit.
- Show the principal trainer the elapsed days on the replacement schedule. Flag
  each unresolved occurrence for the trainer after seven elapsed days and for
  administration after fourteen. Both partial and complete postponements follow
  the same rule. Recompute the flag on each read to remove obsolete actions.

## Consequences

The enrollment keeps its status and price. Ordinary withdrawal closes at the
first actual start. Cancellation still settles refunds under the existing rules.
Both application styles use the shared projection and the same public offer
filter. The review appears in the application. No email or escalation job runs.
The business must confirm the reporting, intake, deadlines and escalation channel.

## Alternatives considered

- Expiring activity at the old end would hide withdrawal before teaching begins.
- Granting access for every active seat would direct participants to obsolete appointments.
- Keeping the original invitation deadline would allow a member to lose priority
  without an opportunity to review all dates.
- Sending reminders by email would require a durable delivery record and a fresh
  eligibility check on each retry. A live review avoids stale alerts but depends
  on the trainer and administrator opening their schedules.

## Verification

`SessionOfferRules.PendingDatesKeepSeatsButSuspendPublicOffers` checks the split
between activity and public availability. `EnrollmentAccessQueryTests` checks
delayed joining details, reminder retries and retention. `WaitingListTests`
checks priority and stale invitations. Both hosts exercise rescheduling and
cancellation through `AttendanceTest`.
