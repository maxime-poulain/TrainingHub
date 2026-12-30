# Evaluations and retention — Scheduling scenarios

## Session history and individual deadlines

See also the [Session transitions](../business-rules/session-lifecycle-publication-and-freeze.md#session-transitions) that restrict discarding a Session.

[Visibility and cleanup](../business-rules/evaluations-and-retention.md#visibility-and-cleanup)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-RET-01 | **Given** a session that was published and then canceled, **when** anything later happens to it, **then** the data of the session and of its occurrences is not physically deleted; only a draft without enrollment history can be discarded. | Implemented | — | `TrainingSessionPlanningDomainServiceTests.Discard_APublishedOrACanceledSession_IsRefusedAndKeepsTheTrainerCommitted`, `SessionCancellationStorageTests.ATrainersCancellation_IsReadBackWhole` |
| AC-RET-02 | **Given** two enrollments for the same participant with different end times, **when** each reaches its own 24-month anniversary, **then** the nightly count increases once for each, regardless of occurrences and seat changes. A repeat at the same instant returns the same total and preserves both records. | Implemented | RET-05 | `EnrollmentRepositoryTests.RetentionReport_CountsEachEnrollmentOnceAndKeepsItsEvidence` |

## Discipline and warning expiry

[Discipline and warnings](../business-rules/evaluations-and-retention.md#discipline-and-warnings) · [Visibility and cleanup](../business-rules/evaluations-and-retention.md#visibility-and-cleanup)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| AC-RET-03 | **Given** an exclusion with a confidential explanation, **when** the member erases their account before the enrollment expires, **then** administration cannot reopen the case by ID and the trainer still sees the seat without the explanation or any other case details. At expiry the roster row also disappears. | Implemented | RET-01, RET-06 | `AttendanceTest.Exclusion_ClosesDisciplinaryAccessOnErasureOrExpiry`, `EnrollmentHandlerTests.DisciplineReads_StopAtAccountErasureOrEnrollmentExpiry` |
| AC-RET-04 | **Given** a warning that ended before the night, another still active and cleanup in report-only mode, **when** the nightly review runs, **then** the first is erased and the second stays. A member whose warnings have all ended leaves nothing behind. | Implemented | RET-07, ADR 0225 | `ParticipantRetentionWorkerTests.EndedWarnings_AreErased_EvenWhenCleanupOnlyReports` |

[All Scheduling scenarios](../13-acceptance-criteria.md) · [Status and evidence](../../functional/README.md#how-to-read-a-rule)
