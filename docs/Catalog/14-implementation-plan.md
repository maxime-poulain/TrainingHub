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
[Group 4](https://github.com/maxime-poulain/TrainingHub/issues/548) completes the migration with
[transfers](05-business-rules.md#transfers), [contact](05-business-rules.md#visitor-contact),
[notices](05-business-rules.md#notices) and [integration contracts](11-integration-contracts.md).

| Order | Scope | Existing IDs | Entries |
| --- | --- | --- | ---: |
| 1 | Publication and quota | TRG-02, TRG-14, TRG-15, all STA and QUO | 18 |
| 2 | Content, visibility and portraits | TRG-01, TRG-03 through TRG-13, all DSC and POR | 33 |
| 3 | Actors and administration | PRF, OWN, SAN and ADL | 34 |
| 4 | Transfers, contact, notices and integrations | XFR, CON, NTF and FCT | 29 |

## Final reconciliation

The [original register](../functional/catalog-rules.md#rules) keeps its section headings
and links all 114 IDs to their current entries. Chapter 05 holds 109 entries, chapters
11 and 12 hold two each, and chapter 13 holds STA-11. Update the linked entry and
its evidence when behavior changes.

The original evidence gaps remain visible. PRF-04, PRF-07, TRG-01 and NTF-07 have
no recorded decision source. SAN-10, XFR-07 and XFR-10 have no cited test.
[XFR-07](05-business-rules.md#xfr-07-observed-draft-transfer-behavior) remains
Observed. Revisit draft capacity separately before changing that behavior.
