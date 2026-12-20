# 0175 — Plan repeated occurrences in one operation

- **Status:** Accepted — amended by [0177](0177-generate-the-planning-preview-in-scheduling.md) for server-side date generation
- **Date:** 2026-12-20

## Context

A trainer wants three Thursday classes from 21:00 until midnight. Today Planning
submits one occurrence per request. A member can take the first seat in a published
session between requests, freezing its schedule after only the first Thursday.
An occupied slot on the third Thursday can leave the first two reserved.

The trainer specifies a total count, including the first occurrence, and chooses either
consecutive days or weekly repetition. Each occurrence keeps its own identity.
[The scheduling rules](../functional/scheduling-rules.md#planning-repeated-occurrences)
require an editable preview, one all-or-nothing save and a latest end time of
midnight. A Sunday or a Belgian statutory holiday never consumes the count.

## Decision

**We propose that Planning preview explicit occurrences and that Scheduling
accept or refuse the entire selection in one transaction.**

- **Keep the dates explicit.** Generate local dates in Planning. Preserve the Brussels
  start and end times. Skip forbidden dates while preserving the weekday for weekly
  repetition. A weekly series anchored on Sunday has no eligible date. Report that
  immediately. Let the trainer correct conflicting dates before confirmation.
  Previewing reserves no time. A saved occurrence can subsequently change independently.
- **Resolve each date on the server.** Check the start date against the same Belgian
  holiday calendar used for preview, including for a single occurrence or a move.
  Resolve both local times on their respective dates
  through the shared Brussels clock rules. For a start after 00:00 and an end at 00:00,
  resolve the end on the following local date. Refuse equal times, any other end earlier
  than the start, an unrepresentable next date and ambiguous or nonexistent local times.
- **Validate before changing either aggregate.** The planning domain service checks
  the session and trainer calendar, including conflicts between candidates. Report
  each independent refusal with its date or index and a stable error code. Apply the
  changes only when the whole selection is valid, in keeping with
  [ADR 0117](0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md).
- **Keep both hosts consistent.** The classic Application Service and CQRS command
  use one instant, the same domain operation and one unit of work. Protect both
  versions against concurrent enrollment or calendar changes. Keep the existing
  single-occurrence endpoint. A successful batch updates the session and the caller
  rereads it. A conflict preserves the trainer’s input for review.

## Consequences

The proposal adds a batch operation and leaves stored schedules explicit. It introduces
no persistent series, new aggregate or series-wide edit. A schedule conflict discovered
after preview requires the trainer to review the selection again. Bound the search for eligible
dates to the representable calendar and report an unfulfillable count.

## Alternatives considered

**Submit one request per occurrence.** This reuses the current endpoint but allows
partial writes and races with the first enrollment.

**Keep a recurring series in the domain.** This would support linked edits. The trainer
needs individual schedules, attendance sheets and reschedules, so a series would add
rules about exceptions and identity without a corresponding business requirement.

## Verification

Before acceptance, test both hosts with a conflict on the last date. Verify that neither
aggregate, its events nor its stored version changed. Exercise concurrent single and
batch writes on SQL Server, including the first calendar reservation. Test daily and
weekly counts, both Brussels clock changes and the midnight boundary. Verify with bUnit
that preview and cancellation send no writes and that refusals preserve the selection.
