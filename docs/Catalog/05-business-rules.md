# Catalog business rules

Use this directory for all 114 entries in both application styles. This chapter defines
17 rules. Chapter 13 holds the display criterion STA-11. The other 96 entries remain
in the [functional register](../functional/catalog-rules.md#rules).

The original IDs remain permanent. Status records [delivery](../functional/README.md#how-to-read-a-rule).
The original register recorded no separate approval state. This migration carries
forward the cited decisions without inferring approval from implementation.

| Current section | Existing IDs | Entries |
| --- | --- | ---: |
| [Trainer: becoming one, profile, erasure](../functional/catalog-rules.md#1-trainer-becoming-one-profile-erasure-prf) | PRF-01 to PRF-14 | 14 |
| [Portrait](../functional/catalog-rules.md#2-portrait-por) | POR-01 to POR-09 | 9 |
| [Content limits](../functional/catalog-rules.md#3-training-content-trg) | TRG-01 and TRG-03 to TRG-13 | 12 |
| [Title and completeness](#training-content) | TRG-02, TRG-14 and TRG-15 | 3 |
| [Lifecycle](#training-lifecycle) | STA-01 to STA-10 | 10 |
| [Draft appearance](13-acceptance-criteria.md#sta-11-draft-appearance) | STA-11 | 1 |
| [Catalog quota](#catalog-quota) | QUO-01 to QUO-04 | 4 |
| [Transfer](../functional/catalog-rules.md#6-transfer-xfr) | XFR-01 to XFR-10 | 10 |
| [Who may do what](../functional/catalog-rules.md#7-who-may-do-what-own) | OWN-01 to OWN-06 | 6 |
| [Sanctions](../functional/catalog-rules.md#8-sanctions-san) | SAN-01 to SAN-10 | 10 |
| [Administration lists](../functional/catalog-rules.md#9-administration-lists-adl) | ADL-01 to ADL-04 | 4 |
| [Public catalog](../functional/catalog-rules.md#10-public-catalog-dsc) | DSC-01 to DSC-12 | 12 |
| [Contacting a trainer](../functional/catalog-rules.md#11-contacting-a-trainer-con) | CON-01 to CON-07 | 7 |
| [Notices](../functional/catalog-rules.md#12-notices-ntf) | NTF-01 to NTF-08 | 8 |
| [Facts and questions for other contexts](../functional/catalog-rules.md#13-facts-and-questions-for-other-contexts-fct) | FCT-01 to FCT-04 | 4 |

For refusals, see [error codes](../functional/catalog-rules.md#error-codes). For earlier decisions,
see [open questions and their resolutions](../functional/catalog-rules.md#open-questions).

## Training content

A Trainer can prepare content in stages while keeping a distinct title and a complete public offer. See the [review scenarios](13-acceptance-criteria.md#publication-scenarios).

### TRG-02 Title uniqueness

A Trainer must use a distinct title for each Training. Draft and withheld Trainings reserve their titles. Another Trainer may use the same title. A collision for the same Trainer returns `Training.DuplicateTitle` (409).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-02 | Implemented | ADR 0030, ADR 0099, ADR 0226 | `TrainingLifecycleTest.Create_DuplicateTitleForSameTrainer_Returns409`, `TrainingDraftTests.CreateDraftAsync_ATitleAlreadyUsed_IsRefused`, `TrainingLifecycleTest.Create_SameTitleForAnotherTrainer_Returns201`, `TrainingLifecycleTest.Unpublish_ATraining_KeepsItsTitleTaken` |

### TRG-14 Draft content

A title alone is sufficient to create or edit a draft. Description, prerequisites, acquired skills and topics may be absent. Supplied values still follow [TRG-05, TRG-06 and TRG-08](../functional/catalog-rules.md#3-training-content-trg). The same limits apply to withheld Trainings.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-14 | Implemented | ADR 0226, #492 | `TrainingLifecycleTest.Create_ADraftWithATitleAlone_Returns201AndIsADraft`, `TrainingLifecycleTest.Create_ADraftWithoutATitle_Returns400`, `TrainingDraftTests.CreateDraftAsync_ATitleAlone_IsADraftNeverPublished`, `TrainingDraftTests.EditAsync_ADraft_MayBeEmptied`, `TrainingDraftTests.EditAsync_AWithheldTraining_MayBeUnfinished` |

### TRG-15 Publication requirements

A published Training requires a title, description, prerequisites, acquired skills and at least one topic. The indicative price is optional. The aggregate checks completeness at creation as published, at each publication and on every edit while published. It reports all missing parts together, one `Training.Incomplete` error per part (400). A rejected edit leaves the previous content intact.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-15 | Implemented | ADR 0226, #492 | `TrainingLifecycleTest.Create_ATitleAloneToPublish_Returns400NamingEveryMissingPart`, `TrainingLifecycleTest.Publish_AnUnfinishedDraft_Returns400NamingEveryMissingPart_AndStaysADraft`, `CatalogDetailTest.EditingAnOfferedTraining_NeverShowsAVisitorAnIncompleteOne`, `CreateTrainingTests.Publishing_WithOnlyATitle_NamesEverythingMissingAndKeepsTheTitle`, `TrainingsTests.Publishing_AnIncompleteDraft_ShowsEverythingItLacksWithTheWayToTheForm`, `TrainingDraftTests.CreateAsync_NothingButATitle_NamesEverythingMissing`, `TrainingDraftTests.PublishAsync_AnUnfinishedDraft_NamesEverythingMissingAndChangesNothing`, `TrainingDraftTests.EditAsync_APublishedTrainingLosingOnePart_IsRefusedWhole`, `TrainingDraftRules.EveryBehaviorThatPublishesOrEdits_AsksWhatIsMissing` |

## Training lifecycle

The owner controls publication. The [state transitions](10-state-machines.md) show how the public offer changes without losing saved work. See the [review scenarios](13-acceptance-criteria.md#publication-scenarios).

### STA-01 Creation

On `POST /Training`, a Trainer chooses `Draft` or `Published` in `status`. Omitting the field publishes the Training. The API rejects any other value, including `Withheld` (400). Success returns 201 and the Training’s address.

A draft is unavailable in the public catalog and to Scheduling. Trainings stored as unpublished before drafts were introduced became drafts with their content intact.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-01 | Implemented | ADR 0050, ADR 0226, #492 | `RequestValidationTest.AStatusATrainerCannotChoose_IsRefused_NamingTheField`, `CatalogSearchTest.ADraft_IsFoundByNobody_AndTakesItsPlaceFromItsFirstPublication`, `DraftsMigrationTest.TheDraftsMigration_OnTrainingsStoredBefore_MakesDraftsOfTheUnpublished_AndDatesThemAll`, `TrainingLifecycleTests.CreateAsync_ANewTraining_IsBornPublished`, `TrainingDraftTests.CreateDraftAsync_ATitleAlone_IsADraftNeverPublished`, `TrainingLifecycleTest.Create_ANewTraining_IsPublished`, `TrainingLifecycleTest.Create_ValidData_Returns201` |

### STA-02 Creation checks

For direct publication, check the following conditions in order and stop at the first refusal.

1. Suspended owner (`Training.TrainerSuspended`).
2. Unverified account (`Training.TrainerUnverified`).
3. Full quota (`Training.CatalogFull`).
4. Missing content (`Training.Incomplete`).
5. Duplicate title ([TRG-02](#trg-02-title-uniqueness)).

For a draft, check suspension, verification and title only. Suspension takes precedence even when the account is also unverified.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-02 | Implemented | ADR 0050, ADR 0090, ADR 0226, #142 | `TrainingDraftTests.CreateDraftAsync_ASuspendedTrainer_IsRefused`, `TrainingDraftTests.CreateDraftAsync_AnUnverifiedTrainer_IsRefused`, `TrainingLifecycleTests.CreateAsync_ASuspendedAndUnverifiedTrainer_AnswersTheSanctionFirst`, `TrainingTests.CreateAsync_FullCatalog_RefusesBeforeLookingAtTheContent`, `TrainingLifecycleTests.CreateAsync_AnUnverifiedTrainer_IsRefused` |

### STA-03 Return to draft

The owner confirms the action and Training title in a dialog. Returning a published Training to draft through `POST /Training/{id}/unpublish` removes it from the public catalog and search index and frees a quota place. The title and content remain available for republication. A repeated request returns `Training.AlreadyUnpublished` (409).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-03 | Implemented | ADR 0050, ADR 0174, ADR 0226, #262, #492 | `UnpublishTrainingDialogTests.Unpublishing_NamesTheTrainingAndTheAction`, `TrainingLifecycleTests.Unpublish_APublishedTraining_WithdrawsItAndAnnouncesTheFact`, `TrainingLifecycleTest.Unpublish_AnAlreadyWithdrawnTraining_Returns409`, `CatalogSearchTest.AWithdrawnTraining_LeavesTheCatalog` |

### STA-04 Publication checks

The owner publishes or republishes a draft through `POST /Training/{id}/publish`. Check refusals in this order.

1. Already published (`Training.AlreadyPublished`, 409), before any other check.
2. Withheld (`Training.Withheld`, 400).
3. Suspended owner (`Training.TrainerSuspended`).
4. Full quota (`Training.CatalogFull`, 400).
5. Incomplete content (`Training.Incomplete`, 400, [TRG-15](#trg-15-publication-requirements)).

A rejected draft stays a draft. Republication does not restore withdrawn Sessions ([Scheduling INT-11](../functional/scheduling-rules.md#51-withdrawal-rules)).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-04 | Implemented | ADR 0050, ADR 0052, ADR 0226 | `TrainingDraftTests.PublishAsync_AFinishedDraft_IsPublishedAndDated`, `TrainingLifecycleTests.PublishAsync_AnAlreadyPublishedTraining_IsRefusedBeforeAnyPortIsAsked`, `TrainingLifecycleTests.PublishAsync_AnOwnerAtTheMaximum_IsRefused`, `TrainingLifecycleTest.Unpublish_ThenPublish_PutsTheTrainingBackOnOffer` |

### STA-05 Repeated transitions

Each successful transition announces its change. A request to enter the current state is refused and emits no fact.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-05 | Implemented | ADR 0050 | `TrainingLifecycleTests.Unpublish_AnAlreadyWithdrawnTraining_IsRefusedAndAnnouncesNothing`, `TrainingLifecycleTests.PublishAsync_AWithdrawnTraining_OffersItAgainAndAnnouncesTheFact` |

### STA-06 Deletion

The owner may permanently delete a complete or incomplete draft through `DELETE /Training/{id}` (204). A published Training must first return to draft (`Training.StillPublished`, 400). The owner cannot delete a withheld Training (`Training.Withheld`, 400).

Deletion raises `TrainingDeletedDomainEvent`, removes the Training from the index and triggers final withdrawal in [Scheduling INT-01](../functional/scheduling-rules.md#51-withdrawal-rules). Account erasure alone calls `Training.EraseWithItsTrainer` to remove every Training regardless of state.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-06 | Implemented | ADR 0050, ADR 0144, ADR 0151, ADR 0226 | `TrainingLifecycleTest.Delete_AsOwner_AWithdrawnTraining_Returns204`, `TrainingLifecycleTest.Delete_AsOwner_APublishedTraining_Returns400`, `ModerationTest.AWithheldTraining_CannotBeDeletedByItsOwner`, `TrainingLifecycleTests.MarkForDeletion_APublishedTraining_IsRefused`, `TrainingLifecycleTests.MarkForDeletion_AWithheldTraining_IsRefused`, `TrainingLifecycleTests.EraseWithItsTrainer_AnnouncesTheDeletion_WhateverTheState`, `LifecycleRules.NoCode_ErasesATrainingButTheErasureOfItsTrainer`, `TrainingApplicationServiceTests.DeleteAsync_ExistingTraining_RaisesTheDeletionFact`, `TrainingLifecycleIndexIntegrationEventHandlerTests.HandleAsync_ADeletion_RemovesTheTrainingAndIndexesNothing` |

### STA-07 Delete control

Only a draft card offers “Delete” as its last control. The control is disabled for a suspended Trainer. The confirmation dialog names the Training and explains finality and the consequences for Sessions. Published and withheld cards omit the action. The API enforces [STA-06](#sta-06-deletion).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-07 | Implemented | ADR 0144, ADR 0151, #212 | `TrainingsTests.Renders_APublishedTraining_OffersNoWayToDeleteIt`, `TrainingsTests.Renders_AWithdrawnTraining_OffersToDeleteIt`, `DeleteTrainingDialogTests.Rendered_NamesTheTraining_SaysItIsFinal_AndWhatBecomesOfItsSessions` |

### STA-08 My trainings

The paged list at `GET /Training/my-trainings` includes the caller’s Trainings in every state. It accepts no Trainer identifier. An owner reading a single Training sees its status and any withholding reason.

List the most recently changed first, breaking ties by Training identifier. Every save counts, including publication, transfer, withholding and release. Use creation time until the first change. See [STA-11](13-acceptance-criteria.md#sta-11-draft-appearance) for the draft card.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-08 | Implemented | ADR 0029, ADR 0052, ADR 0226, #492 | `OwnTrainingsTest.OwnTrainings_HoldTheDrafts_AndPutTheLastOneSavedFirst`, `TrainingPageOrderTests.GetPageByTrainerId_AnOlderTrainingChangedSince_ComesFirst`, `TrainingPageOrderTests.GetPageByTrainerId_TrainingsChangedAtTheSameInstant_AreEachOnExactlyOnePage`, `OwnTrainingsTest.OwnTrainings_ContainsMine_AndNotSomebodyElses`, `OwnTrainingsTest.OwnTrainings_TakesNoIdentifier_SoTheCallerCannotAskForAnother`, `SuspendedTrainerTest.AWithheldTraining_TellsItsOwnerWhy` |

### STA-09 Save and change status

On `PUT /Training/{id}`, the owner can save content and change publication status in one action. Omit `status` to keep the current state. Returning to draft takes the Training off offer before validating the new content, so it may be incomplete. Publishing uses the newly saved content. Any refusal leaves the whole edit unsaved. See [shared editing](12-technical-architecture.md#shared-editing).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-09 | Implemented | ADR 0226, #492 | `TrainingLifecycleTest.Edit_CompletingADraftAndPublishingIt_PutsItOnOffer`, `TrainingLifecycleTest.Edit_AnUnfinishedDraft_KeepsTheChangeAndStaysADraft`, `CatalogDetailTest.EditingAnOfferedTraining_NeverShowsAVisitorAnIncompleteOne`, `TrainingApplicationServiceTests.EditAsync_BackToADraftUnderATakenTitle_SavesNothing`, `EditTrainingCommandHandlerTests.Handle_BackToADraftUnderATakenTitle_SavesNothing`, `TrainingDraftRules.OnlyTheSharedEdition_EditsATraining` |

### STA-10 Confirm withdrawal

Before returning a published Training to draft from its form, the owner must confirm. The dialog explains removal from the catalog, cancellation of empty published Sessions and closure of the others to new Participants even after republication. Canceling the action saves nothing and keeps the Training on offer. See [Scheduling INT-03 and INT-11](../functional/scheduling-rules.md#51-withdrawal-rules) for the effects on Sessions.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-10 | Implemented | ADR 0174, ADR 0226, #492 | `CreateTrainingTests.TakingBack_Confirmed_SavesTheChangesInTheDraft`, `CreateTrainingTests.TakingBack_Canceled_SavesNothingAndKeepsWhatWasTyped`, `UnpublishTrainingDialogTests.Rendered_SaysWhatBecomesOfTheSessions`, `UnpublishTrainingDialogTests.Rendered_PromisesToSaveTheChanges_OnlyFromTheForm` |

## Catalog quota

The quota limits publication while leaving room for preparation. A withheld Training still occupies a place. See the [review scenarios](13-acceptance-criteria.md#publication-scenarios).

### QUO-01 Publication limit

When ten or more Trainings count toward a Trainer’s quota, both direct publication and publishing a draft fail with `Training.CatalogFull` (400). The limit is `Training.MaximumPerTrainer = 10`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-01 | Implemented | ADR 0050, ADR 0226 | `CatalogCapacityTest.AFullCatalog_StillTakesADraft_AndRefusesToPublishIt`, `CatalogCapacityTest.AFullCatalog_RefusesTheNextTrainingAndNoSooner`, `TrainingTests.CreateAsync_TrainerAtTheMaximum_ReturnsFailure`, `TrainingTests.CreateAsync_TrainerBelowTheMaximum_ReturnsSuccess` |

### QUO-02 Counted states

Exclude only drafts. Nine published Trainings and one withheld Training fill the quota regardless of the number of drafts. Returning a Training to draft frees a place. Withholding a draft makes it count ([SAN-05](../functional/catalog-rules.md#8-sanctions-san)). New states count by default.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-02 | Implemented | ADR 0050, ADR 0052, ADR 0226 | `TrainingDraftTests.ADraft_HoldsNoPlaceInTheQuota`, `TrainingLifecycleTest.Unpublish_AtTheCatalogLimit_FreesAPlace`, `CatalogCapacityTest.AWithheldTraining_StillHoldsItsPlaceInTheQuota`, `TrainingWithholdingTests.AWithheldTraining_KeepsItsPlaceInTheQuota`, `TrainingWithholdingTests.Withhold_AnAlreadyWithdrawnTraining_IsStillPermitted` |

### QUO-03 Capacity checks

Check capacity on direct publication, publication of a draft, an edit that publishes and receipt of a transfer ([XFR-05](../functional/catalog-rules.md#6-transfer-xfr)). Creating a draft and edits that do not publish skip the check. A Trainer already above the limit keeps the existing Trainings but cannot grow the catalog.

See the [last-place invariant](08-aggregates-and-invariants.md#one-place-left) and [quota lock](12-technical-architecture.md#quota-lock).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-03 | Implemented | ADR 0050, ADR 0163, ADR 0226 | `CatalogCapacityTest.TwoDraftsPublishedAtOnce_WithOnePlaceLeft_PutOnlyOneOnOffer`, `CatalogCapacityTest.AQuotaHeldByAnotherWriter_DelaysAPublicationByEdition_AndNoDraft`, `CatalogQuotaRules.EveryCatalogIncrease_ProtectsTheReceivingTrainersQuota`, `CatalogCapacityTest.TwoCreations_WithOnePlaceLeft_AdmitOnlyOneTitle`, `CatalogCapacityTest.LockQuota_WithAnotherWriter_OnlyBlocksTheSameTrainer`, `TrainingLifecycleTests.PublishAsync_AnOwnerAtTheMaximum_IsRefused`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientAtTheLimit_AnswersRecipientCatalogFull` |

### QUO-04 Draft capacity

A Trainer may create any number of drafts, even with a full catalog. At capacity, publication fails and the Training remains a draft.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-04 | Implemented | ADR 0226, #492 | `CatalogCapacityTest.AFullCatalog_StillTakesADraft_AndRefusesToPublishIt`, `CatalogCapacityTest.ManyDrafts_TakeNoPlaceInTheQuota`, `TrainingDraftTests.ADraft_HoldsNoPlaceInTheQuota`, `TrainingDraftRules.NoDraft_AsksTheQuota` |
