# 0177 — Generate the planning preview in Scheduling

- **Status:** Accepted
- **Date:** 2026-12-20
- **Amends:** [0175](0175-plan-repeated-occurrences-in-one-operation.md)

## Context

Planning needs to show which dates can be confirmed. A trainer asking for three
Thursdays in November may hit Armistice Day on the second Thursday and an existing
commitment on the third. The holiday should disappear from the count. The occupied
date should stay visible for correction.

[ADR 0175](0175-plan-repeated-occurrences-in-one-operation.md) put date generation
in Planning. That would give Blazor a second Belgian holiday calendar or make it
compile a file from the Scheduling domain. The client also lacks the commitments
in the trainer's other sessions.

## Decision

**Both hosts use the same Scheduling preview.** Planning sends the first date, local
times, pattern and count in a GET scoped to the trainer's session. Scheduling applies
the Brussels clock and the statutory holiday calendar. For each eligible date it
returns the date and whether the trainer is occupied. No details of another session
cross the boundary. The preview reserves nothing.

The application bounds preview and confirmation to 1,000 occurrences per request.
This limits the work of generating and checking a user-supplied selection. A weekly
pattern starting on a Sunday is refused immediately.

Confirmation still submits explicit schedules in one POST. Scheduling checks them
again in the transaction described by ADR 0175. Domain errors for specific items
carry the zero-based position in the submitted selection, even after an earlier
item failed. A stale preview cannot authorize a booking.

## Consequences

The trainer needs a network round trip to preview a selection. The same rules apply
in classic DDD and CQRS. Blazor can keep a corrected selection across a refusal.

## Alternatives considered

Generating dates in the browser would avoid one request when the connection is
slow. It would still take a request to check availability. Sending all commitments
to the browser would expose details the trainer does not need in this form.

## Verification

`OccurrencePreviewRules.BothHosts_UseTheSharedPreview` checks the compiled calls.
Replacing the CQRS handler's preview with an empty response removes one of the
required callers. The bUnit tests exercise preview, cancellation and correction
with the generated client. The shared HTTP scenarios check the save on both hosts.
