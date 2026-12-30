# Acceptance criteria

Use a numbered Given/When/Then scenario for one observable outcome. Cover refusals, unchanged
state, boundaries, concurrency and reactions in other contexts when the rule requires them.
Use the same business expectations for both application styles.

## From an issue to chapter 13

A business issue can call its first numbered criterion AC-01. Give the relevant rule a
local BR-01 anchor and link each criterion to the rules it exercises. Retain the issue
number with any reference outside that issue. For a technical Feature, describe an observable
contributor outcome without inventing a business rule.

Example of a local criterion for an issue relying on Scheduling's ENR-01:

1. **AC-01** — **Given** a Session with three Occurrences and a Member eligible to enroll,
   **when** the Member enrolls successfully, **then** the Enrollment covers the entire Session.
   In the issue, link this criterion to the local rule that cites ENR-01.

For a lasting scenario, use the existing identifier or assign a permanent AC ID in the owning
context's chapter 13. Link the authoritative rule and identify the tests that demonstrate the
outcome. Keep existing scenarios on their functional page until migrated. Record any missing
evidence. The [traceability guide](traceability.md) explains the PR mapping.

## Checked evidence

In chapter 13, keep an exact `Tests` column for scenario evidence. Use the same
[checked citation format](business-rules.md#approval-and-delivery) as chapter 05.
The architecture suite checks cited test names in `Tests` columns and global ADR
numbers in chapters 05, 11, 12 and 13 and in the functional pages. Review the assertions separately to establish
which outcomes the tests exercise.
