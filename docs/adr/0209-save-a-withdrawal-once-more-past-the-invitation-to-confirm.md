# 0209 — Save a withdrawal once more past the invitation to confirm

- **Status:** Accepted
- **Amends:** [0164](0164-distinguish-a-lost-write-from-a-failed-precondition.md)
- **Date:** 2026-12-23

## Context

A participant withdraws until the first occurrence starts. During the last week before it, the
reminder worker of each host also records on the enrollment that its participant was asked to confirm
their attendance: `Enrollment.InviteToReconfirm` sets `InvitedScheduleId`, and the save moves the
row version of the enrollment. A withdrawal read before that save and written after it is refused, and
the participant is answered a conflict (409) about a change nobody made and nothing on their screen
shows.

The invitation has no say in the withdrawal. `EnrollmentDomainService.Withdraw` never reads
`InvitedScheduleId`, and the worker writes nothing on the session. It is also the only writer today
that changes a confirmed enrollment before the session begins and leaves everything else as it was:
every other one changes another column of the enrollment, the version of its session, or both.

ADR 0164 says that no action is retried automatically, so that a client can refresh before deciding.
The project owner decided
([Issue #427](https://github.com/maxime-poulain/TrainingHub/issues/427)) that this one withdrawal is
tried once more and that the participant notices nothing, while any other change still answers the
conflict (ENR-108).

## Decision

**A withdrawal that lost its save to the invitation to confirm, and to nothing else, is saved once
more, and no other action is saved again.**

- **The same withdrawal is saved, not a second one.** Nothing is loaded over the decision and the
  domain is not asked again. The withdrawal, the seat given back and the fact its event already staged
  in the outbox (ADR 0002) are written by the second save as the first one would have written them.
- **The repository says what won.** `IEnrollmentRepository.AcceptConcurrentInvitationAsync` answers
  whether the invitation is the only thing recorded since the enrollment was read. When it is, the
  enrollment takes over the invitation and the version that came with it.
- **Everything else is refused by default.** The adapter reads the stored enrollment a second time,
  without tracking, and compares every value the model maps with the one first read, documents and
  histories included. Only `InvitedScheduleId`, `ModifiedOn` and `RowVersion` may differ, and
  `InvitedScheduleId` must. The list compared is the model's own, so a column added later is compared.
- **The session keeps the version first read.** A session changed meanwhile refuses the second save:
  its schedule or its seats may have changed.
- **Once.** A second conflict answers 409. There is no loop.
- **`EnrollmentChange.WithdrawAsync` alone asks.** The other changes that share its path, a change of
  seat, a decline, a break, a request for accommodations, a reply or a departure in progress, answer the
  conflict as before, and so does every other action. The rest of ADR 0164 stands.

## Consequences

- **The participant is told once and the seat is given back once**, in one commit. What the worker
  recorded stays on the withdrawn enrollment.
- **The invitation is normally not sent.** It leaves through the outbox, and its consumer asks
  `IReconfirmationQuery` again before it writes: a withdrawn participant has nothing left to confirm
  and receives nothing (NOT-34). If that email had already left when the withdrawal was saved, the
  participant holds an invitation to confirm a seat they gave back. My enrollments shows the withdrawal
  and offers no reply. That was already true of anybody who withdraws a moment after being invited.
- **A withdrawal that meets the worker costs one more read and one more save.** Any other costs nothing
  more.
- **A new value written with the invitation brings the conflict back.** If the worker ever records
  something else on the enrollment, the comparison refuses it until this decision is taken again. That is
  the safe direction, and `WithdrawalRaceTests` would show it.
- **The other actions of a participant still meet the worker.** A change of seat or a request for
  accommodations sent at that instant is answered 409, and asking again succeeds.
- **When the withdrawal commits first, the worker loses its batch** and takes it up at its next poll
  (ADR 0121), without the withdrawn enrollment.

## Alternatives considered

**Answer the conflict, as before.** One rule for every action and nothing to maintain. Rejected: the
participant is asked to review a change that does not exist, and the owner decided otherwise.

**Run the whole use case again in a new scope.** It decides on fresh data. Rejected: both stacks
would open a scope inside a request and resolve their own services from it, and the withdrawal would be
decided twice. A second decision made on a schedule the participant never saw is what ADR 0164 forbids.

**Forget what is tracked, reload and decide again in the same scope.** It needs no comparison.
Rejected: the fact already staged for the outbox has to be found and removed, or the trainer is told
twice, and it is a second decision as well. A reload that keeps nothing of the first read cannot tell an
invitation from a change of schedule.

**Record the invitation in a ledger, outside the enrollment**, as the reminders are (ADR 0140,
ADR 0197). The worker would no longer touch the enrollment and the two would never meet, for any action.
It is the best of the others. Rejected for now: it moves stored data and the reads that ask whether an
invitation was recorded, to settle a rare race. It is the way out if another action needs the same
exception.

**Make the worker and the withdrawal wait for each other on an application lock.** Neither would
lose. Rejected: the worker settles up to a batch of enrollments in one save and would hold a lock for each
of them, and every withdrawal would pay for a lock only the last week needs.

**Ignore the conflict on the enrollment's row.** One line of code. Rejected: the
withdrawal would write over whatever a later feature stores on the enrollment alone, and nobody would be
told.

## Verification

`EnrollmentRules.OnlyAWithdrawal_TakesInTheInvitationRecordedMeanwhile` reads the compiled calls of the
port and of its adapter, a method handed over as a delegate included. It was made to fail by letting
`EnrollmentChange.LeaveAsync` ask the question, and `DeleteAccommodationRequestAsync` hand it over.

What a rule cannot see is proven by tests. `ConcurrentInvitationTests.AnyOtherStoredValue_IsRefused`
walks the model and reads each mapped value as something else in turn. It failed when one column and one
history were left out of the comparison. `WithdrawalRaceTests` runs the worker and the rival use cases
against the withdrawal on SQL Server, and failed with `ConcurrencyConflict` before this decision was built.
`EnrollmentApplicationServiceTests` and `EnrollmentHandlerTests` hold both outcomes in each stack.
