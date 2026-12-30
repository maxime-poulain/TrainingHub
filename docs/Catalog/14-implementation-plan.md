# Catalog implementation plan

## Migration sequence

Start from the [directory of 114 entries](05-business-rules.md). Each group below
is a review unit. [Group 1](https://github.com/maxime-poulain/TrainingHub/issues/540)
now lives in [chapter 05](05-business-rules.md#training-content) and
[chapter 13](13-acceptance-criteria.md#sta-11-draft-appearance). [Group 2](https://github.com/maxime-poulain/TrainingHub/issues/542)
brings [portraits](05-business-rules.md#trainer-portraits), the remaining content
rules and [discovery](05-business-rules.md#public-catalog) into chapter 05.
[Group 3](https://github.com/maxime-poulain/TrainingHub/issues/544) covers
[Trainer profiles](05-business-rules.md#trainer-profiles), [permissions](05-business-rules.md#permissions),
[sanctions](05-business-rules.md#sanctions) and [administration lists](05-business-rules.md#administration-lists).
The original register remains authoritative for the 29 entries in group 4.

| Order | Scope | Existing IDs | Entries |
| --- | --- | --- | ---: |
| 1 | Publication and quota | TRG-02, TRG-14, TRG-15, all STA and QUO | 18 |
| 2 | Content, visibility and portraits | TRG-01, TRG-03 through TRG-13, all DSC and POR | 33 |
| 3 | Actors and administration | PRF, OWN, SAN and ADL | 34 |
| 4 | Transfers, contact, notices and integrations | XFR, CON, NTF and FCT | 29 |

## Checks for each group

1. Compare IDs, delivery statuses, sources and test citations before and after the move.
   Keep observed behavior separate from business approval. Flag discrepancies for review.
2. Keep one definition per entry. Preserve the [original ID](../conventions/artifact-identification.md)
   and the original section heading. At that location, replace each moved row with its
   ID and a direct link to the new definition. Leave unmigrated rows in place.
3. Link scenarios to rules, and technical choices to their historical decisions.
   Check the evidence in both application styles and run the architecture suite.
4. Follow the old section links and the updated directory from GitHub. Verify the
   solution folders and reconcile all 114 original IDs after the final group.
