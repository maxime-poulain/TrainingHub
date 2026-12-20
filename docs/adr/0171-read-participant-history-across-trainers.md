# 0171 — Read participant history across trainers

- **Status:** Accepted
- **Amends:** [0148](0148-let-a-trainer-evaluate-a-participant-during-a-session.md)
- **Date:** 2026-12-20

## Context

A trainer who finds a member by name needs to read assessments from other trainers.
Opening another trainer's session would expose its roster and private attendance sheet.
Erasure and retention also make a permanent copy of names and assessments unreliable.

## Decision

**Read participant history by account on the trainer surface of both hosts.**

- Require the Trainer and Member policies together. A suspended trainer keeps read
  access. An administrator cannot read history even with a trainer claim. Send both
  responses with `Cache-Control: no-store`.
- Require both names and match only accounts with an enrollment visible under RET-01.
  A cancellation or withdrawal does not disqualify the member. Distinguish namesakes
  by account ID without reading or sorting by email. Recheck eligibility on a direct link.
  An erased account and a member with no visible assessments both yield an empty page.
- Show the latest eligible revision per occurrence and enrollment. A correction to
  absent removes the assessment from the read. The seven-day window and cancellation
  determine whether the author can still change it. Apply RET-02 before paging.
  Order by occurrence start, newest first, then by occurrence and enrollment IDs
  to settle ties. The timestamp shown is when the author saved the revision.
- Resolve author names from Identity and titles from the Catalog on read. Expose no
  contact information, attendance marks, correction reasons or private observations.
- Keep the session ownership guard unchanged (ADR 0122). The query does not load a
  session aggregate. It cannot change admission or trigger a notification.

## Consequences

The search can find someone whose grades have all expired. The history is then empty.
Erasing the account also closes direct access. A missing author or title cannot be
reconstructed from an old copy. The contract allows a refusal with its motive and
explanation. Producing those entries depends on the refusal workflow (#244).

## Alternatives considered

Reusing administrative attendance search would omit enrolled members without marks
and disclose email addresses. Copying names into an assessment would keep stale
personal information after a rename or erasure.

## Verification

`ParticipantHistoryRules.ParticipantHistoryExposesOnlyTheAgreedFieldsToTrainers`
checks the controller base, policies and cache setting on each host and the public fields
of both responses.
Adding an email address or attendance mark to a response would fail that rule.
