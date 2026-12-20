# 0167 — Evaluate each attendee per occurrence

- **Status:** Accepted — amended by [0170](0170-expire-participant-data-by-purpose.md) for participant retention — amended by [0179](0179-confirm-temporary-teaching-per-occurrence.md) for temporary teaching assignments
- **Amends:** [0148](0148-let-a-trainer-evaluate-a-participant-during-a-session.md), [0145](0145-prove-a-day-by-the-attendance-sheet-its-trainer-closes.md)
- **Date:** 2026-12-20

## Context

A participant may do well on Monday and need help on Friday. A single assessment
after the session loses that distinction. The trainer needs seven days after
each occurrence, even if the attendance worker completes the session earlier.
This resolves OPEN-24 for #245.

## Decision

The session trainer assesses each present or late attendee on the corresponding
attendance sheet. The sheet identifies the trainer and occurrence. An immutable
revision identifies the enrollment and records the instant, grade, explanation
and conduct motives. The latest revision for that enrollment is current.
Repeating an identical submission creates no revision.

The window opens at the scheduled start and closes exactly seven days after the
scheduled end. Rescheduling moves the window with the sheet. Cancellation stops
writes immediately. Completion leaves the window intact. Nobody can amend a
final evaluation. The trainer owes a grade for every eligible attendee. Missing
grades stay missing after the deadline and never delay completion.

A grade is a whole number from 0 through 10. Below 6, explain it. Below 3, it
is negative. A conduct motive also makes an entry negative, independently of
the grade. Other requires a comment. A score of zero counts. Missing scores
and ineligible entries contribute neither a grade nor a denominator. The mean
is computed per enrollment and rounded to two decimals, with ties away from
zero. It carries no certificate or financial effect.

## Consequences

The sheet version protects attendance and grading in the same save. Two
concurrent edits of different rows on the same sheet can conflict. Each
write replaces one JSON document. The migration starts existing sheets with
an empty list. No worker, event or additional repository is needed.

The owning trainer's register reads the latest revision and current eligibility.
If a mark changes to absent or a day becomes interrupted or not given, stored
revisions remain but drop out of the register and average. Attendance reads
carry no assessments. Member and administrator surfaces have no evaluation
access. Cross-trainer history and alerts are separate work (#246 and #247).

## Alternatives considered

A separate aggregate would require coordinating grade writes with changes to
the attendance mark. Keeping grades on the enrollment would require reconciling
each occurrence's schedule and presence there. A stored average would require
updates on corrections to either a grade or attendance.

## Verification

`AttendanceRules.EvaluationUsesTheOccurrenceClockAndDistinctThresholds`
checks completion one tick before the deadline and at the deadline, then
distinguishes the grade and comment thresholds. The shared HTTP scenario
exercises writing and amending through both stacks. Execution is left to CI.
