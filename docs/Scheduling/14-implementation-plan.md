# Scheduling migration plan

[Preparation](https://github.com/maxime-poulain/TrainingHub/issues/550) establishes the baseline.
The sequence numbers below are review order, independent of GitHub numbers.
All 785 rules and scenarios have moved. [Step 23](#close-the-migration) reconciled the historical references and closed the migration.
Find exact IDs in the [rule index](05-business-rules.md) and [scenario index](13-acceptance-criteria.md).

| Step | Capability | Rules | Scenarios | Total | Status |
| --- | --- | ---: | ---: | ---: | --- |
| 01 | Guide and citation checks | 0 | 0 | 0 | Prepared |
| 02 | Actors, roles and access | [15](business-rules/actors-roles-and-access.md) | [3](acceptance-criteria/actors-roles-and-access.md) | 18 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/552) |
| 03 | Occurrences and recurrence | [19](business-rules/occurrences-and-recurrence.md) | [11](acceptance-criteria/occurrences-and-recurrence.md) | 30 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/554) |
| 04 | Availability, travel and calendars | [22](business-rules/availability-travel-and-calendars.md) | [14](acceptance-criteria/availability-travel-and-calendars.md) | 36 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/556) |
| 05 | Delivery, capacity, rooms and closures | [29](business-rules/delivery-capacity-rooms-and-closures.md) | [22](acceptance-criteria/delivery-capacity-rooms-and-closures.md) | 51 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/558) |
| 06 | Session lifecycle, publication and freeze | [38](business-rules/session-lifecycle-publication-and-freeze.md) | [14](acceptance-criteria/session-lifecycle-publication-and-freeze.md) | 52 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/560) |
| 07 | Cancellation and shared notifications | [25](business-rules/cancellation-and-shared-notifications.md) | [17](acceptance-criteria/cancellation-and-shared-notifications.md) | 42 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/562) |
| 08 | Withdrawals triggered by Catalog | [18](business-rules/withdrawals-triggered-by-catalog.md) | [8](acceptance-criteria/withdrawals-triggered-by-catalog.md) | 26 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/564) |
| 09 | Trainer replacement and continuity | [11](business-rules/trainer-replacement-and-continuity.md) | [13](acceptance-criteria/trainer-replacement-and-continuity.md) | 24 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/566) |
| 10 | Enrollment, withdrawal and history | [35](business-rules/enrollment-withdrawal-and-history.md) | [26](acceptance-criteria/enrollment-withdrawal-and-history.md) | 61 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/568) |
| 11 | Seats, prerequisites and accommodations | [23](business-rules/seats-prerequisites-and-accommodations.md) | [21](acceptance-criteria/seats-prerequisites-and-accommodations.md) | 44 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/569) |
| 12 | Waiting lists, invitations and transfers | [18](business-rules/waiting-lists-invitations-and-transfers.md) | [16](acceptance-criteria/waiting-lists-invitations-and-transfers.md) | 34 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/570) |
| 13 | Minimum enrollment and confirmation | [13](business-rules/minimum-enrollment-and-confirmation.md) | [12](acceptance-criteria/minimum-enrollment-and-confirmation.md) | 25 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/574) |
| 14 | Pricing, refunds and departure | [30](business-rules/pricing-refunds-and-departure.md) | [20](acceptance-criteria/pricing-refunds-and-departure.md) | 50 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/575) |
| 15 | Rescheduling and pending dates | [30](business-rules/rescheduling-and-pending-dates.md) | [22](acceptance-criteria/rescheduling-and-pending-dates.md) | 52 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/576) |
| 16 | Refusals, discipline and exclusions | [12](business-rules/refusals-discipline-and-exclusions.md) | [12](acceptance-criteria/refusals-discipline-and-exclusions.md) | 24 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/577) |
| 17 | Reminders and reconfirmation | [8](business-rules/reminders-and-reconfirmation.md) | [8](acceptance-criteria/reminders-and-reconfirmation.md) | 16 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/578) |
| 18 | Attendance and completion | [39](business-rules/attendance-and-completion.md) | [17](acceptance-criteria/attendance-and-completion.md) | 56 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/584) |
| 19 | Pauses and make-up sessions | [30](business-rules/pauses-and-make-up-sessions.md) | [18](acceptance-criteria/pauses-and-make-up-sessions.md) | 48 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/586) |
| 20 | Evaluations and retention | [12](business-rules/evaluations-and-retention.md) | [4](acceptance-criteria/evaluations-and-retention.md) | 16 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/588) |
| 21 | Surveys and responses | [16](business-rules/surveys-and-responses.md) | [19](acceptance-criteria/surveys-and-responses.md) | 35 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/589) |
| 22 | Public reviews and moderation | [14](business-rules/public-reviews-and-moderation.md) | [31](acceptance-criteria/public-reviews-and-moderation.md) | 45 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/590) |
| 23 | Reconcile references and close migration | 0 | 0 | 0 | [Closed](https://github.com/maxime-poulain/TrainingHub/issues/596) |
| **Total** | | **457** | **328** | **785** | |

## Review each group

Follow the counts in each row to the topic pages. The [original register](../functional/scheduling-rules.md)
keeps the original headings for incoming links. Each ID points to a single definition,
including withdrawn entries, which remain struck through. The indexes retain the same IDs.

## Close the migration

The [final reconciliation](https://github.com/maxime-poulain/TrainingHub/issues/596)
matched 457 rules and 328 scenarios to their original entries. The following material
is counted separately.

| Historical material | Entries | Where to look |
|---|---:|---|
| Architecture | 35 | [Chapter 12](12-technical-architecture.md) holds ARC-01 through ARC-35. The [old section](../functional/scheduling-rules.md#architectural-context) links to each group. |
| Open questions | 15 | [Current behavior and affected rules](../functional/scheduling-rules.md#open-questions) |
| Settled questions | 33 | [Answers under the original IDs](../functional/scheduling-rules.md#settled-questions) |
| Reversed decisions | 25 | [Earlier wording, replacement and record](../functional/scheduling-rules.md#decisions-reversed-since-the-first-register) |

[Chapter 11](11-integration-contracts.md) connects contracts to their implementation
decisions. The architecture suite checks the event count in
[ARC-12](12-technical-architecture.md#domain-events-and-the-outbox) against the code.
The [participant retention policy](../functional/participant-retention.md) remains the reference for deadlines.
