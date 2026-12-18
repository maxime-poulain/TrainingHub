# 0152 — Answer a write to somebody else's training as not found

- **Status:** Accepted
- **Amends:** [0122](0122-decide-whose-session-it-is-in-the-use-case-and-answer-somebody-elses-as-not-found.md)
- **Date:** 2026-12-18

## Context

`TrainingOwnerPolicy` guards five writes to `/Training/{trainingId}`. When the caller does not own
the training, its handler fails the requirement, and the framework answers `403`. A read of the same
address answers `404`, because the layered and the CQRS reads look for the caller's own training.

ADR 0122 kept the `403` on purpose: *"`403` for a public training, `404` for a private session"*,
because *"the catalog is public: a training's identifier is on every page that shows it"*. That is
true of a published training only. An unpublished training is read by nobody but its owner, and a
withheld one by its owner and the administration. For those, the `403` tells a stranger that the
identifier names a training somebody has, which the `404` of the read was careful not to say. The
functional rules recorded it as **OPEN-44**.

## Decision

**A write to somebody else's training is answered as not found, as a read of it already is.**

- **`IOwnershipRequirement`, in `Shared.Api`, marks a requirement that the caller own what the
  route names.** `TrainingOwnerRequirement` carries it.
- **`OwnershipConcealingResultHandler` answers a refusal on such a requirement alone as `404`**, in
  Problem Details like every other failure. It is the host's one
  `IAuthorizationMiddlewareResultHandler`, registered by `AddApiAuthorization`, and hands every
  other outcome to the framework's own handler.
- **Only ownership is concealed.** A caller who is not signed in still meets a `401`. A suspended
  trainer still meets the `403` of `ActiveTrainerPolicy` (ADR 0053), even at a training of their
  own, because that refusal speaks about the caller and not about the training. When both
  requirements fail, the `403` wins: it reveals nothing about the training either.
- **The check stays at the boundary.** ADR 0122 moved a session's ownership into the use case,
  because a session has no policy and thirteen operations needed one guard. A training has had its
  policy since the first write, and the decision here is about the answer, not about where the
  question is asked.

## Consequences

- **Both contexts answer an intruder alike**, with `404`, whatever the state of what they reach.
  ADR 0122's consequence that the two contexts answer differently is withdrawn.
- **Nothing about a training is learned from a write.** A write and a read of the same address give
  the same answer to anybody who is not its owner.
- **A client that told "not yours" from "gone" by the status can no longer.** No client of this
  repository did; the front end offers no write on somebody else's training.
- **The `403` the actions declare stays**, for the suspended trainer.

## Alternatives considered

**`403`, as ADR 0122 kept it.** The truthful answer for a published training, whose identifier is
public anyway. Rejected: the same address answers for unpublished and withheld trainings, whose
existence is not public, and a policy cannot tell the two apart without reading the training it is
deciding about.

**Move the ownership check into each use case, as ADR 0122 did for sessions.** One guard that
answers `ErrorCodes.NotFound`, and no policy. Rejected: the policy already decides ownership once
for five writes in two stacks, and moving it would touch ten use cases to change one status code.

**A `404` from the requirement's handler itself.** The handler writes the response and succeeds.
Rejected: an authorization handler that writes a response and lets the request through is a handler
whose refusal depends on nothing after it running; the result handler is the framework's place for
the answer.

## Verification

`EveryRequirementOfOwnership_IsAnsweredAsNotFound` finds every authorization handler of the API
libraries that asks an owner query, and fails when the requirement it decides does not carry
`IOwnershipRequirement`, or when `AddApiAuthorization` registers another result handler. It was made
to fail by declaring `TrainingOwnerRequirement` as a bare `IAuthorizationRequirement`. The TestKit's
`TrainingLifecycleTest` proves the `404` of an edit, a deletion and an unpublication of somebody
else's training against both hosts, and `SuspendedTrainerTest` that the suspended trainer's `403`
stands.
