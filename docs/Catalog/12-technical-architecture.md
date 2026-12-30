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

## Catalog fact delivery

### FCT-01 Search index consumers

Nine idempotent consumers maintain the search index from Catalog’s own facts.

| Facts | Effect |
| --- | --- |
| `TrainingCreated`, `TrainingPublished`, `TrainingEdited` | Read the write model and index or refresh the Training. Never serve unpublished entries from the index. |
| `TrainingTransferred` | Reindex under the current owner. |
| `TrainingUnpublished`, `TrainingWithheld`, `TrainingDeleted` | Remove the Training. |
| `TrainerSuspended`, `TrainerReinstated` | Hide or restore the Trainer’s entries according to current standing. |

Each consumer checks current state. A late removal preserves a republished Training. A late suspension leaves an active Trainer visible. A late reinstatement exposes nothing for a suspended or erased Trainer. A late edit uses the current owner. See [DSC-03](05-business-rules.md#dsc-03-index-updates) for the read delay.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| FCT-01 | Implemented | ADR 0056, ADR 0059, ADR 0034 | `TrainingLifecycleIndexIntegrationEventHandlerTests.HandleAsync_AWithdrawal_RemovesTheTrainingAndIndexesNothing`, `SanctionIndexIntegrationEventHandlerTests.Handle_ASuspension_HidesTheCatalogInOneCallAboutTheTrainer`, `TrainingSearchIndexerTests.IndexAsync_TheSameFactTwice_ConvergesOnOneEntry`, `TrainingSearchIndexerTests.IndexAsync_AFactNamingAFormerOwner_FilesTheTrainingUnderItsCurrentOne`, `TrainingSearchIndexerTests.ShowTrainerCatalogAsync_ATrainerErasedSince_ShowsNothing`, `TrainingSearchIndexerTests.IndexAsync_AfterARemovalInTheSameSession_WritesTheTrainingAgain` |

### FCT-03 Outbox delivery

Catalog stages each fact in its own outbox in the same commit as the change. Delivery follows the commit, once per consumer. Fact payloads use primitives and exclude domain types. A withholding carries the title and reason, a suspension carries the reason and Trainer deletion carries the portrait identity. See [Scheduling consumers](11-integration-contracts.md#fct-02-scheduling-consumers) and [Catalog notices](05-business-rules.md#notices).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| FCT-03 | Implemented | ADR 0002, ADR 0024, ADR 0034, ADR 0132 | `PublishIntegrationEventWhenASanctionIsDecidedTests.Handle_AWithholding_PublishesTheTitleBesideTheReason`, `PublishIntegrationEventWhenTrainerCreatedDomainEventHandlerTests.Handle_PublishesTheTrainerCreatedFact_FlattenedToPrimitives` |
