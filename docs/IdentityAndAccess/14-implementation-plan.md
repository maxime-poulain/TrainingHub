# Identity & Access migration plan

[Preparation](https://github.com/maxime-poulain/TrainingHub/issues/598) established a baseline of 139 rules across 13 sections.
The [original register](../functional/identity-and-access-rules.md) marked 136 as implemented and three as observed
(`ACC-04`, `ACC-05` and `NTC-06`). The [rule index](05-business-rules.md) tracks the current location of each ID.
Steps 02 through 06 each have two reviews, A followed by B. The letters preserve the original step numbers.

| Step | Scope | Groups | Rules | Status |
|---|---|---|---:|---|
| 01 | Guide, inventory and solution folders | — | 0 | [Prepared](https://github.com/maxime-poulain/TrainingHub/issues/598) |
| 02A | Registration and account details | ACC (16) | 16 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/600) |
| 02B | Email verification | VER (13) | 13 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/601) |
| 03A | Sign-in and tokens | AUTH (11) | 11 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/602) |
| 03B | Browser sessions | BFF (14) | 14 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/603) |
| 04A | Password recovery and changes | PWD (13) | 13 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/604) |
| 04B | Abuse prevention | ABU (7) | 7 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/605) |
| 05A | Trainer registration | TRN (9) | 9 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/606) |
| 05B | Authorization and suspension | POL (12), SUS (7) | 19 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/607) |
| 06A | Administration | ADM (9) | 9 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/608) |
| 06B | Account erasure | ERA (11) | 11 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/609) |
| 07 | Languages and account notices | LNG (10), NTC (7) | 17 | [Migrated](https://github.com/maxime-poulain/TrainingHub/issues/620) |
| 08 | Historical reconciliation and closure | — | 0 | Pending |
| **Total** | | | **139** | |

## Move one group

1. Follow the [topic conventions](../conventions/documentation-structure.md#topic-pages). Preserve the ID, wording, status, sources and test citations of each rule.
2. Keep the seven-policy table with POL and the six-notice table with NTC. Preserve incoming anchors and replace moved definitions with links to their owning sections.
3. Update chapter 05, this plan and the solution together. Link the corresponding Feature. Reconcile moved and pending entries against the baseline and run the architecture checks.

## Close the migration

Reconcile the 139 definitions and the 64 distinct ADR references in the original register.
Retain the [ten settled questions](../functional/identity-and-access-rules.md#open-questions) under their historical IDs.
Move the nine architecture summaries into [chapter 12](12-technical-architecture.md) and link relevant
[contracts](11-integration-contracts.md). Verify incoming links from other contexts.
Leave [scenario authoring](13-acceptance-criteria.md) for separate work.
