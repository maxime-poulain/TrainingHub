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
| 08 | Historical reconciliation and closure | — | 0 | [Closed](https://github.com/maxime-poulain/TrainingHub/issues/621) |
| **Total** | | | **139** | |

## Final reconciliation

[Step 08](https://github.com/maxime-poulain/TrainingHub/issues/621) closed the migration.
The [original inventory](https://github.com/maxime-poulain/TrainingHub/blob/5478271b2e4e3ed7b529bcfa64e6fd617ceefde9/docs/functional/identity-and-access-rules.md)
and [chapter 05](05-business-rules.md) contain the same 139 IDs across 13 topics.
Each historical heading forwards to the relevant definitions. The three observed rules retain their status.

| Material | Count | Where to verify |
|---|---:|---|
| Authorization policies | 7 | [Policy matrix](business-rules/roles-and-authorization.md#policy-matrix) |
| Account notices | 6 | [Notice matrix](business-rules/account-notifications.md#notice-matrix) |
| Settled questions | 10 | [OPEN-26 through OPEN-35](../functional/identity-and-access-rules.md#open-questions) |
| Architecture summaries | 9 | [Chapter 12](12-technical-architecture.md) and [related contracts](11-integration-contracts.md) |
| Distinct ADRs cited in the original register | 64 | [Repository ADR index](../adr/README.md) |

These counts describe supporting material. They add no rules to the baseline.
[Acceptance scenario authoring](13-acceptance-criteria.md) remains separate work.
