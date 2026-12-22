# 0161 — Preserve the enrollment verdict at the close

- **Status:** Accepted — amended by [0165](0165-preserve-a-session-after-its-first-enrollment.md) and [0192](0192-authorize-late-admission-through-a-private-invitation.md)
- **Amends:** [0121](0121-settle-a-sessions-enrollment-once-in-a-worker-each-host-runs.md)
- **Date:** 2026-12-19

## Context

Two participants meet a minimum of two when enrollment closes. One withdraws five seconds
later. If the worker runs at the close, the session goes ahead. If it runs fifteen seconds
later, it sees one seat and cancels. ADR 0121 promises the same verdict in both orders.

Enrollment can also close exactly when the first occurrence starts. Even a healthy worker
then leaves an empty session published and settled (ADR 0123). Taking it back to draft and
giving it new dates would carry that verdict into a period the worker never checks.

## Decision

**Use the seats held at the close. A departure at that instant counts as leaving after the
minimum has been judged.** Enrollment already excludes the closing instant. From then on
the total can only fall. Before returning a seat, `TrainingSession.ReleaseSeat` records
`EnrollmentSettled` if the session has met its minimum and still awaits the worker.
This applies to a member withdrawing and to an erased account. A refused release changes nothing.

Below the minimum the session stays due. Only the worker can cancel for that reason and
release the trainer's time. Its late-start protection stays in force. A session that has begun
cannot return to draft, even while empty. Once settled, its enrollment period is frozen,
including after a reschedule.

## Consequences

The withdrawal saves the verdict with the seat and the enrollment. Competing writes use the
same session version. The next poll skips a confirmed session. No new column, timer or
notification is needed. A trainer can still cancel a session under way until it is over.

## Alternatives considered

- **Count enrollment histories at each poll.** This would require another query and a
  consistent view of the session and its enrollments. The first release already sees the count.
- **Reset the verdict on publication.** This would let a session already under way become
  a draft and would miss a period changed directly after a reschedule.

## Verification

`NoSessionSettledAtItsStart_ReturnsToDraft` failed when an empty session settled at its
start could be unpublished. `Withdraw_AroundTheClose_UsesTheCountAtTheClose` failed for
withdrawals at and after the close before the worker ran, including an account erasure.
The domain suite also covers a departure before the close, a session already below its
minimum and an attempt to replace a settled period.
