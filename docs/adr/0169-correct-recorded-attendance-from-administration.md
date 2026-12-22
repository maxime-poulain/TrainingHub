# 0169 — Correct recorded attendance from administration

- **Status:** Accepted — amended by [0170](0170-expire-participant-data-by-purpose.md) for participant retention; amended by [0198](0198-let-an-accepted-review-supply-the-mark-nobody-recorded.md): an accepted review supplies a missing mark once the trainer's window has closed
- **Amends:** [0146](0146-let-only-the-trainer-take-the-attendance-sheet.md), [0168](0168-keep-attendance-corrections-for-each-occurrence.md)
- **Date:** 2026-12-20

## Context

A participant reports an incorrect absence after the trainer's seven days have elapsed.
The trainer may even have left. The administrator knows the participant's name and needs to
identify the right occurrence while preserving the privacy of everyone else on the sheet.

## Decision

Accept the administrative part of ADR 0146. Search for both first and last name, trimmed
and matched by equality under the database collation. Only people with recorded marks
appear. Email distinguishes namesakes. The second page lists one person's recorded marks
with training titles and occurrence times. Reads project the training identifier from the
session for the title. Neither read materializes a session aggregate or returns a roster.

The administrator confirms a different recorded mark and supplies a confidential reason
of 1 to 500 characters after trimming. The write takes the occurrence and enrollment IDs,
loads only the existing attendance sheet and compares the reviewed mark with the current
one. A mismatch or a concurrent save returns 409 and requires another review.

Allow correction from the scheduled start with no upper time limit, including after
completion or presumption. Refuse interrupted days and days declared not given. Only
the trainer can take the first mark. After an administrative correction, further changes
to that entry's mark require another administrative correction. The trainer's original
window still governs private observations.

## Consequences

The sheet keeps both values, the authenticated author, server time, whether the correction
was administrative and the reason. Older corrections belong to the trainer. The API maps
the correction type to the author role the trainer sees. The reason and account ID stay private. The outcome and stored evaluations
are unchanged. Calculations use the current mark, so an absence excludes the score.
There is no notification or new integration event.

The paged reads inspect entries in candidate sheets because persistence converts the
whole entry list to JSON. Computing an exact total can require reading many sheets.

## Alternatives considered

Searching by occurrence and enrollment IDs requires internal identifiers. A session
browser would reveal unrelated participants. Applying the trainer deadline would leave
mistakes discovered later without recourse.

## Verification

`AttendanceRules.AdministrativeCorrectionsNeedOnlyTheExistingSheet` checks the single
write path, its repository and the deadline. Adding a session repository to that workflow
breaks the rule. `AttendanceTest.AdministratorCorrectsOnlyRecordedMarksWithAPrivateReason`
checks both HTTP hosts. `AttendanceAdministrationTests.ConflictDiscardsTheEditorAndReloads`
checks that a stale mark requires renewed confirmation.
