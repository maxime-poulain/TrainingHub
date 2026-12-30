# Identity & Access migration plan

[Preparation](https://github.com/maxime-poulain/TrainingHub/issues/598) established a baseline of 139 rules across 13 sections.
The [register](../functional/identity-and-access-rules.md) marks 136 as implemented and three as observed
(`ACC-04`, `ACC-05` and `NTC-06`). The [rule index](05-business-rules.md) tracks the current location of each ID.
Step numbers indicate review order.

| Step | Scope | Groups | Rules | Status |
|---|---|---|---:|---|
| 01 | Guide, inventory and solution folders | — | 0 | [Prepared](https://github.com/maxime-poulain/TrainingHub/issues/598) |
| 02 | Registration and email verification | ACC (16), VER (13) | 29 | Pending |
| 03 | Authentication and browser sessions | AUTH (11), BFF (14) | 25 | Pending |
| 04 | Passwords and abuse prevention | PWD (13), ABU (7) | 20 | Pending |
| 05 | Trainer registration, authorization and suspension | TRN (9), POL (12), SUS (7) | 28 | Pending |
| 06 | Administration and account erasure | ADM (9), ERA (11) | 20 | Pending |
| 07 | Languages and account notices | LNG (10), NTC (7) | 17 | Pending |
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
