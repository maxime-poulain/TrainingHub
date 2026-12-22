# 0192 — Authorize late admission through a private invitation

- **Status:** Accepted
- **Amends:** [0161](0161-preserve-the-enrollment-verdict-at-the-close.md)
- **Date:** 2026-12-22

## Context

Enrollment closes on Friday. The session meets its minimum, then a participant withdraws
on Saturday. A member can take that place before Monday’s first occurrence if the trainer
invites them and they agree (#328, ENR-61). The release must keep the original verdict even
if the settlement worker has yet to run.

## Decision

**Only `EnrollmentDomainService` may exchange an offer for a seat.** Keep the close final
and require a new, personal offer for each exception. This amends
ADR 0161’s assumption that the participant count can only fall after closing. The first
invitation can record a minimum already reached, just as a withdrawal can. Only the worker
can cancel for a shortfall. No invitation counts toward the minimum.

- The active session owner authorizes one offer. The session keeps the positions of members
  still waiting at the close, including offers cut short by it. Their positions give them
  first choice of onsite seats in order, without holding capacity. Remote seats have no
  capacity limit. A member can share their own account reference for a direct invitation.
- A fresh entry expires at the earlier of 24 hours and the first scheduled start. The
  session keeps the approving trainer, instant, seat and offer identity on a `LateApproval`.
  Acceptance adds the enrollment identity and time. Only the enrollment keeps the lasting
  link to the participant, so unlinking it under ADR 0184 remains effective.
- Use the existing offer event, eligibility check and private delivery. A declined or expired
  invitation releases its reservation. Any successor still needs the trainer’s approval.
  The session checks the
  actual start again, even if a date moved. A single save records consent and enrollment
  under the same commitment lock and session version as ordinary acceptance.

## Consequences

Former priority must survive settlement and post-close releases. Positions already deleted
before deployment cannot be reconstructed. Nothing grants access until enrollment succeeds.
An invitation to an ineligible account creates no notice or admission.

## Alternatives considered

Reopening enrollment would let anyone claim a released seat. Extending an old link would
let a waiting member accept without a new approval. Adding someone directly to the roster
would skip their decision on the price, delivery and dates.

## Verification

`OnlyTheEnrollmentDomainService_ConsumesAnOffer` checks callers in the compiled backend.
A temporary call from `TrainingSession.DeliberateViolation` to `TakeOfferedSeat` made it fail.
`InviteAfterClose_WithdrawalPreservesPriorityAndRequiresConsent` exercises both orders of the
worker and the departure, a stale link, a previous refusal and a calendar conflict.
`AfterClose_OnlyTheOwnerInvitesAndOnlyTheMemberAccepts` defines the scenario for both HTTP hosts.
