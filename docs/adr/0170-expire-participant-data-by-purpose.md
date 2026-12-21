# 0170 — Expire participant data by purpose

- **Status:** Accepted — amended by [0184](0184-unlink-a-participant-31-days-after-the-operational-window.md): the financial retention decision is taken, and the participant is unlinked 31 days after the 24 months
- **Amends:** [0167](0167-evaluate-each-attendee-per-occurrence.md), [0169](0169-correct-recorded-attendance-from-administration.md)
- **Date:** 2026-12-20

## Context

An administrator can still need to correct a mark after a grade has expired. Holding
evidence for a dispute also outlasts the trainer's need to read it. Account erasure
alone leaves linkable enrollment identifiers and free text in Scheduling.

## Decision

Apply [RET-01 through RET-04](../functional/scheduling-rules.md#participant-retention)
on both hosts. Measure calendar months in UTC from the occurrence end or interruption.
Exclude grades and private notes at 12 months. Recompute the mean from surviving grades
without an archive. Close attendance reads and corrections at 24 months. Filter enrollment
pages before counting at 24 months from the end of the enrollment.

Review sheets nightly. Report counts by default. When enabled, clean expired sheet details
and reminders in batches, skipping held sessions. Keep the agreed price and enrollment
identity while the financial retention decision remains open.

## Consequences

A hold preserves evidence without extending access. A correction cannot revive an expired
grade. A persistent account identifier still permits linkage. Operators must review
[deployment and legal considerations](../functional/participant-retention.md#approval-and-legal-review)
before enabling removal.

## Alternatives considered

Relying on a nightly deletion alone leaves a gap after expiry. Retaining an anonymous
mean keeps expired grades in subsequent calculations. Deleting enrollment rows breaks
the financial evidence required by FIN-05.

## Verification

`AttendanceRules.RetentionSeparatesGradesFromCorrections` checks both cutoffs.
Extending administrative corrections to the anniversary would fail its final assertion.
`AttendanceSheetRepositoryTests.Retention_RespectsHoldsAndRemovesPrivateDataInStages`
covers preview, holds and physical cleanup.
