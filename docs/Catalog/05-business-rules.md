# Catalog business rules

This directory covers all 114 Catalog entries in both application styles. Chapter 05
holds 109 entries. The four FCT entries live in [integration contracts](11-integration-contracts.md)
and [technical architecture](12-technical-architecture.md#fct-01-search-index-consumers).
[STA-11](13-acceptance-criteria.md#sta-11-draft-appearance) describes the draft card in chapter 13.

The original IDs remain permanent. Status records [delivery](../functional/README.md#how-to-read-a-rule).
The original register recorded no separate approval state. This migration carries
forward the cited decisions without inferring approval from implementation.

| Current section | Existing IDs | Entries |
| --- | --- | ---: |
| [Trainer: becoming one, profile, erasure](#trainer-profiles) | PRF-01 to PRF-14 | 14 |
| [Portrait](#trainer-portraits) | POR-01 to POR-09 | 9 |
| [Training content](#training-content) | TRG-01 to TRG-15 | 15 |
| [Lifecycle](#training-lifecycle) | STA-01 to STA-10 | 10 |
| [Draft appearance](13-acceptance-criteria.md#sta-11-draft-appearance) | STA-11 | 1 |
| [Catalog quota](#catalog-quota) | QUO-01 to QUO-04 | 4 |
| [Transfer](#transfers) | XFR-01 to XFR-10 | 10 |
| [Who may do what](#permissions) | OWN-01 to OWN-06 | 6 |
| [Sanctions](#sanctions) | SAN-01 to SAN-10 | 10 |
| [Administration lists](#administration-lists) | ADL-01 to ADL-04 | 4 |
| [Public catalog](#public-catalog) | DSC-01 to DSC-12 | 12 |
| [Contacting a trainer](#visitor-contact) | CON-01 to CON-07 | 7 |
| [Notices](#notices) | NTF-01 to NTF-08 | 8 |
| [Integration contracts](11-integration-contracts.md) | FCT-02 and FCT-04 | 2 |
| [Index and outbox](12-technical-architecture.md#catalog-fact-delivery) | FCT-01 and FCT-03 | 2 |

For refusals, see [error codes](../functional/catalog-rules.md#error-codes). For earlier decisions,
see [open questions and their resolutions](../functional/catalog-rules.md#open-questions).

## Trainer profiles

A Member chooses to offer Trainings and can keep their sign-in address private. See the [profile scenarios](13-acceptance-criteria.md#profiles-and-access). The original register gives no decision source for PRF-04 or PRF-07.

### PRF-01 Becoming a Trainer

Registration creates a Member account. A Member opts into the Trainer role through `POST /Auth/become-trainer` with a first name, last name and contact address. The request excludes the biography. Success returns 201 with `Location: /Trainer/me` and a new token identifying the Trainer.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-01 | Implemented | ADR 0126, #178 | `AuthTest.Register_CreatesNoTrainer`, `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `AuthTest.BecomingATrainer_WithoutABio_AnswersANullBio` |

### PRF-02 One profile per account

An account may become a Trainer only once. A second request returns 409 even when two requests race. See the [account constraint](12-technical-architecture.md#trainer-identity-and-access).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-02 | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |

### PRF-03 Eligible callers

Anonymous callers and administrators cannot become Trainers. See [OWN-06](#own-06-administrative-access) for the separation of accounts.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-03 | Implemented | ADR 0051, ADR 0126 | `MemberTest.AnAdministrator_CannotBecomeATrainer`, `MemberTest.AnAnonymousCaller_CannotBecomeATrainer` |

### PRF-04 First and last names

Each name must contain 2 to 50 characters. HTTP validation checks the submitted values before trimming. The domain checks the same bounds after trimming and reports both errors together when applicable (`Trainer.InvalidFirstname` and `Trainer.InvalidLastname`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-04 | Implemented | — | `NameTests.Create_BothNamesTooShort_ReturnsFailureWithTwoErrors`, `NameTests.Create_FirstnameTooLong_ReturnsFailure`, `NameTests.Create_SurroundingWhitespace_StoresTheTrimmedName` |

### PRF-05 Contact address validation

The contact address must be a valid email address of at most 320 characters (`Trainer.InvalidEmail`). Compare it exactly, preserving whitespace and letter case. See [profile validation](12-technical-architecture.md#trainer-identity-and-access).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-05 | Implemented | ADR 0043, ADR 0153 | `EmailTests.Create_LongerThanAnyMailbox_IsRefused`, `EmailTests.Create_InvalidFormat_ReturnsFailure`, `EmailTests.Create_WhitespaceOnly_ReturnsFailure`, `ErrorFormatTest.MalformedEmail_IsRefusedByTheDomain_WithTheSameCodeOnBothHosts` |

### PRF-06 Contact and sign-in addresses

Two Trainers may share a contact address. Changing it leaves the account’s sign-in email unchanged.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-06 | Implemented | ADR 0126 | `TrainerProfileTest.EditMe_ChangedContactEmail_LeavesTheAccountLoginUntouched` |

### PRF-07 Optional biography

A biography is optional. The API accepts up to 500 characters before trimming. For a supplied value, the domain rejects blank text after trimming (`Trainer.BioEmpty`) and trimmed text longer than 500 characters (`Trainer.BioExceeds500Characters`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-07 | Implemented | — | `BioTests.Create_WhitespaceOnlyBio_ReturnsFailure`, `BioTests.Create_ExceedsMaxLength_ReturnsFailure`, `TrainerProfileFactoryTests.Create_NullBio_IsValidAndYieldsNoBio` |

### PRF-08 Profile replacement

On `PUT /Trainer/me`, replace the name, contact address and biography together. Omitting the biography clears the previous one. Report all invalid fields at once.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-08 | Implemented | ADR 0130 | `TrainerTests.Edit_NullBio_ClearsTheExistingBio`, `TrainerProfileFactoryTests.Create_SeveralInvalidInputs_ReportsThemAllAtOnce`, `TrainerProfileTest.EditMe_Authenticated_Returns200WithUpdatedProfile` |

### PRF-09 Profile version

Submit the profile version previously read in `If-Match`. A missing version returns 428. A stale version returns 412 and leaves the first edit intact.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-09 | Implemented | ADR 0010 | `TrainerProfileTest.EditMe_WithoutIfMatch_Returns428`, `TrainerProfileTest.EditMe_WithStaleIfMatch_Returns412AndKeepsTheFirstEdit` |

### PRF-10 Profile change events

A name change raises `TrainerNameChangedDomainEvent` for logging only. A contact address change raises `TrainerContactEmailChangedDomainEvent` for publication ([NTF-02](#ntf-02-contact-address-change)). A biography-only edit or an edit that changes nothing raises no event.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-10 | Implemented | ADR 0002 | `TrainerTests.Edit_ChangedName_RaisesNameChangedEventCarryingOldAndNewNames`, `TrainerTests.Edit_ChangedContactEmail_RaisesContactEmailChangedEventCarryingOldAndNewAddresses`, `TrainerTests.Edit_UnchangedValues_RaisesNoEvent` |

### PRF-11 Reading the profile

At `GET /Trainer/me`, a Trainer reads their own profile, standing, suspension reason while suspended and verification status of the account’s email address.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-11 | Implemented | ADR 0053, ADR 0057, ADR 0090 | `SuspendedTrainerTest.ASuspendedTrainer_ReadsTheirStandingAndItsReason`, `ConditionalRequestTest.GetMe_Authenticated_Returns200WithETag` |

### PRF-12 Account erasure

Only the Member can erase their Trainer profile, by erasing the account through `POST /Auth/erase-account` with the current password. Suspension preserves this account action ([SUS-03](../IdentityAndAccess/business-rules/suspension-and-access.md)). There is no direct Trainer deletion route or administrative removal action.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-12 | Implemented | ADR 0085, ADR 0053, #136 | `AccountErasureTest.ASuspendedTrainer_MayStillEraseTheirAccount`, `AccountErasureTest.TheWrongPassword_IsRefusedOnItsField_AndErasesNothing`, `TrainerProfileTest.Delete_IsNotExposed_OnAnyRoute` |

### PRF-13 Owned Trainings on erasure

Account erasure deletes the Trainer and all their Trainings in the same commit. Each Training announces its deletion so that the index removes it and Scheduling receives the fact. See [STA-06](#sta-06-deletion).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-13 | Implemented | ADR 0050, ADR 0085, ADR 0118 | `DomainEventPipelineTest.DeletingATrainer_RemovesTheirTrainings_WithinTheSameCommit`, `DomainEventPipelineTest.DeletingATrainer_AnnouncesEveryTrainingItTakesWithIt`, `AccountErasureTest.AnErasedTrainersCatalog_LeavesPublicView` |

### PRF-14 Portrait cleanup

After the commit a consumer of `TrainerDeletedIntegrationEvent` deletes the portrait bytes using the photo identity carried by the event.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| PRF-14 | Implemented | ADR 0021, ADR 0085 | `AccountErasureTest.TheErasedPortrait_LeavesTheObjectStore`, `RemovePortraitWhenTrainerDeletedIntegrationEventHandlerTests.Handle_DeletesTheBytesTheFactNames`, `RemovePortraitWhenTrainerDeletedIntegrationEventHandlerTests.Handle_ATrainerWhoHadNoPortrait_DeletesNothing` |

## Trainer portraits

A Trainer can replace a portrait while keeping private metadata out of the public
catalog. See the [portrait scenarios](13-acceptance-criteria.md#portrait-access).

### POR-01 Nonempty file

An empty portrait upload fails with `Trainer.PhotoEmpty`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-01 | Implemented | ADR 0021 | `TrainerPhotoTests.Vet_NoBytes_RefusesTheUpload`, `TrainerPhotoTests.Create_NoBytes_ReturnsFailure` |

### POR-02 Upload size

A portrait may contain up to 5 MiB (5,242,880 bytes). A larger file fails with `Trainer.PhotoTooLarge`. The API refuses a request body over 5 MiB plus 8 KiB before reading it and returns 400.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-02 | Implemented | ADR 0021 | `TrainerPhotoTests.Vet_OneBytePastTheLimit_RefusesTheUpload`, `PhotoTest.Upload_PastTheAggregatesLimit_IsRefusedWithItsOwnCode`, `PhotoTest.Upload_PastTheRequestsLimit_IsRefusedRatherThanRead` |

### POR-03 Supported formats

Catalog accepts PNG, JPEG and WebP. It identifies the format from the byte signature. A filename or declared type alone cannot establish the format. SVG, GIF, a RIFF file without a WebP signature, a truncated signature or a missing declared type returns `Trainer.PhotoFormatNotSupported`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-03 | Implemented | ADR 0021 | `TrainerPhotoTests.Vet_Svg_RefusesTheUpload`, `TrainerPhotoTests.Create_RiffContainerThatIsNotWebp_ReturnsFailure`, `PhotoTest.Upload_FormatThisApiDoesNotPublish_IsRefused` |

### POR-04 Declared media type

For a recognized image, the declared `Content-Type` must match the bytes. Ignore letter case and parameters such as `charset`. A mismatch returns `Trainer.PhotoContentMismatch`, distinct from [an unsupported format](#por-03-supported-formats).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-04 | Implemented | ADR 0015, ADR 0021 | `TrainerPhotoTests.Vet_JpegDeclaredAsPng_RefusesTheUpload`, `TrainerPhotoTests.Create_MediaTypeCarryingAParameter_ReturnsSuccess`, `PhotoTest.Upload_BytesDisagreeingWithTheDeclaredType_IsRefused` |

### POR-05 Damaged images

If the signature is supported but the image cannot be decoded, report the damaged file as `Trainer.PhotoUnreadable`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-05 | Implemented | ADR 0063, #111 | `SkiaSharpPhotoSanitizerTests.Sanitize_BytesThatCarryASignatureAndDoNotDecode_AreRefusedByTheirOwnCode` |

### POR-06 Privacy and dimensions

Before storage, decode the portrait, orient it upright and re-encode it without metadata, including EXIF and GPS. If the longest side exceeds 1,024 pixels, reduce it to 1,024 pixels while preserving the aspect ratio. The aggregate records the sanitization time in `SanitizedOnUtc`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-06 | Implemented | ADR 0063, #111 | `PhotoTest.UploadThenRead_GivesBackThePictureWithoutItsMetadata`, `SkiaSharpPhotoSanitizerTests.Sanitize_APortraitRecordedSideways_ComesBackUpright`, `SkiaSharpPhotoSanitizerTests.Sanitize_AnImageLargerThanAnyPageShows_IsBoundedKeepingItsRatio` |

### POR-07 Replacement and removal

Each upload replaces the portrait and assigns a new photo identity. Delete the previous bytes only after the new row commits. Removing an absent portrait returns 404.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-07 | Implemented | ADR 0021 | `PhotoTest.SecondUpload_ReplacesThePictureAndMintsANewIdentity`, `TrainerPhotoServiceTests.SetPhotoAsync_ReplacingAPhoto_DeletesTheOldBytesAfterTheCommit`, `PhotoTest.DeleteTwice_AnswersNotFoundTheSecondTime` |

### POR-08 Public eligibility

Public delivery requires the [sanitization timestamp](#por-06-privacy-and-dimensions). A legacy portrait without this stamp stays private even when the Trainer has a public offer. See [DSC-12](#dsc-12-public-portrait-access) for the other access conditions.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-08 | Implemented | ADR 0063 | `CatalogDetailQueryTests.FindOfferedPortraitAsync_APhotoStoredBeforeAnythingStrippedIt_AnswersNothing`, `CatalogDetailQueryTests.FindTrainerPortraitAsync_APhotoStoredBeforeAnythingStrippedIt_AnswersNothing` |

### POR-09 Owner access

A Trainer reads their own portrait at `GET /Trainer/{id}/photo`. A request for another Trainer’s portrait there returns 404. The response is cached by photo identity. Visitors use [public catalog access](#dsc-12-public-portrait-access).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| POR-09 | Implemented | ADR 0021, ADR 0153 | `PhotoTest.AColleaguesPortrait_IsNotServedOnTheTrainerSurface`, `TrainerPhotoServiceTests.GetPhotoAsync_AColleaguesIdentifier_ReturnsNothingWithoutReadingTheRow`, `PhotoTest.Read_TagsTheResponseWithThePhotoIdentity`, `PhotoTest.Read_TrainerWithNoPhoto_AnswersNotFound` |

## Training content

A Trainer can prepare content in stages while keeping a distinct title and a complete public offer. See the [content scenarios](13-acceptance-criteria.md#content-and-pricing) and [publication scenarios](13-acceptance-criteria.md#publication-scenarios).

### TRG-01 Title length

A Training title must contain 5 to 100 characters inclusive. HTTP validation checks the submitted length before trimming. The domain checks the same bounds after trimming (`Training.InvalidTitle`).

The original register cites tests but gives no decision source for this limit.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-01 | Implemented | — | `TrainingTitleTests.Create_TooShort_ReturnsFailure`, `TrainingTitleTests.Create_ExactlyMaxLength_ReturnsSuccess`, `TrainingTitleTests.Create_ValidTitle_TrimsWhitespace` |

### TRG-02 Title uniqueness

A Trainer must use a distinct title for each Training. Draft and withheld Trainings reserve their titles. Another Trainer may use the same title. A collision for the same Trainer returns `Training.DuplicateTitle` (409).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-02 | Implemented | ADR 0030, ADR 0099, ADR 0226 | `TrainingLifecycleTest.Create_DuplicateTitleForSameTrainer_Returns409`, `TrainingDraftTests.CreateDraftAsync_ATitleAlreadyUsed_IsRefused`, `TrainingLifecycleTest.Create_SameTitleForAnotherTrainer_Returns201`, `TrainingLifecycleTest.Unpublish_ATraining_KeepsItsTitleTaken` |

### TRG-03 Letter case

Titles differing only in case compare equal in both the domain and the database. Check uniqueness only when the title changes under this comparison. The owner can change capitalization alone.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-03 | Implemented | ADR 0154 | `TrainingLifecycleTest.ATitleDifferingOnlyByCase_IsRefusedByTheIndexItself`, `CatalogDoorRules.TheTitleOfATraining_IsComparedWithoutRegardToCase_ByTheDatabase`, `TrainingTitleTests.Equality_SameValueDifferentCase_AreEqual`, `TrainingTests.EditAsync_SameTitle_DoesNotCheckUniqueness` |

### TRG-04 Concurrent title conflicts

A conflict detected at save during creation, editing or transfer returns `Training.DuplicateTitle`, the same refusal as an earlier duplicate check. See the [title invariant](08-aggregates-and-invariants.md#unique-titles) and [database constraint](12-technical-architecture.md#title-conflicts).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-04 | Implemented | ADR 0099 | `TrainingApplicationServiceTests.CreateAsync_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `CreateTrainingCommandHandlerTests.Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `TrainingApplicationServiceTests.EditAsync_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `EditTrainingCommandHandlerTests.Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `TrainingApplicationServiceTests.TransferAsync_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `TransferTrainingCommandHandlerTests.Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle` |

### TRG-05 Text limits

Description, prerequisites and acquired skills each allow 500 characters at most, measured before trimming for drafts and published Trainings alike. Blank text counts as absent. A [draft](#trg-14-draft-content) may omit these values. The respective errors are `Training.InvalidDescription`, `Training.InvalidPrerequisites` and `Training.InvalidAcquiredSkills`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-05 | Implemented | ADR 0226 | `TrainingLifecycleTest.Create_ADraftWithADescriptionAroundItsLimit_KeepsTheLimit`, `TrainingDetailsFactoryTests.Create_AbsentOrBlankText_IsNoText`, `TrainingDescriptionTests.Create_ExceedsMaxLength_ReturnsFailure`, `TrainingPrerequisitesTests.Create_Empty_ReturnsFailure`, `AcquiredSkillsTests.Create_ExactlyMaxLength_ReturnsSuccess` |

### TRG-06 Accepted topics

Use one of these 16 exact topic names. An unknown name or different capitalization returns `Training.InvalidTopic`.

- Programming, Design, Marketing, Business
- Personal Development, Leadership, Software Architecture, Cloud Computing
- DevOps, Databases, Security, Web Development
- Data and Analytics, Testing and Quality, Project Management, Agile Practices

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-06 | Implemented | ADR 0079, #131 | `TopicTests.StaticInstances_HaveExpectedNames`, `TopicTests.TryFromName_IsCaseSensitive`, `TrainingDetailsFactoryTests.Create_UnknownTopic_ReturnsInvalidTopicFailure` |

### TRG-07 Topic selection

A draft may have no topics. The aggregate requires at least one for [publication](#trg-15-publication-requirements). Keep each topic once. An edit replaces the entire selection.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-07 | Implemented | ADR 0226 | `TrainingTests.CreateAsync_DuplicateTopics_AreDeduplicated`, `TrainingTests.EditAsync_DuplicateTopics_AreDeduplicated`, `TrainingDraftTests.CreateAsync_NothingButATitle_NamesEverythingMissing` |

### TRG-08 Indicative price limits

A Trainer may suggest an amount excluding VAT from €0 to €100,000 inclusive, with precision to the cent. Zero suggests a free Training. Belgian VAT rates are 0%, 6%, 12% and 21%. Report both `Training.InvalidIndicativePrice` and `Training.UnknownVatRate` together if both values are invalid.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-08 | Implemented | ADR 0125, #177 | `IndicativePriceTests.Create_AnAmountOutOfBounds_IsRefused`, `IndicativePriceTests.Create_TheCeiling_IsAccepted`, `IndicativePriceTests.Create_ABadAmountAndABadRate_ReportsBoth` |

### TRG-09 VAT rounding

Compute VAT on the amount excluding VAT. Round the tax to the nearest cent, with half cents rounded away from zero. Add the rounded tax to the base amount. Show the total alongside the base amount and the rate.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-09 | Implemented | ADR 0125 | `IndicativePriceTests.Create_AnAcceptedPrice_ComputesTheAmountIncludingVat`, `TrainingLifecycleTest.IndicativePrice_IsReadBackWithItsVat_AndAnEditSendingNoneWithdrawsIt` |

### TRG-10 Price changes

The indicative price is optional. When an edit omits it, remove the suggestion. A supplied price must include both amount and rate. A new Session can start from this suggestion and keeps its own price. Changing the suggestion never reprices an existing Session or determines what a Participant pays.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-10 | Implemented | ADR 0124, ADR 0125 | `TrainingTests.EditAsync_ReplacesOrWithdrawsTheIndicativePrice`, `TrainingLifecycleTest.IndicativePrice_AtAnUnknownRate_OrWithoutOne_IsRefused`, `TrainingIndicativePriceQueryTests.ATrainingThatSuggestsAPrice_AnswersIt` |

### TRG-11 Validation failures

Report all invalid fields of a creation or edit together before running checks that require the database. A title refusal leaves the entire Training unchanged, including its indicative price.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-11 | Implemented | ADR 0043 | `TrainingDetailsFactoryTests.Create_SeveralInvalidInputs_ReportsThemAllAtOnce`, `TrainingTests.EditAsync_DuplicateTitle_FailsWithoutMutatingTheAggregate`, `TrainingTests.EditAsync_RefusedForItsTitle_KeepsThePreviousIndicativePrice` |

### TRG-12 Edit version

An edit requires the current version in `If-Match`. A missing version returns 428. A stale version returns 412 and preserves the first edit. Success returns 200 with the Training and its new version.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-12 | Implemented | ADR 0010 | `TrainingLifecycleTest.Edit_WithoutIfMatch_Returns428`, `TrainingLifecycleTest.Edit_WithStaleIfMatch_Returns412AndKeepsTheFirstEdit`, `TrainingLifecycleTest.Edit_AsOwner_Returns200WithTheUpdatedTrainingAndItsNewETag` |

### TRG-13 Editing a withheld Training

The owner may edit a Training in any state. Correcting a withheld Training leaves it withheld and sends no administrative notification. A review workflow remains undecided. Every successful edit raises `TrainingEditedDomainEvent`, even if the values are unchanged.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| TRG-13 | Implemented | ADR 0052, ADR 0151 | `TrainingTests.EditAsync_ValidData_RaisesTrainingEditedEvent`, `TrainingsTests.Renders_AWithheldTraining_OffersNoLifecycleButtonAndKeepsTheEditOne` |

### TRG-14 Draft content

A title alone is sufficient to create or edit a draft. Description, prerequisites, acquired skills and topics may be absent. Supplied values still follow [TRG-05](#trg-05-text-limits), [TRG-06](#trg-06-accepted-topics) and [TRG-08](#trg-08-indicative-price-limits). The same limits apply to withheld Trainings.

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

A rejected draft stays a draft. Republication does not restore withdrawn Sessions ([Scheduling INT-11](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#sessions-kept-for-participants)).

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

Deletion raises `TrainingDeletedDomainEvent`, removes the Training from the index and triggers final withdrawal in [Scheduling INT-01](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts). Account erasure alone calls `Training.EraseWithItsTrainer` to remove every Training regardless of state.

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

Before returning a published Training to draft from its form, the owner must confirm. The dialog explains removal from the catalog, cancellation of empty published Sessions and closure of the others to new Participants even after republication. Canceling the action saves nothing and keeps the Training on offer. See [Scheduling INT-03](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) and [INT-11](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#sessions-kept-for-participants) for the effects on Sessions.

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

Exclude only drafts. Nine published Trainings and one withheld Training fill the quota regardless of the number of drafts. Returning a Training to draft frees a place. Withholding a draft makes it count ([SAN-05](#san-05-withholding-reason)). New states count by default.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-02 | Implemented | ADR 0050, ADR 0052, ADR 0226 | `TrainingDraftTests.ADraft_HoldsNoPlaceInTheQuota`, `TrainingLifecycleTest.Unpublish_AtTheCatalogLimit_FreesAPlace`, `CatalogCapacityTest.AWithheldTraining_StillHoldsItsPlaceInTheQuota`, `TrainingWithholdingTests.AWithheldTraining_KeepsItsPlaceInTheQuota`, `TrainingWithholdingTests.Withhold_AnAlreadyWithdrawnTraining_IsStillPermitted` |

### QUO-03 Capacity checks

Check capacity on direct publication, publication of a draft, an edit that publishes and receipt of a transfer ([XFR-05](#xfr-05-recipient-verification-and-capacity)). Creating a draft and edits that do not publish skip the check. A Trainer already above the limit keeps the existing Trainings but cannot grow the catalog.

See the [last-place invariant](08-aggregates-and-invariants.md#one-place-left) and [quota lock](12-technical-architecture.md#quota-lock).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-03 | Implemented | ADR 0050, ADR 0163, ADR 0226 | `CatalogCapacityTest.TwoDraftsPublishedAtOnce_WithOnePlaceLeft_PutOnlyOneOnOffer`, `CatalogCapacityTest.AQuotaHeldByAnotherWriter_DelaysAPublicationByEdition_AndNoDraft`, `CatalogQuotaRules.EveryCatalogIncrease_ProtectsTheReceivingTrainersQuota`, `CatalogCapacityTest.TwoCreations_WithOnePlaceLeft_AdmitOnlyOneTitle`, `CatalogCapacityTest.LockQuota_WithAnotherWriter_OnlyBlocksTheSameTrainer`, `TrainingLifecycleTests.PublishAsync_AnOwnerAtTheMaximum_IsRefused`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientAtTheLimit_AnswersRecipientCatalogFull` |

### QUO-04 Draft capacity

A Trainer may create any number of drafts, even with a full catalog. At capacity, publication fails and the Training remains a draft.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| QUO-04 | Implemented | ADR 0226, #492 | `CatalogCapacityTest.AFullCatalog_StillTakesADraft_AndRefusesToPublishIt`, `CatalogCapacityTest.ManyDrafts_TakeNoPlaceInTheQuota`, `TrainingDraftTests.ADraft_HoldsNoPlaceInTheQuota`, `TrainingDraftRules.NoDraft_AsksTheQuota` |

## Transfers

Ownership changes as a single action. The domain checks self-transfer, withholding, standing, verification, capacity and title in that order. See [transfer scenarios](13-acceptance-criteria.md#transfer-outcomes).

### XFR-01 Change of owner

The owner sends the recipient’s Trainer identifier to `POST /Training/{id}/transfer`. On success, the recipient becomes the sole owner. The former owner loses control of the Training. The transfer does not reassign existing Sessions. Status and content stay unchanged. Catalog [reindexes the Training](12-technical-architecture.md#fct-01-search-index-consumers) under the new owner.

[Scheduling](11-integration-contracts.md#fct-02-scheduling-consumers) applies final withdrawal to the former owner’s Sessions. A published Session with Participants stays available to them and closes to new enrollments ([INT-01 and INT-02](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts)).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-01 | Implemented | ADR 0036, ADR 0118 | `TrainingTransferTest.ATransferredTraining_ChangesHands_AndCommitsTheTransferredFact`, `TrainingTransferDomainServiceTests.TransferAsync_RecipientHasRoomAndTheTitleIsFree_ReassignsTheOwner`, `ReindexTrainingWhenTrainingTransferredIntegrationEventHandlerTests.Handle_ReindexesTheTraining_UnderItsNewOwner` |

### XFR-02 Recipient identifier

An empty recipient identifier returns 400 naming the field. An identifier that matches no Trainer returns `Training.UnknownRecipient` (400) before any transfer rule runs.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-02 | Implemented | ADR 0036, ADR 0046 | `EmptyIdentifierTest.TransferringToTheEmptyRecipient_IsRefused_NamingTheField`, `TrainingApplicationServiceTests.TransferAsync_AGhostRecipient_IsRefusedBeforeTheServiceIsConsulted`, `TransferTrainingCommandHandlerTests.Handle_AGhostRecipient_IsRefusedBeforeTheServiceIsConsulted` |

### XFR-03 Transfer to self

Once the recipient exists, the first domain check rejects a transfer to the current owner (`Training.TransferToSelf`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-03 | Implemented | ADR 0036 | `TrainingTransferDomainServiceTests.TransferAsync_ATransferToTheCurrentOwner_AnswersTransferToSelf` |

### XFR-04 Standing of both Trainers

Both Trainers must be active. A suspended giver fails with `Training.TrainerSuspended` in the domain. At the API, the `ActiveTrainer` policy refuses the giver before the domain runs. A suspended recipient fails with `Training.RecipientSuspended` before verification, capacity or title checks.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-04 | Implemented | ADR 0050, ADR 0053 | `TrainingTransferDomainServiceTests.TransferAsync_ASuspendedGiver_AnswersTrainerSuspended`, `TrainingTransferDomainServiceTests.TransferAsync_ASuspendedRecipient_AnswersRecipientSuspended`, `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface` |

### XFR-05 Recipient verification and capacity

Check the recipient’s verified account address first (`Training.RecipientUnverified`), then capacity under the [ten-Training limit](#quo-01-publication-limit) (`Training.RecipientCatalogFull`). The distinct capacity code tells the giver which catalog is full. The giver’s email verification is not required for transfer.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-05 | Implemented | ADR 0090, ADR 0015 | `EmailVerificationTest.TransferringToAnUnverifiedRecipient_IsRefusedByTheDomain`, `TrainingTransferDomainServiceTests.TransferAsync_AnUnverifiedRecipient_RefusesBeforeMeasuringTheirCatalog`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientAtTheLimit_AnswersRecipientCatalogFull` |

### XFR-06 Title conflict

Check the title last. A [duplicate title](#trg-02-title-uniqueness) in the recipient’s catalog returns `Training.DuplicateTitle` (409).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-06 | Implemented | ADR 0036 | `TrainingTransferTest.ARecipientWithTheSameTitle_RefusesTheTransfer`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientWithTheSameTitle_AnswersDuplicateTitle`, `TrainingTransferDomainServiceTests.TransferAsync_AFullRecipient_RefusesBeforeAskingTheTitle` |

### XFR-07 Observed draft transfer behavior

The functional register records these observations together and cites no test for the combined entry.

- The giver sees the refusal without details of the recipient’s catalog.
- A complete or incomplete draft can change owners and remains a draft.
- The recipient still needs a free place under [XFR-05](#xfr-05-recipient-verification-and-capacity), even though the draft occupies none under [QUO-02](#quo-02-counted-states).
- The transfer proceeds without asking the recipient for consent.

Whether to retain the capacity check for a draft remains an open business question. The migration preserves the observed behavior.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-07 | Observed | ADR 0036, ADR 0155 | — |

### XFR-08 Withheld Training

After excluding a transfer to self, the domain rejects a withheld Training (`Training.Withheld`, 400) before checking either Trainer’s standing. The sanction stays in the original catalog.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-08 | Implemented | ADR 0151 | `TrainingTransferDomainServiceTests.TransferAsync_AWithheldTraining_AnswersWithheld` |

### XFR-09 Transfer notices

After a transfer, [notify both Trainers](#ntf-08-transfer-recipients). Tell the giver who received the Training and the recipient who gave it. If the other account has disappeared, use “another trainer”. If the Training has disappeared, send neither notice.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-09 | Implemented | ADR 0155 | `TransferNoticeIntegrationEventHandlerTests.Handle_ATransfer_TellsBothTrainers_EachInTheirLanguage`, `TransferNoticeIntegrationEventHandlerTests.Handle_AGiverWithNoAccount_StillTellsTheRecipient_WithoutAName`, `TransferNoticeIntegrationEventHandlerTests.Handle_ATrainingGoneSince_TellsNobody`, `NotificationComposerTests.ATransfer_NamesTheTrainingAndTheOtherTrainer_OrNobodyInTheReadersLanguage`, `TrainingTransferTest.ATransfer_IsToldToBothTrainers_ThroughRealSmtp`, `EmailDeliveryRules.ATransfer_IsToldToTheTrainersByAConsumerThatWritesToThem` |

### XFR-10 API access

Transfer is available only through the [API](#xfr-01-change-of-owner). The site offers no transfer action. The owner confirmed this choice in #398 even after Session replacement supported identifying a Trainer by public page link ([USR-07](../Scheduling/business-rules/trainer-replacement-and-continuity.md#temporary-cover)). The original register cites no test for this entry.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| XFR-10 | Implemented | ADR 0036, #398 | — |

## Permissions

Check the caller’s role, current standing and ownership before revealing a Training. See the [access scenarios](13-acceptance-criteria.md#profiles-and-access).

### OWN-01 Trainer access

The Trainer routes under `/Trainer` and `/Training` require a token identifying a Trainer. An anonymous caller receives 401. A Member without a Trainer profile and an administrator each receive 403.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| OWN-01 | Implemented | ADR 0051, ADR 0126 | `AdministratorTest.AnAdministrator_IsRefusedTheTrainerSurface`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `TrainingLifecycleTest.Create_NoToken_Returns401` |

### OWN-02 Ownership checks

A Trainer may act only on their own Trainings. For another Trainer’s Training, `GET /Training/{id}`, edit, delete, publish, unpublish and transfer return the same 404 as an unknown Training. For a suspended Trainer’s write, [OWN-03](#own-03-suspended-access) takes precedence. See [ownership enforcement](12-technical-architecture.md#trainer-identity-and-access).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| OWN-02 | Implemented | ADR 0028, ADR 0152 | `OwnTrainingsTest.TrainingById_BelongingToAnotherTrainer_IsNotFound`, `TrainingLifecycleTest.Edit_AsNonOwner_Returns404`, `TrainingLifecycleTest.Delete_AsNonOwner_Returns404`, `TrainingLifecycleTest.Unpublish_AsNonOwner_Returns404`, `AuthorizationRules.EveryRequirementOfOwnership_IsAnsweredAsNotFound` |

### OWN-03 Suspended access

A suspended Trainer retains all reads, including profile, standing, reason, the list of their Trainings and individual Trainings. Every write on the Trainer routes, including unpublishing, returns 403 with an empty body. Account erasure remains available under [PRF-12](#prf-12-account-erasure).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| OWN-03 | Implemented | ADR 0053 | `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface`, `SuspendedTrainerTest.ASuspendedTrainer_KeepsEveryRead`, `SuspendedTrainerTest.ASuspendedTrainersUnpublish_IsRefusedToo` |

### OWN-04 Restored access

Reinstatement restores write access immediately with the same token. The Trainer does not need to sign in again.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| OWN-04 | Implemented | ADR 0053 | `SuspendedTrainerTest.AReinstatedTrainer_WritesAgainWithoutSigningInAgain`, `ActiveTrainerAuthorizationHandlerTests.Handle_ATrainerInGoodStanding_GrantsTheRequirement` |

### OWN-05 Account verification

Creating a Training, including a draft, requires a verified account address. `POST /Training` returns 403 until confirmation. Confirmation works with the existing token. Lack of verification alone leaves other actions available, including profile changes, portrait updates and account erasure.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| OWN-05 | Implemented | ADR 0090, ADR 0226, #142 | `TrainingDraftTests.CreateDraftAsync_AnUnverifiedTrainer_IsRefused`, `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp` |

### OWN-06 Administrative access

Administrators and Trainers use separate accounts. An administrator’s token identifies no Trainer. Administrative routes return 403 to Trainers and 401 to anonymous callers.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| OWN-06 | Implemented | ADR 0051, ADR 0054 | `AdministratorTest.ATrainer_IsRefusedTheAdministrativeSurface`, `AdministratorTest.AnAnonymousCaller_IsRefusedTheAdministrativeSurfaceWithUnauthorized`, `AdministratorTest.AnAccountWithNoTrainer_SignsInAndReceivesATokenThatNamesNoTrainer` |

## Sanctions

Suspension applies to a Trainer. Withholding applies to one Training. Compare the [state changes](10-state-machines.md#administrative-actions) and [scenarios](13-acceptance-criteria.md#sanctions-and-administration).

### SAN-01 Suspension reason

An administrator suspends a Trainer through `POST /Administration/trainers/{id}/suspend`. Validate the written reason before touching the Trainer. After trimming it must be nonempty (`Trainer.SuspensionReasonEmpty`) and at most 500 characters (`Trainer.SuspensionReasonTooLong`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-01 | Implemented | ADR 0052 | `SuspensionReasonTests.Create_NothingToSay_IsRefused`, `SuspensionReasonTests.Create_LongerThanTheFieldHolds_IsRefused`, `TrainerSanctionServiceTests.SuspendAsync_AReasonTheDomainRefuses_LeavesTheTrainerActive` |

### SAN-02 Repeated suspension

Suspending an already suspended Trainer returns 409 (`Trainer.AlreadySuspended`) and preserves the first reason. An unknown Trainer returns 404.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-02 | Implemented | ADR 0052 | `ModerationTest.ASecondSuspension_IsRefusedAsAConflict`, `TrainerSanctionServiceTests.SuspendAsync_ATrainerAlreadyUnderSanction_KeepsTheReasonItWasHolding`, `ModerationTest.SuspendingATrainerThatDoesNotExist_AnswersNotFound` |

### SAN-03 Suspension effects

Suspension records the new standing and reason on the Trainer. It leaves every Training unchanged. The Trainer’s entire offer disappears from search, topic counts, Training and Trainer pages, public portraits and contact. Scheduling can no longer select any of the Trainer’s offer. See [DSC-02](#dsc-02-public-visibility) and [DSC-03](#dsc-03-index-updates).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-03 | Implemented | ADR 0050, ADR 0056 | `CatalogSearchTest.ASuspendedTrainersCatalog_LeavesPublicView_AndComesBackWhenTheSanctionIsLifted`, `CatalogTrainerProfileTest.ASuspension_TakesThePageDown_AndAReinstatementBringsItBack`, `TrainingOfferQueryTests.APublishedTrainingOfASuspendedTrainer_IsNotOnOffer`, `TrainingSearchIndexerTests.HideTrainerCatalogAsync_ATrainerReinstatedSince_KeepsTheCatalogInPublicView` |

### SAN-04 Reinstatement

An administrator reinstates a suspended Trainer through `POST /Administration/trainers/{id}/reinstate`. Clear the suspension reason and restore visibility according to each Training’s existing state. A draft stays a draft. Reinstating an active Trainer returns 409 (`Trainer.NotSuspended`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-04 | Implemented | ADR 0050, ADR 0052 | `ModerationTest.ASuspendedTrainer_ComesBackExactlyAsTheyLeft`, `ModerationTest.ReinstatingATrainerNobodySuspended_IsRefusedAsAConflict`, `TrainerStandingTests.TheReason_IsPresentExactlyWhileTheSanctionIs`, `TrainingSearchIndexerTests.ShowTrainerCatalogAsync_ATrainerSuspendedAgainSince_KeepsTheCatalogHidden` |

### SAN-05 Withholding reason

An administrator may withhold a published Training or any draft, including an incomplete one, through `POST /Administration/trainings/{id}/withhold`. This prevents publication. After trimming, the written reason must be nonempty (`Training.WithholdingReasonEmpty`) and at most 500 characters (`Training.WithholdingReasonTooLong`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-05 | Implemented | ADR 0052, ADR 0226 | `TrainingWithholdingTests.Withhold_APublishedTraining_MovesItAndAnnouncesTheReason`, `TrainingWithholdingTests.Withhold_AnAlreadyWithdrawnTraining_IsStillPermitted`, `WithholdingReasonTests.Create_NothingToSay_IsRefused` |

### SAN-06 Repeated withholding

Withholding an already withheld Training returns 409 (`Training.AlreadyWithheld`). An unknown Training returns 404. Rejecting a reason leaves the Training unchanged.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-06 | Implemented | ADR 0052 | `ModerationTest.ASecondWithholding_IsRefusedAsAConflict`, `ModerationTest.WithholdingATrainingThatDoesNotExist_AnswersNotFound`, `TrainingModerationServiceTests.WithholdAsync_AReasonTheDomainRefuses_LeavesTheTrainingOnOffer` |

### SAN-07 Withholding effects

Withholding removes the Training from public view and the index. The list, form and API prevent the owner from publishing, returning it to draft, deleting or transferring it (`Training.Withheld`). [TRG-13](#trg-13-editing-a-withheld-training) allows corrections without lifting the sanction.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-07 | Implemented | ADR 0052, ADR 0151, ADR 0226 | `ModerationTest.AWithheldTraining_IsOneItsOwnerCannotPutBackByEitherDoor`, `TrainingWithholdingTests.PublishAsync_AWithheldTraining_IsRefusedByName`, `TrainingWithholdingTests.Unpublish_AWithheldTraining_IsRefusedToo` |

### SAN-08 Release

An administrator releases a withheld Training through `POST /Administration/trainings/{id}/release`. Release clears the reason and always returns the Training to draft, even if it was previously published. The owner chooses whether to publish again. Releasing a Training that is not withheld returns 409 (`Training.NotWithheld`).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-08 | Implemented | ADR 0052, ADR 0226 | `TrainingWithholdingTests.Release_ATrainingThatWasPublished_StillLandsItAsADraft`, `ModerationTest.AnUnfinishedDraft_WithheldThenReleased_IsADraftAgain`, `ModerationTest.AReleasedTraining_IsTheOwnersToPublishAgain`, `ModerationTest.ReleasingATrainingNobodyWithheld_IsRefusedAsAConflict` |

### SAN-09 Reason lifetime

The Trainer holds a suspension reason only while suspended. The Training holds a withholding reason only while withheld. In each case the owner reads the current reason from the aggregate, independently of event delivery.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-09 | Implemented | ADR 0052, ADR 0033 | `TrainingWithholdingTests.TheReason_IsPresentExactlyWhileTheStateIs`, `TrainerStandingTests.TheReason_IsPresentExactlyWhileTheSanctionIs` |

### SAN-10 Audit history

Log each suspension and withholding with its reason. Also log reinstatements, releases and Trainer name changes. The log is the only history of these actions. See the [audit handlers](12-technical-architecture.md#administrative-audit).

The functional register cites no test for this entry.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| SAN-10 | Implemented | ADR 0052 | — |

## Administration lists

Administrators need to locate Trainers and Trainings even when they have no public offer. See the [list scenarios](13-acceptance-criteria.md#sanctions-and-administration).

### ADL-01 Trainer list

At `GET /Administration/trainers`, administrators see a paged list, newest first. Each row gives the first and last names, contact address, standing and suspension reason. Filter by exact standing (`Active` or `Suspended`) and by a term of at most 100 characters matching a substring of either name or the contact address.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| ADL-01 | Implemented | ADR 0055 | `AdministrationListTest.ASuspendedTrainer_IsFindableByStandingAndByName`, `AdministrationListTest.AStatusNoDomainTypeDeclares_IsRefusedByNamingTheParameter`, `AdministrationListTest.ATermNothingAnswersTo_EmptiesThePageWithoutEmptyingTheEnvelope` |

### ADL-02 Training list

At `GET /Administration/trainings`, administrators see a paged list covering all states, newest first. Each row names the owner and shows the status and withholding reason. Combine a status filter with a title substring search before selecting the page.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| ADL-02 | Implemented | ADR 0055, ADR 0059 | `AdministrationListTest.AWithheldTraining_IsFindableByStateAndCarriesItsReason`, `AdministrationListTest.AWithheldTraining_IsFindableByAWordOfItsTitle_AndTheTwoCriteriaCompose`, `AdministrationListTest.ATrainingRow_NamesItsOwnerRatherThanOnlyIdentifyingThem` |

### ADL-03 Page boundaries

Both lists default to 20 rows per page and allow up to 100. Reject larger sizes. Any page beyond the last, however large its number, is empty and still reports the total.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| ADL-03 | Implemented | ADR 0001, ADR 0029 | `AdministrationListTest.APageBeyondThePublishedMaximum_IsRefusedRatherThanServed`, `PaginationTest.PageSizeBeyondTheCap_IsRejected_NamingTheParameter`, `AdministrationListTest.APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts`, `PaginationTest.APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts` |

### ADL-04 List access

Both lists return 403 to Trainers and 401 to anonymous callers under [OWN-06](#own-06-administrative-access).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| ADL-04 | Implemented | ADR 0051, ADR 0055 | `AdministrationListTest.ATrainer_IsRefusedBothListings`, `AdministrationListTest.AnAnonymousCaller_IsRefusedBothListingsWithUnauthorized` |

## Public catalog

Discovery lets visitors find an offer without exposing private profile data.
See the [discovery scenarios](13-acceptance-criteria.md#public-discovery).

### DSC-01 Anonymous access

The seven anonymous endpoints under `/Catalog/...` allow visitors to search, read facets, open Training and Trainer pages, retrieve portraits and contact a Trainer without a token.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-01 | Implemented | ADR 0059, ADR 0062, ADR 0070, ADR 0074, #124 | `CatalogSearchTest.APublishedTraining_BecomesFindableByAWordOfItsTitle_ToACallerWithNoToken`, `CatalogDetailTest.AnOfferedTraining_IsReadInFullByACallerWithNoToken`, `CatalogTrainerProfileTest.AnOfferingTrainer_IsReadByACallerWithNoToken` |

### DSC-02 Public visibility

A Training is on offer when it is published and its Trainer is active. The list, facets, both detail pages, portraits and contact use the [search index](12-technical-architecture.md#public-visibility). A draft, withheld or hidden Training gives the same 404 as an unknown Training, subject to [index delay](#dsc-03-index-updates).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-02 | Implemented | ADR 0050, ADR 0056, ADR 0059, ADR 0062 | `CatalogDetailTest.AWithheldTraining_AnswersTheSameNothingAsOneThatNeverExisted`, `CatalogDetailQueryTests.FindOfferedAsync_AnEntryWhoseTrainerIsHidden_AnswersNothing`, `TrainingSearchQueryTests.SearchAsync_AWithdrawnTraining_DoesNotOfferIt`, `TrainingSearchIndexerTests.RemoveAsync_ATrainingPublishedAgainSince_KeepsItInTheCatalog`, `TrainingSearchIndexerTests.HideTrainerCatalogAsync_ATrainerReinstatedSince_KeepsTheCatalogInPublicView` |

### DSC-03 Index updates

The index follows committed changes asynchronously ([FCT-01](12-technical-architecture.md#fct-01-search-index-consumers)). While it catches up after [a return to draft](#sta-09-save-and-change-status), a visitor may briefly see the Training with the changes saved in that action. If its description, prerequisites or acquired skills are gone, the detail page immediately returns 404. A stale reference that cannot be resolved yields no result. After delivery, the index reflects current state regardless of delivery order or repetitions.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-03 | Implemented | ADR 0059, ADR 0024, ADR 0025, ADR 0226 | `CatalogDetailQueryTests.FindOfferedAsync_AStaleEntryOfATrainingThatLostAText_AnswersNothing`, `CatalogDetailQueryTests.FindOfferedAsync_ATrainingTheIndexDoesNotHold_AnswersNothing`, `CatalogSearchTest.AWithdrawalDeliveredDuringAnIndexing_StillLeavesTheCatalog`, `CatalogSearchTest.ASuspensionDeliveredDuringAnIndexing_StillHidesTheCatalog`, `CatalogSearchTest.AnIndexingInProgress_MakesTheNextOneWait_AndKeepsNoVisitorWaiting` |

### DSC-04 Search terms

Accept up to 100 characters and return 400 above that limit. Split the term into words of letters and digits, discard words shorter than two characters, ignore case and keep the first ten distinct words. The index also limits each title to ten words. Each query word must prefix at least one indexed title word. With no usable words, the term leaves the entire public catalog eligible.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-04 | Implemented | ADR 0059 | `TrainingSearchQueryTests.SearchAsync_TwoWords_AnswersOnlyWhatMatchesBoth`, `TrainingSearchQueryTests.SearchAsync_APrefix_AnswersTheWordsThatStartWithIt`, `SearchTermsTests.Of_MoreWordsThanTheBound_KeepsTheFirstTen` |

### DSC-05 Search scope

Search only the title. Preserve accents in both the term and the title.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-05 | Implemented | ADR 0059 | `TrainingSearchIndexerTests.IndexAsync_APublishedTraining_WritesItWithTheWordsOfItsTitle`, `SearchTermsTests.Of_PunctuationAndAccents_SeparatesOnTheFirstAndKeepsTheSecond` |

### DSC-06 Topic filters

Repeat `topic` to select several topics. Include a Training once if it matches any selected topic and the search term. An unknown or incorrectly capitalized [topic](#trg-06-accepted-topics) returns 400 even alongside valid choices.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-06 | Implemented | ADR 0069, ADR 0080, #119, #132 | `CatalogSearchTest.TwoShelves_AnswerTheirUnion_ToACallerWithNoToken`, `TrainingSearchQueryTests.SearchAsync_TwoShelvesAndATerm_NarrowsByTheTermAcrossBoth`, `CatalogSearchTest.AnUnknownTopicAmongKnownOnes_IsRefusedAtTheDoor` |

### DSC-07 Result order

Default to `Newest`, ordered by first publication time. Creation and later republication do not determine the position. `Title` sorts alphabetically. Both orders break ties by Training identifier for stable paging. Order names ignore case. Unknown orders return 400.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-07 | Implemented | ADR 0071, ADR 0074, ADR 0226, #121, #124, #492 | `TrainingDraftTests.PublishAsync_ATrainingAlreadyPublishedOnce_KeepsItsFirstDate`, `TrainingDraftRules.EveryPublication_KeepsTheDateOfTheFirst`, `CatalogSearchTest.ADraft_IsFoundByNobody_AndTakesItsPlaceFromItsFirstPublication`, `TrainingSearchQueryTests.SearchAsync_ADraftPublishedLongAfterItWasStarted_IsAsNewAsItsPublication`, `TrainingSearchQueryTests.SearchAsync_ATrainingPublishedAgain_KeepsThePlaceOfItsFirstPublication`, `DraftsMigrationTest.TheDraftsMigration_OnTrainingsStoredBefore_MakesDraftsOfTheUnpublished_AndDatesThemAll`, `CatalogSearchTest.TheBareCatalog_AnswersTheYoungestTrainingFirst_ToACallerWithNoToken`, `CatalogSearchMappingsTests.ToOrder_ANamedOrder_AnswersItWhateverTheCasing`, `TrainingSearchQueryTests.SearchAsync_TheNewestOrderWithTiedAges_BreaksTheTieByIdentifier` |

### DSC-08 Pagination

Each result contains only the Training identifier, Trainer identifier and title. Pages default to 20 results and allow up to 100. Refuse larger sizes. Any page beyond the last is empty and still reports the total, however large the page number.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-08 | Implemented | ADR 0001, ADR 0029 | `CatalogSearchTest.APageSizeBeyondTheCap_IsRefusedRatherThanSilentlyNarrowed`, `CatalogSearchTest.ASearchWithNoPagingAtAll_AnswersTheDefaultPage`, `CatalogSearchTest.APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts` |

### DSC-09 Topic counts

At `GET /Catalog/topics?term=`, count the offered Trainings matching the term in each topic. List topics alphabetically and omit those with no matches.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-09 | Implemented | ADR 0069, ADR 0080 | `CatalogSearchTest.TheCatalogsFacets_CountWhatTheTermLeavesStanding`, `TrainingSearchQueryTests.FacetsAsync_ATopicNothingOfferedDeclares_IsAbsentRatherThanZero`, `TrainingSearchQueryTests.FacetsAsync_SeveralShelves_AnswersThemAlphabetically` |

### DSC-10 Training page

For an offered Training, `GET /Catalog/trainings/{id}` shows the title, topics, description, prerequisites, acquired skills and any [indicative price](#trg-09-vat-rounding) with its base amount, VAT rate and total. Show the Trainer identifier and current name, read live so a rename appears immediately. Show the [eligible portrait](#dsc-12-public-portrait-access) and never disclose the contact address. The page also displays [Participant reviews of the Training](../Scheduling/business-rules/public-reviews-and-moderation.md#public-ratings-and-comments) under ENR-125.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-10 | Implemented | ADR 0062, ADR 0070, ADR 0125, ADR 0223 | `CatalogDetailTest.AnOfferedTraining_IsReadInFullByACallerWithNoToken`, `CatalogDetailQueryTests.FindOfferedAsync_AfterARename_AnswersTheNameAsItIsNow`, `AnonymousAccessRules.NoCatalogContract_CarriesAPrivateMember` |

### DSC-11 Trainer page

At `GET /Catalog/trainers/{id}`, show the Trainer’s first name, last name, bio, [eligible portrait](#dsc-12-public-portrait-access) and offered Trainings in alphabetical order. The page also displays [Participant reviews of the Trainer](../Scheduling/business-rules/public-reviews-and-moderation.md#public-ratings-and-comments) under ENR-125. A suspended Trainer or one with only draft or withheld Trainings has no offer. Any Trainer with no offer returns the same 404 as an unknown Trainer.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-11 | Implemented | ADR 0070, ADR 0223, #120 | `CatalogTrainerProfileTest.TheOfferedList_IsAlphabeticalAndOnlyWhatIsOnOffer`, `CatalogTrainerProfileTest.ATrainerWithNothingOnOffer_AnswersTheSameNothingAsNobody`, `CatalogDetailQueryTests.FindOfferedTrainerAsync_ATrainerWhoSaysNothing_AnswersANullBio` |

### DSC-12 Public portrait access

A visitor may retrieve a [sanitized portrait](#por-08-public-eligibility) only through an offered Training or a Trainer with an offer, using the current photo identity. After [replacement](#por-07-replacement-and-removal), the old address stops resolving. Withholding a Trainer’s only Training makes the portrait unreachable through the public catalog.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| DSC-12 | Implemented | ADR 0062, ADR 0063, ADR 0070 | `CatalogDetailTest.AWithheldTraining_MakesItsOwnersPortraitUnreachable`, `CatalogDetailTest.APhotoTheOwnerDoesNotHave_AnswersNothing`, `CatalogTrainerProfileTest.AnOfferingTrainersPortrait_IsServedToACallerWithNoToken` |

## Visitor contact

Visitors can reach a Trainer without disclosure of the Trainer’s email address. See [contact scenarios](13-acceptance-criteria.md#contact-and-notices).

### CON-01 Private contact

A visitor uses `POST /Catalog/trainers/{id}/contact` without learning the Trainer’s address. The API accepts the message as a fact (202). Delivery happens later by email to the Trainer’s contact address with the visitor’s address as `Reply-To`.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-01 | Implemented | ADR 0082, #133 | `ContactTrainerTest.ContactingAnOfferedTrainer_DeliversToTheContactAddress_ThroughRealSmtp`, `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_AKnownTrainer_SendsToTheContactAddressWithReplyToTheVisitor`, `CatalogApplicationServiceTests.ContactAsync_AnOfferedTrainer_PublishesTheFactAsWrittenAndCommits` |

### CON-02 Unavailable Trainer

If the Trainer is unknown, suspended or has nothing on offer, return 404 and publish no contact fact. Apply the same [visibility rule](#dsc-11-trainer-page) as the public profile.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-02 | Implemented | ADR 0082 | `ContactTrainerTest.ATrainerTheCatalogWillNotShow_CannotBeWrittenTo`, `CatalogApplicationServiceTests.ContactAsync_ATrainerTheCatalogWillNotShow_AnswersNotFoundAndPublishesNothing` |

### CON-03 Message fields

Both application styles use `TrainerContact.AdmitAsync`. Require a first and last name of 1–100 characters each, an email address of 1–320 characters accepted by the domain (`Trainer.InvalidEmail`, 400) and a message of 10–2,000 characters. An optional Training must be on offer from this Trainer or the request returns 404.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-03 | Implemented | ADR 0082, ADR 0153 | `ContactTrainerTest.AMessage_FromAnAddressNoMailboxHas_OrAboutAColleaguesTraining_IsRefused`, `CatalogApplicationServiceTests.ContactAsync_AnAddressTheDomainRefuses_AnswersItAndPublishesNothing`, `ContactTrainerCommandHandlerTests.Handle_ATrainingOfAnotherTrainer_AnswersNotFoundAndPublishesNothing`, `CatalogDoorRules.EveryMessageToATrainer_IsAdmittedByTheCatalogsOneRule`, `ContactTrainerDialogTests.WritingAMessageShorterThanTheFloor_RefusesItAndNamesTheFloor` |

### CON-04 Honeypot

When an otherwise valid request fills the `Website` honeypot (up to 200 characters), return the same 202 as for a real message and send nothing.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-04 | Implemented | ADR 0082 | `ContactTrainerTest.TheHoneypotFilled_IsAnsweredLikeAnyOtherMessage_AndNothingEverLeaves`, `CatalogApplicationServiceTests.ContactAsync_TheHoneypotFilled_AnswersSuccessAndTouchesNothing` |

### CON-05 Rate limits

The API accepts at most 20 messages per minute per Trainer identifier across all senders. Further requests return 429 without queuing. The browser backend (BFF) also limits each visitor IP address to five messages per minute.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-05 | Implemented | ADR 0082 | `ContactTrainerTest.TheWindowOnOneTrainer_ClosesAgainstTheFlood_AndForNobodyElse`, `ContactTrainerTest.TheWindowOnOneTrainer_CountsEveryMessage_ByTheTrainersIdentifier`, `BffTests.A_visitors_sixth_contact_in_a_minute_is_refused_at_this_door` |

### CON-06 Visitor challenge

When configured, the BFF requires a Cloudflare Turnstile token before forwarding the message. A missing or rejected token returns 403. With no key pair configured, the BFF forwards without a challenge. The API receives no challenge information.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-06 | Implemented | ADR 0083 | `BffTests.A_contact_message_with_no_token_is_refused_without_asking_cloudflare`, `BffTests.A_contact_message_with_a_genuine_token_reaches_the_api_and_never_the_proxy`, `BffTests.With_no_key_pair_a_contact_message_is_forwarded_without_a_token` |

### CON-07 Delivery checks

Name the Training in the email only if it is still on offer at delivery. Otherwise deliver the message without naming it. If the Trainer has been erased, skip delivery and log the outcome.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| CON-07 | Implemented | ADR 0082 | `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_TheTrainingStillOffered_HandsItsTitleToTheComposer`, `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_ATrainingWithdrawnSince_StillCarriesTheMessageWithoutNamingIt`, `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_ATrainerWhoNoLongerExists_SendsNothing` |

## Notices

An outbox consumer sends these emails after commit. `INotificationComposer` uses the recipient’s language, read alongside the address (ADR 0091). See [delivery scenarios](13-acceptance-criteria.md#contact-and-notices).

### NTF-01 Welcome

When a Member becomes a Trainer, send a welcome email to the new Trainer’s contact address in the account language.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-01 | Implemented | ADR 0126, ADR 0091, ADR 0158 | `EmailTest.RegisteringATrainer_DeliversTheWelcomeEmail_ThroughRealSmtp`, `SendWelcomeEmailWhenTrainerCreatedIntegrationEventHandlerTests.Handle_SendsTheWelcomeEmail_ToTheCreatedTrainer`, `EmailTest.TheWelcome_IsWrittenInTheLanguageTheAccountRecorded` |

### NTF-02 Contact address change

When the contact address changes, warn the previous contact address and name the new one.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-02 | Implemented | ADR 0091 | `EmailTest.ChangingTheContactEmail_WarnsTheAddressThatLostIt`, `NotifyPreviousAddressWhenTrainerContactEmailChangedIntegrationEventHandlerTests.Handle_WarnsTheOldAddress_AndNamesTheNewOne` |

### NTF-03 Suspension

Send the suspension reason to the Trainer’s account address in the account language. The [contact address](#prf-06-contact-and-sign-in-addresses) is separate.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-03 | Implemented | ADR 0053, ADR 0056, ADR 0091 | `AdministrativeNoticeTest.SuspendingATrainer_SendsTheReason_ToTheAccountRatherThanTheContactAddress`, `AdministrativeNoticeTest.SuspendingARussianSpeakingTrainer_WritesToThemInRussian`, `SanctionNoticeIntegrationEventHandlerTests.Handle_ASuspension_SendsTheReasonToTheAccountAddress` |

### NTF-04 Reinstatement

Notify the same Trainer account when reinstatement ends the suspension.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-04 | Implemented | ADR 0056 | `AdministrativeNoticeTest.ReinstatingATrainer_TellsTheSameAccount_TheSanctionIsOver`, `SanctionNoticeIntegrationEventHandlerTests.Handle_AReinstatement_TellsTheAccountTheSanctionIsOver` |

### NTF-05 Withholding

Tell the owner’s account which Training was withheld and why.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-05 | Implemented | ADR 0052 | `AdministrativeNoticeTest.WithholdingATraining_NamesItAndItsReason_ToItsOwner`, `SanctionNoticeIntegrationEventHandlerTests.Handle_AWithholding_NamesTheTrainingAndItsReason` |

### NTF-06 Release

Releasing a withheld Training sends no notification.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-06 | Implemented | ADR 0052 | `AdministrativeNoticeTest.ReleasingATraining_NotifiesNobody` |

### NTF-07 Missing account

If the account for a sanction notice cannot be found, skip and log the notice. Do not retry it as a failure. The original register gives no decision source for this entry.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-07 | Implemented | — | `SanctionNoticeIntegrationEventHandlerTests.Handle_AnAccountTheQueryCannotFind_SendsNothingAndDoesNotThrow` |

### NTF-08 Transfer recipients

Send each Trainer a [transfer notice](#xfr-09-transfer-notices) at their own account address in their own language. XFR-09 defines the content and exceptions.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| NTF-08 | Implemented | ADR 0155 | `TrainingTransferTest.ATransfer_IsToldToBothTrainers_ThroughRealSmtp` |
