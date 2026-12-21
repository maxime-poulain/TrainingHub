# 0184 — Unlink a participant 31 days after the operational window

- **Status:** Accepted
- **Amends:** [0127](0127-enroll-a-member-through-an-aggregate-of-its-own.md), [0170](0170-expire-participant-data-by-purpose.md)
- **Date:** 2026-12-21

## Context

ADR 0127 says an enrollment's participant never changes. ADR 0170 hides an enrollment 24 calendar
months after it ends (RET-01) and keeps "the agreed price and enrollment identity while the
financial retention decision remains open". That decision was OPEN-15.

The nightly review now unlinks expired enrollments. `Enrollment.UnlinkExpiredParticipant` replaces
the participant with the enrollment's own key, `UserId.Create(Id.Value)`. It clears the refusal
motive, the exclusion motive, its document and its author, the reprimands and the corrected
exclusions. It keeps the status, the instants, the seat, the seat changes and the agreed price.
`ParticipantRetentionBatch.UnlinkExpiredAsync` runs it only when `ReportOnly` is off and outside
held sessions. It ran at the same instant RET-01 hides the enrollment, through
`ParticipantRetention.EnrollmentExpired` and `EnrollmentVisibility.ExpiredEnrollments`.

The project owner settled OPEN-15 with a grace. Unlinking follows 31 days after the 24-month window,
and the window itself does not move. A session that ended on March 1, 2027 stays readable until
March 1, 2029. Its enrollments are unlinked on April 1, 2029. The seat, the agreed price and the
refund amounts stay.

## Decision

**Unlink an enrollment from its participant 31 days after its 24-month operational window closes, and keep hiding it at 24 months.**

- **The domain owns the deadline.** `ParticipantRetention.UnlinkingDue` adds
  `UnlinkingGraceDays` (31) to the end of the window, in UTC. The window is the enrollment's end
  plus `EnrollmentMonths`, added with .NET's `AddMonths`. An end on February 28 or 29 of a leap
  year therefore closes its window on February 28. It is unlinked on March 31.
  `Enrollment.UnlinkExpiredParticipant` changes nothing before that instant, nor when the end is
  unknown.
- **The query that selects rows agrees with it.** `EnrollmentVisibility.UnlinkingDueEnrollments`
  is RET-01's expiry query taken at the instant 31 days earlier. It reuses its leap-day handling
  rather than a second copy of it.
- **Visibility does not move.** `VisibleEnrollments`, every read built on it and the
  `RetainedEnrollments` count keep the 24-month cutoff. During the 31 days, an enrollment is hidden
  and still linked.
- **The nightly count says how many are due.** Beside the retained and undated totals, two
  totals count the enrollments past the grace that still name their participant, in both modes,
  before the pass unlinks any. `{UnlinkingDueEnrollments}` counts those outside held sessions:
  what cleanup unlinks in that pass, or would unlink in report-only. `{HeldUnlinkingDueEnrollments}`
  counts those a hold keeps linked. An enrollment already unlinked is in neither, so the night
  after a cleanup reports none due.
- **Everything else is the merged unlinking.** It keeps the same replacement key, the same cleared
  details, the same holds, the same report-only gate and the same row retry.

## Consequences

- **OPEN-15 is settled.** RET-04 states the deadline. The questions that remain move to OPEN-50:
  safeguards for copies outside Scheduling, what participants may access or contest, the legal
  basis for sharing assessments across trainers, and whether a DPIA is required.
- **ENR-15 has one exception.** The participant changes once, when it is unlinked.
- **A hidden enrollment keeps its link for 31 days.** No read shows it during that time. A hold
  placed in that time still stops the unlinking.
- **Turning cleanup on late changes nothing.** The first pass with `ReportOnly` off unlinks every
  enrollment already past its deadline. Each deadline is measured from its own end, never from
  the deployment.
- **No column is added.** An unlinked enrollment is recognized by its participant key equal to its
  own key, as the merged code does.

## Alternatives considered

**Unlink as the window closes, as the merged code did.** This needs one deadline and one query.
Rejected: the owner chose a grace after the window. Unlinking cannot be undone. With a single
instant, the enrollment would leave the lists and lose its participant together.

**Move the whole window to 24 months and 31 days.** This also needs one deadline. Rejected: RET-01
hides the enrollment at 24 months, and the owner kept that deadline.

**A calendar month instead of 31 days.** This would follow the rest of the retention rules, which
count calendar months. Rejected: the owner said 31 days. A month after February 28 is March 28,
only 28 days later, so the grace would shrink with the month.

**Anonymize with a fresh random identifier and an `AnonymizedAt` column.** This tells an unlinked
enrollment apart without a convention. Rejected: the enrollment's own key is already unique and
names no account. Comparing the two keys is enough to skip a row already unlinked. A column and a
migration would add nothing the deadline needs.

## Verification

`ParticipantRetentionRules.UnlinkingWaits31DaysAfterTheWindowCloses` checks both deadlines a tick
before and at their instants, for an ordinary end and a leap-day end. It checks
`ParticipantRetention` and `Enrollment.UnlinkExpiredParticipant` at the same instants. It was made
to fail by restoring `ParticipantRetention.EnrollmentExpired` as the test in
`UnlinkExpiredParticipant`. `EnrollmentUnlinkingTests` and `ParticipantRetentionWorkerTests` prove
the boundaries, holds and report-only in the domain and in the worker.
`EnrollmentRepositoryTests.UnlinkingDue_Waits31DaysAfterTheLeapDayAnniversary` proves the query on
SQLite. `SchedulingPersistenceTests.UnlinkingDue_UsesTheLastOccurrenceAndWaits31DaysAfterTheWindow`
proves it on SQL Server.
