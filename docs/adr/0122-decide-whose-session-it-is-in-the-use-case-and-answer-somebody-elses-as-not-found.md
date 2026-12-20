# 0122 — Decide whose session it is in the use case, and answer somebody else's as not found

- **Status:** Accepted — amended by [0152](0152-answer-a-write-to-somebody-elses-training-as-not-found.md): a write to somebody else's training is answered as not found too, since an unpublished or withheld training's identifier is not public. See [0181](0181-separate-exclusion-and-correction-authority.md) for administrative exclusions — amended by [0183](0183-confirm-temporary-teaching-per-occurrence.md) for temporary teaching assignments
- **Date:** 2026-12-15

## Context

The Catalog decides who may change a training at the boundary. `TrainingOwnerPolicy` names the
writes that address `/Training/{trainingId}`, and its handler asks `ITrainingOwnerQuery` whether the
caller owns the training in the route. A training somebody else owns is refused with a `403`. That
answer costs nothing to the owner, because the catalog is public: a training's identifier is on
every page that shows it.

Scheduling grew thirteen operations on a training session, and none of them carries a policy of
that kind. Each write is behind `ActiveTrainerPolicy` (ADR 0053), and the controllers' base carries
`TrainerPolicy`. Whose session it is was decided inside each use case: the session was loaded,
compared with the caller's trainer, and answered as not found when it was somebody else's. The
controllers' remarks said so. No record did, and nothing held it:
- planning an occurrence compared the trainer in each stack, in two copies of the same lines;
- the HTTP tests proved the answer for five operations out of thirteen;
- a new operation could load a session and forget to compare.

A reviewer asked, reasonably, why the two contexts differ, and whether the second one is open.

## Decision

**Every use case that addresses a session by its identifier finds it through one guard, which
answers somebody else's as not found.**

- **The guard is `OwnTrainingSessionChange`, in `Shared.Scheduling.Application`, used by both
  stacks.** `FindOwnAsync` is the one place a session is loaded by its identifier for a caller. It
  answers `null` when the session does not exist or is not the caller's trainer's, and the use case
  answers `ErrorCodes.NotFound`. Every change goes through one of its forms:
  - `EditAsync` and `EditWithTheCalendarAsync` hold an edit to the version the caller read;
  - `ActAsync`, `ActWithTheCalendarAsync` and `DecideWithTheCalendarAsync` take an action;
  - the forms "with the calendar" load the trainer's calendar too, for the planning domain service
    (ADR 0117).
- **Not found, not forbidden.** A session is read by nobody but its trainer. A `403` would tell a
  caller that an identifier names a session somebody has, which a `404` does not.
- **In the use case, not at the boundary.** A use case of either stack can be reached by something
  other than a controller — a CQRS command is a message any dispatcher can send. The guard holds
  whatever calls it, and the boundary keeps the two policies it already has.
- **Two operations answer the same question differently, and stay as they are.** Creating a session
  names a training, not a session, so it asks `ITrainingOwnerQuery` whether the caller owns that
  training (ADR 0116). The CQRS read projects the session's columns with the caller's trainer in
  its criteria, and loads no aggregate to hand to the guard.

## Consequences

- One comparison of the caller with the session's trainer, written once, for thirteen operations
  and two stacks. Planning an occurrence lost its two copies: it is a decision made "with the
  calendar" like the others.
- A new operation on a session finds the session through the guard, or the build fails:
  `NoUseCase_LoadsASessionPastTheOwnershipGuard` reads every method body of the backend, and only
  `OwnTrainingSessionChange` may call `ITrainingSessionRepository.GetByIdAsync`.
- The HTTP suites prove the answer for every address a session has, in one test that lists them.
  A new address is a line in that list.
- The two contexts answer an intruder differently, on purpose: `403` for a public training, `404`
  for a private session. Anybody comparing them now finds the reason written down.

## Alternatives considered

- **A `TrainingSessionOwnerPolicy` like the Catalog's.** Rejected:
  - it would answer `403`, and so confirm that a private session exists;
  - it would add one query per request, ahead of the use case's own load;
  - it would guard the HTTP door alone, so the CQRS path would still need the use case to compare.
- **Both, the policy at the boundary and the guard in the use case.** Rejected: it pays both costs
  and still answers `403`, to protect against a gap the guard and its rule already close.
- **Keep the comparison in each use case, as written.** Rejected: that is the arrangement that left
  planning with a copy per stack, and a new use case free to forget.

## Verification

- `NoUseCase_LoadsASessionPastTheOwnershipGuard` was made to fail by loading the session directly
  in the layered stack's `GetByIdAsync`. It names that method, the state machine notwithstanding.
- `SomebodyElsesSession_IsNotFound_WhateverIsAskedOfIt`, in the shared TestKit, sends an intruder
  to each of the session's twelve addresses on both hosts. Where an edit asks for a version, it
  sends the owner's own, so a `404` cannot be a stale-version refusal in disguise. It then reads
  the session unchanged.
- The use-case suites of both stacks keep proving somebody else's session not found for the
  operations they cover.
