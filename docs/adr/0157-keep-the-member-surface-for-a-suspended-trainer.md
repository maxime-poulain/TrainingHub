# 0157 — Keep the member surface for a suspended trainer

- **Status:** Accepted
- **Amends:** [0053](0053-a-suspended-trainer-reads-and-does-not-write.md)
- **Date:** 2026-12-18

## Context

ADR 0053 made a suspended trainer read everything and write nothing on the trainer surface, through
`ActiveTrainerPolicy` named at each write. Members came after it (ADR 0126): a trainer is also a
member, and enrolls, withdraws and changes seat in other trainers' sessions through
`MemberControllerBase`, which names no standing. So a suspended trainer kept the member surface, by
omission rather than by decision, and the functional rules recorded it as **OPEN-30**.

## Decision

**A suspension takes away the trainer surface and nothing a member does.**

- **A suspended trainer still enrolls, withdraws and changes seat** in another trainer's session,
  and still acts on their own account: erasing it, asking for the verification email, choosing the
  language.
- **No action of a controller deriving from `MemberControllerBase` names `ActiveTrainerPolicy`.**

## Consequences

- **A suspension is about what a trainer offers**, the catalog the sanction exists to freeze, and
  not about what they learn as a participant.
- **The two surfaces stay separate by base class**, which a rule reads.

## Alternatives considered

**Take the member surface too.** One rule for the whole account. Rejected: the sanction answers what
a trainer published; a participant's seat in somebody else's session harms nobody the sanction
protects, and taking it would punish the participant for the trainer.

## Verification

`NoMemberAction_IsBehindTheStandingPolicy` reads every action of a controller deriving from
`MemberControllerBase` and fails when one names `ActiveTrainerPolicy`. It was made to fail by naming
the policy on `EnrollmentController.WithdrawEnrollmentAsync`.
