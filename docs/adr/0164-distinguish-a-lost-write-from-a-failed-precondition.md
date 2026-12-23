# 0164 — Distinguish a lost write from a failed precondition

- **Status:** Accepted — amended by [0209](0209-save-a-withdrawal-once-more-past-the-invitation-to-confirm.md): a withdrawal that lost its save only to the invitation to confirm is saved once more; every other action is still never retried
- **Amends:** [0004](0004-publish-every-error-as-rfc-7807-problem-details.md)
- **Date:** 2026-12-19

## Context

Two trainers' requests can read the same version of a training. An edit names that
version with `If-Match`. Publishing, transferring or deleting the training names no
version. A competing commit in either case can make the database reject the save.
The unit of work translates the rejection into `ConcurrencyConflictException`.

An edit already translated that exception into a failed result. A photo change did
likewise and answered 409 (ADR 0021). For most other actions the exception reached
the last handler and the caller saw an unexpected server error.

## Decision

**A lost write answers 409 Conflict unless the action checked a version precondition.
A failed version precondition answers 412 Precondition Failed.**

- An edit still requires `If-Match` (428 when missing). The edit handles the version it
  read and a conflict at save time through the same failed result.
- Both hosts register `ConcurrencyConflictHandler` before the last exception handler.
  A storage conflict that reaches this boundary answers 409. An unsolicited header on
  an unconditional action does not change its contract.
- Both answers carry `ConcurrencyConflict` under `domainErrors` on a problem document.
  Neither reveals the exception message or its cause.

## Consequences

Clients can refresh before deciding whether to repeat a write. No action is retried
automatically. The shared handler has no knowledge of the resource or which competing
change won, so its message is generic. The unit of work and background workers retain
their own handling of failed commits.

## Alternatives considered

**Catch every save separately.** This repeats a protocol decision in both application
styles. Keep a local translation when the caller can give a more specific answer,
as it can on a conditional edit.

**Use the presence of a request header.** An action that never compared a version
cannot report that the version failed its check.

## Verification

`CatalogWrites_DeclareTheConflictForTheirPrecondition` checks both stacks. Removing the
409 declaration on the CQRS deletion exposed the missing contract. The shared API
tests exercise the exception pipeline with a competing save and an unrelated failure.
