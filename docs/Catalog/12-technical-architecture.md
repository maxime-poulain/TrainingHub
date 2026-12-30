# Catalog technical architecture

## Quota lock

Classic DDD and DDD with CQRS serialize competing writes for the receiving Trainer.
The transaction takes the Trainer’s quota lock before counting and holds it through
commit. A competing writer for that Trainer waits and counts again after the first
transaction finishes. The two requests can arrive at different hosts.

Creating a draft and edits that do not publish neither acquire nor wait for this
lock. [ADR 0163](../adr/0163-serialize-catalog-growth-per-trainer.md) explains
the SQL Server choice. [ADR 0226](../adr/0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md)
amends the creation and edit paths. See [QUO-03](05-business-rules.md#quo-03-capacity-checks)
for the operations involved and the [invariant](08-aggregates-and-invariants.md#one-place-left)
for the outcome under contention.

## Shared editing

Both application styles use `TrainingEdition` to coordinate [STA-09](05-business-rules.md#sta-09-save-and-change-status).
Its `Publishes` check identifies an edit that enters the public catalog and needs
the quota lock. Both stacks save only on success. The two refusal tests listed
under STA-09 check the same duplicate-title case in the application service and
the command handler.

## Title conflicts

The unique index on Trainer and title is the final guard when two requests
pass the initial check. The case-insensitive title column makes the database
agree with the [domain comparison](05-business-rules.md#trg-03-letter-case).
See [ADR 0099](../adr/0099-let-the-model-declare-the-unique-title-again.md)
and [ADR 0154](../adr/0154-compare-a-trainings-title-without-regard-to-case-in-the-database-too.md).

## Public visibility

The search index evaluates `IsPublished && !IsTrainerHidden` for [DSC-02](05-business-rules.md#dsc-02-public-visibility).
A committed change reaches that projection through asynchronous consumers.
[DSC-03](05-business-rules.md#dsc-03-index-updates) describes the temporary
difference between search and details. A portrait also requires a sanitization
stamp and the current photo identity. See [ADR 0059](../adr/0059-give-the-search-index-a-body-and-a-query-surface.md)
and [ADR 0063](../adr/0063-strip-the-metadata-before-the-bytes-are-stored.md).

## Trainer identity and access

The unique index on `UserId` guards [PRF-02](05-business-rules.md#prf-02-one-profile-per-account)
when two requests pass the initial check. Profile validation uses `EmailValidation`
for the [contact address](05-business-rules.md#prf-05-contact-address-validation).

The token identifies the Trainer. Reading standing from the database allows
[reinstatement](05-business-rules.md#own-04-restored-access) to take effect with the
existing token. A refusal by `TrainingOwnerPolicy` maps to the
[ownership response](05-business-rules.md#own-02-ownership-checks) to avoid disclosing
whether a Training exists.

## Administrative audit

The [Catalog event handlers](../../src/Shared/Catalog/TrainingHub.Shared.Catalog.Application/EventHandlers)
write the entries described by [SAN-10](05-business-rules.md#san-10-audit-history).
The [current reason](05-business-rules.md#san-09-reason-lifetime) comes from the
Trainer or Training. A cleared reason is no longer part of the current state.
