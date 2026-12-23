# Catalog — business rules

This page holds what the business asked of the Catalog, rule by rule, and says for each one whether
master does it and what proves it: trainers and their profile, trainings and their life, the public
catalog, contacting a trainer, and the sanctions the administration takes. Accounts, sign-in and
erasure are in [Identity & Access](identity-and-access-rules.md); sessions and enrollments in
[Scheduling](scheduling-rules.md). The records under [`docs/adr/`](../adr/README.md) say how the
system is built; this page says what it does.

A rule keeps its identifier for life, so a rule met in a pull request, a test or a conversation can
always be found here. A rule the business abandons keeps its row, struck through.

**Statuses.** Each says what master does, not what was hoped:

- **Implemented**: the code does it, and a use case reaches it.
- **Domain only**: the aggregate does it, but no use case or endpoint triggers it yet.
- **Decided**: the business agreed on it; nothing builds it yet.
- **Observed**: what the code does, with no business decision behind it.
- **Known gap**: the product differs from a decided rule, on purpose, for now.
- **Open (OPEN-nn)**: it waits for a decision, listed under [Open questions](#open-questions).
- **Withdrawn**: abandoned by a decision; the row says what replaced it.

**Evidence.** *Source* names the records (`ADR 0127`) and the pull requests (`#179`) that decided or
built a rule. *Tests* names the tests that prove it, as `ClassName.MethodName`; a test of the
TestKit runs against both hosts. Two architecture rules hold this page to the code: every cited test
exists, and every cited record exists ([ADR 0134](../adr/0134-hold-the-functional-rules-to-the-code.md)).
Whether a status is true, and whether a test proves what its row says, is a reviewer's call: a
change that alters a business rule changes its row in the same commit.

## Overview

The Catalog is the core of the product:
- A trainer keeps a professional profile and describes the trainings they teach.
- Anybody can browse what is on offer and write to a trainer without learning their address.
- The administration can sanction a trainer or a training.

A training here has no date, no session, no seat and no price anybody pays. It may only suggest an indicative price, which a new session starts from (ADR 0124, ADR 0125). Scheduling turns a training into sessions; this page stops where Scheduling starts. The model is in [Bounded contexts](../strategic-design/bounded-contexts.md#context--training-catalog) and in the README of the Catalog domain.

Who acts:

- **Visitor**: anybody, signed in or not.
  - Searches the catalog by words of a title and browses it by topic ("shelves").
  - Orders it newest first (default) or by title.
  - Reads an offered training's page and its trainer's page, and sees portraits.
  - Writes to an offering trainer through a form, protected by a Turnstile challenge at the BFF, a honeypot and two rate windows.
  - Never learns a trainer's contact address (ADR 0062, ADR 0070, ADR 0082, ADR 0083).
- **Member**: an account opened by registration (ADR 0126).
  - May become a trainer once, giving a first name, a last name and a contact address (`POST /Auth/become-trainer`).
  - Proving the email address is not required to become a trainer, only to create a training (ADR 0090).
- **Trainer**: a member who became one.
  - Edits their profile (name, contact address, bio), and publishes or removes a portrait.
  - Creates trainings, but only once their account's address is verified.
  - Edits, publishes, unpublishes, deletes and transfers their own trainings, and reads their own list and their standing.
  - A suspended trainer keeps trainer reads, member access and four account writes (erase the account, request verification, choose a language and change the password). Trainer writes return 403 (SUS-03, SUS-05).
  - An active trainer reading or writing somebody else's training gets 404 (OWN-02, ADR 0152).
- **Administrator**: an account with the `Administrator` role, never a trainer (ADR 0051).
  - Suspends and reinstates a trainer, and withholds and releases a training, always with a written reason for a sanction.
  - Lists trainers and trainings, filtered by state and by a term (ADR 0052, ADR 0054, ADR 0055).
  - Never removes a trainer: erasure is the account's own act (ADR 0085).
  - The same surface also reads and requeues the outbox's poisoned messages. That is operations, not Catalog business (ADR 0061).
- **The system** (ADR 0002, ADR 0024, ADR 0034):
  - Domain-event handlers inside the save: cascade deletion of a departing trainer's trainings, audit logs, staging of facts.
  - Outbox consumers after the commit: search index upkeep, portrait clean-up, notices by email, delivery of a visitor's message.

### A training's life

`TrainingStatus` is `Published`, `Unpublished` or `Withheld` (a closed class, not an enum). There is no `Draft`: creation takes every required field at once. "On offer" (visible to the public) is not a status. It is composed as `Published` **and** the owner `Active`, and never stored on the training (ADR 0050).

| Stage | How the code says it | What moves the training there |
|---|---|---|
| Published (born) | `TrainingStatus.Published` | `Training.CreateAsync` by its owner: an active trainer, account verified, quota not full, title free for that trainer. A training is born published and indexed at once. |
| Unpublished by its owner | `TrainingStatus.Unpublished` | `Training.Unpublish` by the owner, from `Published`. Keeps its title (still taken) and frees its place in the quota. Also where `Release` lands. |
| Published again | `TrainingStatus.Published` | `Training.PublishAsync` by the owner, from `Unpublished`: active owner, quota not full. |
| Withheld (kept back by the administration) | `TrainingStatus.Withheld` + `WithholdingReason` | `Training.Withhold(reason)` by an administrator, from `Published` or `Unpublished`. The owner can neither publish nor unpublish it; it keeps its place in the quota. |
| Released | `TrainingStatus.Unpublished`, reason cleared | `Training.Release` by an administrator. Never back to `Published`: publishing again is the owner's call. |
| Hidden with its owner | Status unchanged; owner `TrainerStatus.Suspended` | Suspending the trainer. Nothing is written on the training; reinstating shows exactly what was published before. |
| Transferred | `Training.TrainerId` changes; status unchanged | `TrainingTransferDomainService.TransferAsync` changes the owner of a published or unpublished training. A withheld training cannot be transferred (ADR 0151). |
| Deleted | Row removed; `TrainingDeletedDomainEvent` | `Training.MarkForDeletion` allows the owner to delete only an `Unpublished` training (`DELETE /Training/{id}`). Account erasure uses `Training.EraseWithItsTrainer` in any state (ADR 0151). |

### A trainer's life

| Stage | How the code says it | What moves the trainer there |
|---|---|---|
| Active (born) | `TrainerStatus.Active` | `Trainer.Create`, through `POST /Auth/become-trainer` by a member who is not yet a trainer (one trainer per account). |
| Suspended | `TrainerStatus.Suspended` + `SuspensionReason` | `Trainer.Suspend(reason)` by an administrator. Their whole catalog leaves public view; their writes are refused; their Scheduling sessions are withdrawn (Scheduling INT-06). |
| Reinstated | `TrainerStatus.Active`, reason cleared | `Trainer.Reinstate` by an administrator. The catalog comes back exactly as it was; canceled sessions do not (Scheduling INT-07). |
| Erased | Row removed; `TrainerDeletedDomainEvent` | `Trainer.MarkForDeletion` when the member erases their own account (`POST /Auth/erase-account`, password required). Takes every training and the portrait with it. Final. |

### What the Catalog does not do (yet)

All verified in the code:

- No draft of a training and no review before publication: a training is born `Published`.
- No date, session, capacity or seat price on a training: only an optional indicative price (ADR 0124).
- No appeal, no review loop and no notice to the administration when a sanctioned trainer or training changes. A suspended trainer cannot edit anyway (ADR 0053).
- No notice when a training is released (`AdministrativeNoticeTest.ReleasingATraining_NotifiesNobody`), published, unpublished or deleted. A transfer does notify both trainers (NTF-08, ADR 0155).
- No removal of a trainer by the administration (ADR 0085), and no `DELETE /Trainer` route (`TrainerProfileTest.Delete_IsNotExposed_OnAnyRoute`).
- No full-text search. The term matches words of the title only, by prefix; description, prerequisites, skills and the trainer's name are not searched (`TrainingSearchIndexer.cs` indexes `SearchTerms.Of(document.Title)` and topics only). No accent folding (`SearchTermsTests.Of_PunctuationAndAccents_SeparatesOnTheFirstAndKeepsTheSecond`).
- No filter by price, by trainer or by date in the public catalog, and no list of trainers.
- No history of a training's content or of sanctions. A released training's reason and a reinstated trainer's reason are cleared; only log lines record them (`AuditWhen*DomainEventHandler`).
- No notice to visitors or to Scheduling participants from the Catalog itself; Scheduling tells its own participants.

### Glossary

| Term | Meaning |
|---|---|
| Trainer | A member's professional profile, opened by choice; not an account: `Trainer` (aggregate root), named by `TrainerId`, tied to one account by `UserId` (unique). |
| Name | A trainer's first and last name, each 2 to 50 characters once trimmed: `Name`. |
| Contact address | Where a trainer wants to be written to; not the login, not unique: `Trainer.ContactEmail`, an `Email`. |
| Bio | What a trainer says of themselves, optional, at most 500 characters: `Bio`. |
| Portrait | The photo a trainer publishes, PNG, JPEG or WebP, at most 5 MiB, stripped of metadata before it is stored: `TrainerPhoto`, named by `PhotoId`; bytes through `ITrainerPhotoStore`. |
| Standing | Whether a trainer is in good standing or under sanction: `TrainerStatus` (`Active`, `Suspended`). |
| Suspension reason | The administration's written reason for a suspension, 1 to 500 characters: `SuspensionReason`. |
| Training | A catalog entry a trainer offers; not a scheduled event: `Training` (aggregate root), named by `TrainingId`. |
| Title | What a training is called, 5 to 100 characters, unique per trainer, compared without regard to case: `TrainingTitle`. |
| Description, prerequisites, acquired skills | What the training covers, needs and gives, each required and at most 500 characters: `TrainingDescription`, `TrainingPrerequisites`, `AcquiredSkills`. |
| Topic (shelf) | A subject from a closed set of sixteen a training is filed under: `Topic`. |
| Indicative price | What a training usually costs as its trainer suggests it, excluding VAT, with a Belgian VAT rate; never what a participant pays: `IndicativePrice`. |
| Training status | `Published`, `Unpublished` (unpublished by its owner), `Withheld` (kept back by the administration): `TrainingStatus`. |
| Withholding reason | The administration's written reason for withholding a training, 1 to 500 characters: `WithholdingReason`. |
| On offer | Visible to the public: `Published` and its trainer `Active`. Composed, never stored: search index flags `IsPublished` and `IsTrainerHidden`; for Scheduling, `ITrainingOfferQuery`. |
| Quota | A trainer with ten or more published and withheld trainings in total cannot create, republish or receive a training (QUO-01–03). See `Training.MaximumPerTrainer`, `TrainingCountsTowardTheQuotaSpecification` and `ITrainingCounter`. |
| Transfer | Handing a training to another trainer: `TrainingTransferDomainService`. |
| Verified | The trainer's account has confirmed its email address: `ITrainerVerification` (reads Identity's `EmailConfirmed`). |
| Search index | The read model of what a visitor may see: `TrainingSearchEntry` (title, owner, age, `IsPublished`, `IsTrainerHidden`), with its words (`TrainingSearchTerm`) and topics (`TrainingSearchTopic`). |
| Facet | How many offered trainings a topic holds, for the term typed: `TopicFacetDto`. |
| Order | `Newest` (default) or `Title`: `CatalogOrder`. |
| Contact message | A visitor's message to an offering trainer, carried as a fact and emailed to the contact address: `TrainerContactedIntegrationEvent`. |
| Fact | What the Catalog publishes after a commit through its outbox: `TrainerCreated`, `TrainerContactEmailChanged`, `TrainerSuspended`, `TrainerReinstated`, `TrainerDeleted`, `TrainerContacted`, `TrainingCreated`, `TrainingEdited`, `TrainingPublished`, `TrainingUnpublished`, `TrainingWithheld`, `TrainingTransferred`, `TrainingDeleted` (each `...IntegrationEvent`). |
| Notice | An email the Catalog's facts cause, composed by `INotificationComposer` in the recipient's language: `Welcome`, `ContactEmailChanged`, `Suspension`, `Reinstatement`, `Withholding`, `ContactMessage`. |

## Rules

### 1. Trainer: becoming one, profile, erasure (PRF)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| PRF-01 | Registering opens a member, never a trainer; a member becomes a trainer by choice through `POST /Auth/become-trainer`, giving a first name, a last name and a contact address (no bio). The answer is 201 with `Location: /Trainer/me` and a new token naming the trainer. | Implemented | ADR 0126, #178 | `AuthTest.Register_CreatesNoTrainer`, `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo`, `AuthTest.BecomingATrainer_WithoutABio_AnswersANullBio` |
| PRF-02 | An account offers trainings once: a second request answers 409, also when two requests race (unique index on `UserId`). | Implemented | ADR 0126 | `MemberTest.AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo` |
| PRF-03 | An administrator cannot become a trainer, and an anonymous caller cannot either. | Implemented | ADR 0051, ADR 0126 | `MemberTest.AnAdministrator_CannotBecomeATrainer`, `MemberTest.AnAnonymousCaller_CannotBecomeATrainer` |
| PRF-04 | HTTP checks each name for 2 to 50 characters before trimming. The domain applies the same bounds after trimming and reports both refusals together (`Trainer.InvalidFirstname`, `Trainer.InvalidLastname`). | Implemented | — | `NameTests.Create_BothNamesTooShort_ReturnsFailureWithTwoErrors`, `NameTests.Create_FirstnameTooLong_ReturnsFailure`, `NameTests.Create_SurroundingWhitespace_StoresTheTrimmedName` |
| PRF-05 | The contact address must be a valid email address of at most 320 characters (`Trainer.InvalidEmail`, checked by the `EmailValidation` package); it is not trimmed or lower-cased, and its comparison is exact. | Implemented | ADR 0043, ADR 0153 | `EmailTests.Create_LongerThanAnyMailbox_IsRefused`, `EmailTests.Create_InvalidFormat_ReturnsFailure`, `EmailTests.Create_WhitespaceOnly_ReturnsFailure`, `ErrorFormatTest.MalformedEmail_IsRefusedByTheDomain_WithTheSameCodeOnBothHosts` |
| PRF-06 | The contact address is not the login and carries no uniqueness rule: two trainers may share one, and changing it leaves the account's email untouched. | Implemented | ADR 0126 | `TrainerProfileTest.EditMe_ChangedContactEmail_LeavesTheAccountLoginUntouched` |
| PRF-07 | A bio is optional. HTTP caps the raw input at 500 characters. The domain rejects a trimmed value that is blank (`Trainer.BioEmpty`) or longer than 500 characters (`Trainer.BioExceeds500Characters`). | Implemented | — | `BioTests.Create_WhitespaceOnlyBio_ReturnsFailure`, `BioTests.Create_ExceedsMaxLength_ReturnsFailure`, `TrainerProfileFactoryTests.Create_NullBio_IsValidAndYieldsNoBio` |
| PRF-08 | The profile is edited as a whole (`PUT /Trainer/me`): name, contact address and bio together; a bio left out clears the existing one. Every invalid field is reported at once. | Implemented | ADR 0130 | `TrainerTests.Edit_NullBio_ClearsTheExistingBio`, `TrainerProfileFactoryTests.Create_SeveralInvalidInputs_ReportsThemAllAtOnce`, `TrainerProfileTest.EditMe_Authenticated_Returns200WithUpdatedProfile` |
| PRF-09 | Editing the profile requires the version read (`If-Match`): without it 428, with a stale one 412 and the first edit is kept. | Implemented | ADR 0010 | `TrainerProfileTest.EditMe_WithoutIfMatch_Returns428`, `TrainerProfileTest.EditMe_WithStaleIfMatch_Returns412AndKeepsTheFirstEdit` |
| PRF-10 | Changing only the bio raises no event. A changed name raises `TrainerNameChangedDomainEvent` (logged only), a changed contact address raises `TrainerContactEmailChangedDomainEvent` (published, NTF-02); an edit that changes nothing raises nothing. | Implemented | ADR 0002 | `TrainerTests.Edit_ChangedName_RaisesNameChangedEventCarryingOldAndNewNames`, `TrainerTests.Edit_ChangedContactEmail_RaisesContactEmailChangedEventCarryingOldAndNewAddresses`, `TrainerTests.Edit_UnchangedValues_RaisesNoEvent` |
| PRF-11 | A trainer reads their own profile (`GET /Trainer/me`), with their standing, the suspension reason while it lasts, and whether their account's address is verified. | Implemented | ADR 0053, ADR 0057, ADR 0090 | `SuspendedTrainerTest.ASuspendedTrainer_ReadsTheirStandingAndItsReason`, `ConditionalRequestTest.GetMe_Authenticated_Returns200WithETag` |
| PRF-12 | A trainer is erased only with their account, by the member themself (`POST /Auth/erase-account`, current password required); a suspended trainer keeps this write (SUS-03). The administration has no way to remove a trainer, and no route deletes a trainer directly. | Implemented | ADR 0085, ADR 0053, #136 | `AccountErasureTest.ASuspendedTrainer_MayStillEraseTheirAccount`, `AccountErasureTest.TheWrongPassword_IsRefusedOnItsField_AndErasesNothing`, `TrainerProfileTest.Delete_IsNotExposed_OnAnyRoute` |
| PRF-13 | A trainer never disappears alone: erasing them deletes every training they own in the same commit, each training announcing its own deletion (so it leaves the index and Scheduling hears it). | Implemented | ADR 0050, ADR 0085, ADR 0118 | `DomainEventPipelineTest.DeletingATrainer_RemovesTheirTrainings_WithinTheSameCommit`, `DomainEventPipelineTest.DeletingATrainer_AnnouncesEveryTrainingItTakesWithIt`, `AccountErasureTest.AnErasedTrainersCatalog_LeavesPublicView` |
| PRF-14 | The erased trainer's portrait bytes are deleted after the commit, by a consumer of `TrainerDeletedIntegrationEvent`, which carries the photo's identity. | Implemented | ADR 0021, ADR 0085 | `AccountErasureTest.TheErasedPortrait_LeavesTheObjectStore`, `RemovePortraitWhenTrainerDeletedIntegrationEventHandlerTests.Handle_DeletesTheBytesTheFactNames`, `RemovePortraitWhenTrainerDeletedIntegrationEventHandlerTests.Handle_ATrainerWhoHadNoPortrait_DeletesNothing` |

### 2. Portrait (POR)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| POR-01 | A portrait cannot be empty (`Trainer.PhotoEmpty`). | Implemented | ADR 0021 | `TrainerPhotoTests.Vet_NoBytes_RefusesTheUpload`, `TrainerPhotoTests.Create_NoBytes_ReturnsFailure` |
| POR-02 | A portrait is at most 5 MiB (5,242,880 bytes) (`Trainer.PhotoTooLarge`). A request body over 5 MiB + 8 KiB is not read at all and answers 400 (not 413). | Implemented | ADR 0021 | `TrainerPhotoTests.Vet_OneBytePastTheLimit_RefusesTheUpload`, `PhotoTest.Upload_PastTheAggregatesLimit_IsRefusedWithItsOwnCode`, `PhotoTest.Upload_PastTheRequestsLimit_IsRefusedRatherThanRead` |
| POR-03 | Only PNG, JPEG and WebP are accepted, recognized by the bytes' signature, not by the name or the declared type alone; anything else (SVG, GIF, a RIFF that is not WebP, a truncated signature, no declared type) is `Trainer.PhotoFormatNotSupported`. | Implemented | ADR 0021 | `TrainerPhotoTests.Vet_Svg_RefusesTheUpload`, `TrainerPhotoTests.Create_RiffContainerThatIsNotWebp_ReturnsFailure`, `PhotoTest.Upload_FormatThisApiDoesNotPublish_IsRefused` |
| POR-04 | The declared media type must match the bytes (`Trainer.PhotoContentMismatch`, distinct from the format refusal: the file is fine, the `Content-Type` is wrong). Case and parameters (`; charset=...`) of the declared type are ignored. | Implemented | ADR 0015, ADR 0021 | `TrainerPhotoTests.Vet_JpegDeclaredAsPng_RefusesTheUpload`, `TrainerPhotoTests.Create_MediaTypeCarryingAParameter_ReturnsSuccess`, `PhotoTest.Upload_BytesDisagreeingWithTheDeclaredType_IsRefused` |
| POR-05 | Bytes that carry a supported signature but do not decode as an image are refused (`Trainer.PhotoUnreadable`, "your file is damaged"). | Implemented | ADR 0063, #111 | `SkiaSharpPhotoSanitizerTests.Sanitize_BytesThatCarryASignatureAndDoNotDecode_AreRefusedByTheirOwnCode` |
| POR-06 | Before it is stored, a portrait is decoded and re-encoded: all metadata (EXIF, GPS...) is stripped, a sideways photo is turned upright, and an image larger than 1,024 pixels on its longest side is scaled down keeping its ratio. The aggregate records when it was stripped (`SanitizedOnUtc`). | Implemented | ADR 0063, #111 | `PhotoTest.UploadThenRead_GivesBackThePictureWithoutItsMetadata`, `SkiaSharpPhotoSanitizerTests.Sanitize_APortraitRecordedSideways_ComesBackUpright`, `SkiaSharpPhotoSanitizerTests.Sanitize_AnImageLargerThanAnyPageShows_IsBoundedKeepingItsRatio` |
| POR-07 | Each upload replaces the portrait under a new identity; the bytes it displaced are deleted only after the new row is committed. Removing a portrait when there is none answers 404. | Implemented | ADR 0021 | `PhotoTest.SecondUpload_ReplacesThePictureAndMintsANewIdentity`, `TrainerPhotoServiceTests.SetPhotoAsync_ReplacingAPhoto_DeletesTheOldBytesAfterTheCommit`, `PhotoTest.DeleteTwice_AnswersNotFoundTheSecondTime` |
| POR-08 | Only a portrait carrying the stripping stamp is ever served to the public; a photo stored before stripping existed is never published. | Implemented | ADR 0063 | `CatalogDetailQueryTests.FindOfferedPortraitAsync_APhotoStoredBeforeAnythingStrippedIt_AnswersNothing`, `CatalogDetailQueryTests.FindTrainerPortraitAsync_APhotoStoredBeforeAnythingStrippedIt_AnswersNothing` |
| POR-09 | A trainer reads their own portrait by their identifier (`GET /Trainer/{id}/photo`); anybody else's answers 404, and a portrait on offer is read through the catalog (POR-08). The answer is cached by the photo's identity. | Implemented | ADR 0021, ADR 0153 | `PhotoTest.AColleaguesPortrait_IsNotServedOnTheTrainerSurface`, `TrainerPhotoServiceTests.GetPhotoAsync_AColleaguesIdentifier_ReturnsNothingWithoutReadingTheRow`, `PhotoTest.Read_TagsTheResponseWithThePhotoIdentity`, `PhotoTest.Read_TrainerWithNoPhoto_AnswersNotFound` |

### 3. Training content (TRG)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| TRG-01 | HTTP checks a training's title for 5 to 100 characters before trimming. The domain checks the same bounds after trimming (`Training.InvalidTitle`). | Implemented | — | `TrainingTitleTests.Create_TooShort_ReturnsFailure`, `TrainingTitleTests.Create_ExactlyMaxLength_ReturnsSuccess`, `TrainingTitleTests.Create_ValidTitle_TrimsWhitespace` |
| TRG-02 | A title is unique among the trainings of the same trainer, whatever their status (an unpublished or withheld training keeps its title taken); two trainers may use the same title (`Training.DuplicateTitle`, HTTP 409). | Implemented | ADR 0030, ADR 0099 | `TrainingLifecycleTest.Create_DuplicateTitleForSameTrainer_Returns409`, `TrainingLifecycleTest.Create_SameTitleForAnotherTrainer_Returns201`, `TrainingLifecycleTest.Unpublish_ATraining_KeepsItsTitleTaken` |
| TRG-03 | Two titles that differ only by case are the same title, for the model and for the database, whose `Title` column is declared case-insensitive so the unique index holds it under a race; the uniqueness check runs only when the title changes, so re-casing one's own title is accepted. | Implemented | ADR 0154 | `TrainingLifecycleTest.ATitleDifferingOnlyByCase_IsRefusedByTheIndexItself`, `CatalogDoorRules.TheTitleOfATraining_IsComparedWithoutRegardToCase_ByTheDatabase`, `TrainingTitleTests.Equality_SameValueDifferentCase_AreEqual`, `TrainingTests.EditAsync_SameTitle_DoesNotCheckUniqueness` |
| TRG-04 | The unique index on (trainer, title) is the authoritative guard: a race lost at save answers `Training.DuplicateTitle` like a detected duplicate, on creation, edition and transfer. | Implemented | ADR 0099 | `TrainingApplicationServiceTests.CreateAsync_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `CreateTrainingCommandHandlerTests.Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `TrainingApplicationServiceTests.EditAsync_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `EditTrainingCommandHandlerTests.Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `TrainingApplicationServiceTests.TransferAsync_ALostUniquenessRaceAtSave_AnswersDuplicateTitle`, `TransferTrainingCommandHandlerTests.Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle` |
| TRG-05 | Description, prerequisites and acquired skills are each required and at most 500 characters (`Training.InvalidDescription`, `Training.InvalidPrerequisites`, `Training.InvalidAcquiredSkills`). The length is measured before trimming, unlike the title. | Implemented | — | `TrainingDescriptionTests.Create_ExceedsMaxLength_ReturnsFailure`, `TrainingPrerequisitesTests.Create_Empty_ReturnsFailure`, `AcquiredSkillsTests.Create_ExactlyMaxLength_ReturnsSuccess` |
| TRG-06 | A training is filed under topics from a closed set of sixteen: Programming, Design, Marketing, Business, Personal Development, Leadership, Software Architecture, Cloud Computing, DevOps, Databases, Security, Web Development, Data and Analytics, Testing and Quality, Project Management, Agile Practices. A name outside it, or in another case, is `Training.InvalidTopic`. | Implemented | ADR 0079, #131 | `TopicTests.StaticInstances_HaveExpectedNames`, `TopicTests.TryFromName_IsCaseSensitive`, `TrainingDetailsFactoryTests.Create_UnknownTopic_ReturnsInvalidTopicFailure` |
| TRG-07 | A training has at least one topic; repeated topics are kept once; an edition replaces the whole set. | Implemented (at least one: HTTP boundary only) | — | `TrainingTests.CreateAsync_DuplicateTopics_AreDeduplicated`, `TrainingTests.EditAsync_DuplicateTopics_AreDeduplicated`, `TrainingLifecycleTest.Create_InvalidData_Returns400` |
| TRG-08 | A training may suggest an indicative price: an amount excluding VAT from 0 to 100,000 euros inclusive, to the cent (`Training.InvalidIndicativePrice`), with a Belgian VAT rate of 0, 6, 12 or 21 % (`Training.UnknownVatRate`); both refusals are reported together. Zero suggests a free training. | Implemented | ADR 0125, #177 | `IndicativePriceTests.Create_AnAmountOutOfBounds_IsRefused`, `IndicativePriceTests.Create_TheCeiling_IsAccepted`, `IndicativePriceTests.Create_ABadAmountAndABadRate_ReportsBoth` |
| TRG-09 | The amount including VAT is computed, the VAT rounded to the cent half away from zero, and shown beside the amount excluding VAT and the rate. | Implemented | ADR 0125 | `IndicativePriceTests.Create_AnAcceptedPrice_ComputesTheAmountIncludingVat`, `TrainingLifecycleTest.IndicativePrice_IsReadBackWithItsVat_AndAnEditSendingNoneWithdrawsIt` |
| TRG-10 | The indicative price is optional; an edition that sends none withdraws it; a price object sent must carry both its amount and its rate. It is never what a participant pays: a new session starts from it and keeps its own, so changing it reprices no session already planned. | Implemented | ADR 0124, ADR 0125 | `TrainingTests.EditAsync_ReplacesOrWithdrawsTheIndicativePrice`, `TrainingLifecycleTest.IndicativePrice_AtAnUnknownRate_OrWithoutOne_IsRefused`, `TrainingIndicativePriceQueryTests.ATrainingThatSuggestsAPrice_AnswersIt` |
| TRG-11 | Every invalid field of a creation or edition is reported at once, before any rule that needs the database; an edition refused for its title changes nothing (not even the price). | Implemented | ADR 0043 | `TrainingDetailsFactoryTests.Create_SeveralInvalidInputs_ReportsThemAllAtOnce`, `TrainingTests.EditAsync_DuplicateTitle_FailsWithoutMutatingTheAggregate`, `TrainingTests.EditAsync_RefusedForItsTitle_KeepsThePreviousIndicativePrice` |
| TRG-12 | Editing a training requires its version (`If-Match`): without it 428, with a stale one 412 and the first edit kept; the answer is 200 with the training and its new version. | Implemented | ADR 0010 | `TrainingLifecycleTest.Edit_WithoutIfMatch_Returns428`, `TrainingLifecycleTest.Edit_WithStaleIfMatch_Returns412AndKeepsTheFirstEdit`, `TrainingLifecycleTest.Edit_AsOwner_Returns200WithTheUpdatedTrainingAndItsNewETag` |
| TRG-13 | Editing is allowed in every status, a withheld training included: its owner may correct it, it stays withheld, and nothing tells the administration (a review loop is a later decision). Every successful edition raises `TrainingEditedDomainEvent`, even when nothing changed. | Implemented | ADR 0052, ADR 0151 | `TrainingTests.EditAsync_ValidData_RaisesTrainingEditedEvent`, `TrainingsTests.Renders_AWithheldTraining_OffersNoLifecycleButtonAndKeepsTheEditOne` |

### 4. Training lifecycle (STA)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| STA-01 | A training is born `Published`: there is no draft. Creation answers 201 with the address of the training. | Implemented | ADR 0050 | `TrainingLifecycleTests.CreateAsync_ANewTraining_IsBornPublished`, `TrainingLifecycleTest.Create_ANewTraining_IsPublished`, `TrainingLifecycleTest.Create_ValidData_Returns201` |
| STA-02 | Creation is refused, in this order: owner suspended (`Training.TrainerSuspended`), account not verified (`Training.TrainerUnverified`), quota full (`Training.CatalogFull`); only then is the title checked. A suspended trainer is answered by their standing even if also unverified. | Implemented | ADR 0050, ADR 0090, #142 | `TrainingLifecycleTests.CreateAsync_ASuspendedAndUnverifiedTrainer_AnswersTheSanctionFirst`, `TrainingTests.CreateAsync_FullCatalog_RefusesBeforeLookingAtTheContent`, `TrainingLifecycleTests.CreateAsync_AnUnverifiedTrainer_IsRefused` |
| STA-03 | A training's owner unpublishes it (`POST /Training/{id}/unpublish`): it leaves the public catalog and the search index, keeps its rows and its title, and frees its place in the quota. Unpublishing an unpublished training is refused (`Training.AlreadyUnpublished`, 409). The owner confirms the action and the title of the training in the Unpublish dialog. | Implemented | ADR 0050, ADR 0174, #262 | `UnpublishTrainingDialogTests.Unpublishing_NamesTheTrainingAndTheAction`, `TrainingLifecycleTests.Unpublish_APublishedTraining_WithdrawsItAndAnnouncesTheFact`, `TrainingLifecycleTest.Unpublish_AnAlreadyWithdrawnTraining_Returns409`, `CatalogSearchTest.AWithdrawnTraining_LeavesTheCatalog` |
| STA-04 | The owner publishes an unpublished training again (`POST /Training/{id}/publish`). It is refused if already published (`Training.AlreadyPublished`, 409, asked before anything else), withheld (`Training.Withheld`, 400), owner suspended (`Training.TrainerSuspended`), or quota full (`Training.CatalogFull`, 400). | Implemented | ADR 0050, ADR 0052 | `TrainingLifecycleTests.PublishAsync_AnAlreadyPublishedTraining_IsRefusedBeforeAnyPortIsAsked`, `TrainingLifecycleTests.PublishAsync_AnOwnerAtTheMaximum_IsRefused`, `TrainingLifecycleTest.Unpublish_ThenPublish_PutsTheTrainingBackOnOffer` |
| STA-05 | Every move announces itself, and a move to the state the training is already in is refused rather than ignored, so no fact is published for nothing. | Implemented | ADR 0050 | `TrainingLifecycleTests.Unpublish_AnAlreadyWithdrawnTraining_IsRefusedAndAnnouncesNothing`, `TrainingLifecycleTests.PublishAsync_AWithdrawnTraining_OffersItAgainAndAnnouncesTheFact` |
| STA-06 | A training's owner deletes it once they have unpublished it (`DELETE /Training/{id}`, 204). A published training is refused (`Training.StillPublished`, 400) and a withheld one too (`Training.Withheld`, 400): the owner unpublishes a training first, and a withheld one is not theirs to remove. The deletion is final and announced (`TrainingDeletedDomainEvent`); it removes the training from the index and withdraws its sessions for good in Scheduling (INT-01). Erasing the account removes every training whatever its state, through `Training.EraseWithItsTrainer`, which nothing else calls. | Implemented | ADR 0050, ADR 0144, ADR 0151 | `TrainingLifecycleTest.Delete_AsOwner_AWithdrawnTraining_Returns204`, `TrainingLifecycleTest.Delete_AsOwner_APublishedTraining_Returns400`, `ModerationTest.AWithheldTraining_CannotBeDeletedByItsOwner`, `TrainingLifecycleTests.MarkForDeletion_APublishedTraining_IsRefused`, `TrainingLifecycleTests.MarkForDeletion_AWithheldTraining_IsRefused`, `TrainingLifecycleTests.EraseWithItsTrainer_AnnouncesTheDeletion_WhateverTheState`, `LifecycleRules.NoCode_ErasesATrainingButTheErasureOfItsTrainer`, `TrainingApplicationServiceTests.DeleteAsync_ExistingTraining_RaisesTheDeletionFact`, `TrainingLifecycleIndexIntegrationEventHandlerTests.HandleAsync_ADeletion_RemovesTheTrainingAndIndexesNothing` |
| STA-07 | The trainer's list offers "Delete" only on an `Unpublished` training, as the last control of its card, disabled for a suspended trainer, behind a dialog that names the training and says the deletion is final and what becomes of its sessions. A published or withheld training offers no deletion, and the API refuses both (STA-06). | Implemented | ADR 0144, ADR 0151, #212 | `TrainingsTests.Renders_APublishedTraining_OffersNoWayToDeleteIt`, `TrainingsTests.Renders_AWithdrawnTraining_OffersToDeleteIt`, `DeleteTrainingDialogTests.Rendered_NamesTheTraining_SaysItIsFinal_AndWhatBecomesOfItsSessions` |
| STA-08 | A trainer reads their own trainings, every status included, newest first and paged (`GET /Training/my-trainings`); the read takes no identifier, so it cannot be pointed at somebody else's. They read one of their own with its status and, when withheld, its reason. | Implemented | ADR 0029, ADR 0052 | `OwnTrainingsTest.OwnTrainings_ContainsMine_AndNotSomebodyElses`, `OwnTrainingsTest.OwnTrainings_TakesNoIdentifier_SoTheCallerCannotAskForAnother`, `SuspendedTrainerTest.AWithheldTraining_TellsItsOwnerWhy` |

### 5. Catalog quota (QUO)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| QUO-01 | Creation is refused when ten or more trainings count toward the trainer's quota (`Training.MaximumPerTrainer = 10`, `Training.CatalogFull`, 400). | Implemented | ADR 0050 | `CatalogCapacityTest.AFullCatalog_RefusesTheNextTrainingAndNoSooner`, `TrainingTests.CreateAsync_TrainerAtTheMaximum_ReturnsFailure`, `TrainingTests.CreateAsync_TrainerBelowTheMaximum_ReturnsSuccess` |
| QUO-02 | Only `Unpublished` trainings are excluded from the count. For example, nine `Published` trainings and one `Withheld` training fill the quota. Unpublishing frees a place. If an administrator withholds an unpublished training, it counts again (SAN-05). A new status counts by default. | Implemented | ADR 0050, ADR 0052 | `TrainingLifecycleTest.Unpublish_AtTheCatalogLimit_FreesAPlace`, `CatalogCapacityTest.AWithheldTraining_StillHoldsItsPlaceInTheQuota`, `TrainingWithholdingTests.AWithheldTraining_KeepsItsPlaceInTheQuota`, `TrainingWithholdingTests.Withhold_AnAlreadyWithdrawnTraining_IsStillPermitted` |
| QUO-03 | The quota is asked at both doors that grow a catalog: creating, and publishing again (so "unpublish, create, republish" cannot reach eleven). It is also asked of the recipient at a transfer (XFR-05). Concurrent writers take turns on the receiving trainer's quota from before the count until the write commits, even across hosts. Editing never asks it. A catalog over ten from before the rule keeps its trainings and merely cannot grow. | Implemented | ADR 0050, ADR 0163 | `CatalogCapacityTest.TwoCreations_WithOnePlaceLeft_AdmitOnlyOneTitle`, `CatalogCapacityTest.LockQuota_WithAnotherWriter_OnlyBlocksTheSameTrainer`, `TrainingLifecycleTests.PublishAsync_AnOwnerAtTheMaximum_IsRefused`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientAtTheLimit_AnswersRecipientCatalogFull` |

### 6. Transfer (XFR)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| XFR-01 | A training's owner hands it to another trainer (`POST /Training/{id}/transfer` with the recipient's trainer identifier). On success the recipient owns it and the giver keeps nothing; its status and content are unchanged; it is reindexed under its new owner; and Scheduling withdraws the former owner's sessions (INT-02). | Implemented | ADR 0036, ADR 0118 | `TrainingTransferTest.ATransferredTraining_ChangesHands_AndCommitsTheTransferredFact`, `TrainingTransferDomainServiceTests.TransferAsync_RecipientHasRoomAndTheTitleIsFree_ReassignsTheOwner`, `ReindexTrainingWhenTrainingTransferredIntegrationEventHandlerTests.Handle_ReindexesTheTraining_UnderItsNewOwner` |
| XFR-02 | An empty recipient is refused at the door (400 naming the field); a recipient no trainer answers to is `Training.UnknownRecipient` (400), asked before any transfer rule. | Implemented | ADR 0036, ADR 0046 | `EmptyIdentifierTest.TransferringToTheEmptyRecipient_IsRefused_NamingTheField`, `TrainingApplicationServiceTests.TransferAsync_AGhostRecipient_IsRefusedBeforeTheServiceIsConsulted`, `TransferTrainingCommandHandlerTests.Handle_AGhostRecipient_IsRefusedBeforeTheServiceIsConsulted` |
| XFR-03 | A training cannot be transferred to its current owner (`Training.TransferToSelf`), asked first. | Implemented | ADR 0036 | `TrainingTransferDomainServiceTests.TransferAsync_ATransferToTheCurrentOwner_AnswersTransferToSelf` |
| XFR-04 | Neither side may be suspended: a suspended giver is `Training.TrainerSuspended`, a suspended recipient is `Training.RecipientSuspended`, asked before anything else about the recipient. At the API, a suspended giver is refused by the `ActiveTrainer` policy before the domain is asked. | Implemented | ADR 0050, ADR 0053 | `TrainingTransferDomainServiceTests.TransferAsync_ASuspendedGiver_AnswersTrainerSuspended`, `TrainingTransferDomainServiceTests.TransferAsync_ASuspendedRecipient_AnswersRecipientSuspended`, `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface` |
| XFR-05 | The recipient must have proven their account's address (`Training.RecipientUnverified`) and must have room under the ten (`Training.RecipientCatalogFull`). That code is distinct from `CatalogFull` on purpose: it tells the giver to pick another colleague rather than to delete one of their own. Verification is asked before the quota. The giver is not asked verification. | Implemented | ADR 0090, ADR 0015 | `EmailVerificationTest.TransferringToAnUnverifiedRecipient_IsRefusedByTheDomain`, `TrainingTransferDomainServiceTests.TransferAsync_AnUnverifiedRecipient_RefusesBeforeMeasuringTheirCatalog`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientAtTheLimit_AnswersRecipientCatalogFull` |
| XFR-06 | The recipient may not already have a training under that title (`Training.DuplicateTitle`, 409), asked last. | Implemented | ADR 0036 | `TrainingTransferTest.ARecipientWithTheSameTitle_RefusesTheTransfer`, `TrainingTransferDomainServiceTests.TransferAsync_ARecipientWithTheSameTitle_AnswersDuplicateTitle`, `TrainingTransferDomainServiceTests.TransferAsync_AFullRecipient_RefusesBeforeAskingTheTitle` |
| XFR-07 | The giver learns nothing about the recipient's catalog but the refusal itself. An unpublished training can be transferred and stays unpublished. The recipient still needs room under the quota (XFR-05), even though this training will not count toward it (QUO-02). The recipient's consent is not asked. | Observed | ADR 0036, ADR 0155 | — |
| XFR-09 | Both trainers are told by email once a training has changed hands, each at their account's address and in their own language: the giver whom it went to, the recipient whom it came from. When the other trainer's account is gone, the notice says "another trainer"; a training gone since is told to nobody. | Implemented | ADR 0155 | `TransferNoticeIntegrationEventHandlerTests.Handle_ATransfer_TellsBothTrainers_EachInTheirLanguage`, `TransferNoticeIntegrationEventHandlerTests.Handle_AGiverWithNoAccount_StillTellsTheRecipient_WithoutAName`, `TransferNoticeIntegrationEventHandlerTests.Handle_ATrainingGoneSince_TellsNobody`, `NotificationComposerTests.ATransfer_NamesTheTrainingAndTheOtherTrainer_OrNobodyInTheReadersLanguage`, `TrainingTransferTest.ATransfer_IsToldToBothTrainers_ThroughRealSmtp`, `EmailDeliveryRules.ATransfer_IsToldToTheTrainersByAConsumerThatWritesToThem` |
| XFR-08 | After ruling out a transfer to the same owner, the domain refuses a withheld training (`Training.Withheld`, 400) before checking either trainer's standing. The sanction stays in the original catalog. | Implemented | ADR 0151 | `TrainingTransferDomainServiceTests.TransferAsync_AWithheldTraining_AnswersWithheld` |
| XFR-10 | The site offers no transfer: a training changes hands through the API alone (XFR-01). The owner confirmed this choice after a session replacement showed that a trainer can be named by the link of their public page (USR-07), so the lack of a directory is no longer the reason. | Implemented | ADR 0036, #398 | — |

### 7. Who may do what (OWN)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| OWN-01 | The trainer surface (`/Trainer`, `/Training`) requires a token naming a trainer: anonymous 401; a member who is nobody's trainer, or an administrator, 403. | Implemented | ADR 0051, ADR 0126 | `AdministratorTest.AnAdministrator_IsRefusedTheTrainerSurface`, `MemberTest.AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors`, `TrainingLifecycleTest.Create_NoToken_Returns401` |
| OWN-02 | A trainer acts only on their own trainings. Reading somebody else's (`GET /Training/{id}`) answers 404, like a training that does not exist, and so does writing to it (edit, delete, publish, unpublish, transfer): `TrainingOwnerPolicy`'s refusal is answered as not found. A suspended trainer's write still answers 403 (OWN-03). | Implemented | ADR 0028, ADR 0152 | `OwnTrainingsTest.TrainingById_BelongingToAnotherTrainer_IsNotFound`, `TrainingLifecycleTest.Edit_AsNonOwner_Returns404`, `TrainingLifecycleTest.Delete_AsNonOwner_Returns404`, `TrainingLifecycleTest.Unpublish_AsNonOwner_Returns404`, `AuthorizationRules.EveryRequirementOfOwnership_IsAnsweredAsNotFound` |
| OWN-03 | A suspended trainer keeps every read (profile, own trainings, one training, standing and reason) and loses every write of the trainer surface, unpublishing included (403, empty body). | Implemented | ADR 0053 | `SuspendedTrainerTest.ASuspendedTrainer_IsRefusedEveryWriteOfTheirOwnSurface`, `SuspendedTrainerTest.ASuspendedTrainer_KeepsEveryRead`, `SuspendedTrainerTest.ASuspendedTrainersUnpublish_IsRefusedToo` |
| OWN-04 | A reinstated trainer writes again at once, without signing in again (standing is read from the database, not the token). | Implemented | ADR 0053 | `SuspendedTrainerTest.AReinstatedTrainer_WritesAgainWithoutSigningInAgain`, `ActiveTrainerAuthorizationHandlerTests.Handle_ATrainerInGoodStanding_GrantsTheRequirement` |
| OWN-05 | Creating a training also requires a verified account: an unverified trainer is refused 403 on `POST /Training` and admitted as soon as the address is confirmed, with the same token. Everything else (profile, portrait, erasure) is open to an unverified trainer. | Implemented | ADR 0090, #142 | `EmailVerificationTest.Registering_DeliversALinkThatOpensTheCatalogDoor_ThroughRealSmtp` |
| OWN-06 | A trainer account and an administrator account are distinct: an administrator's token names no trainer, and the administrative surface refuses a trainer (403) and an anonymous caller (401). | Implemented | ADR 0051, ADR 0054 | `AdministratorTest.ATrainer_IsRefusedTheAdministrativeSurface`, `AdministratorTest.AnAnonymousCaller_IsRefusedTheAdministrativeSurfaceWithUnauthorized`, `AdministratorTest.AnAccountWithNoTrainer_SignsInAndReceivesATokenThatNamesNoTrainer` |

### 8. Sanctions (SAN)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| SAN-01 | An administrator suspends a trainer with a written reason (`POST /Administration/trainers/{id}/suspend`): trimmed, not blank (`Trainer.SuspensionReasonEmpty`), at most 500 characters (`Trainer.SuspensionReasonTooLong`). The reason is judged before the trainer is touched. | Implemented | ADR 0052 | `SuspensionReasonTests.Create_NothingToSay_IsRefused`, `SuspensionReasonTests.Create_LongerThanTheFieldHolds_IsRefused`, `TrainerSanctionServiceTests.SuspendAsync_AReasonTheDomainRefuses_LeavesTheTrainerActive` |
| SAN-02 | Suspending a suspended trainer is refused (`Trainer.AlreadySuspended`, 409) and keeps the first reason; an unknown trainer answers 404. | Implemented | ADR 0052 | `ModerationTest.ASecondSuspension_IsRefusedAsAConflict`, `TrainerSanctionServiceTests.SuspendAsync_ATrainerAlreadyUnderSanction_KeepsTheReasonItWasHolding`, `ModerationTest.SuspendingATrainerThatDoesNotExist_AnswersNotFound` |
| SAN-03 | A suspension writes one field on the trainer and touches none of their trainings. Their whole catalog leaves public view because they did: search, facets, training pages, their page, portraits and contact. None of it is on offer to Scheduling. | Implemented | ADR 0050, ADR 0056 | `CatalogSearchTest.ASuspendedTrainersCatalog_LeavesPublicView_AndComesBackWhenTheSanctionIsLifted`, `CatalogTrainerProfileTest.ASuspension_TakesThePageDown_AndAReinstatementBringsItBack`, `TrainingOfferQueryTests.APublishedTrainingOfASuspendedTrainer_IsNotOnOffer`, `TrainingSearchIndexerTests.HideTrainerCatalogAsync_ATrainerReinstatedSince_KeepsTheCatalogInPublicView` |
| SAN-04 | An administrator reinstates a suspended trainer (`.../reinstate`): the reason is cleared and the catalog comes back exactly as the trainer left it (a training they had unpublished stays unpublished). Reinstating an active trainer is refused (`Trainer.NotSuspended`, 409). | Implemented | ADR 0050, ADR 0052 | `ModerationTest.ASuspendedTrainer_ComesBackExactlyAsTheyLeft`, `ModerationTest.ReinstatingATrainerNobodySuspended_IsRefusedAsAConflict`, `TrainerStandingTests.TheReason_IsPresentExactlyWhileTheSanctionIs`, `TrainingSearchIndexerTests.ShowTrainerCatalogAsync_ATrainerSuspendedAgainSince_KeepsTheCatalogHidden` |
| SAN-05 | An administrator withholds a training with a written reason (`POST /Administration/trainings/{id}/withhold`): trimmed, not blank (`Training.WithholdingReasonEmpty`), at most 500 characters (`Training.WithholdingReasonTooLong`). It works from `Published` or `Unpublished`: withholding an unpublished training is what stops its owner putting it back. | Implemented | ADR 0052 | `TrainingWithholdingTests.Withhold_APublishedTraining_MovesItAndAnnouncesTheReason`, `TrainingWithholdingTests.Withhold_AnAlreadyWithdrawnTraining_IsStillPermitted`, `WithholdingReasonTests.Create_NothingToSay_IsRefused` |
| SAN-06 | Withholding a withheld training is refused (`Training.AlreadyWithheld`, 409); an unknown training answers 404; a refused reason leaves the training as it was. | Implemented | ADR 0052 | `ModerationTest.ASecondWithholding_IsRefusedAsAConflict`, `ModerationTest.WithholdingATrainingThatDoesNotExist_AnswersNotFound`, `TrainingModerationServiceTests.WithholdAsync_AReasonTheDomainRefuses_LeavesTheTrainingOnOffer` |
| SAN-07 | A withheld training leaves public view and the index, and its owner can leave `Withheld` by no door: publishing, unpublishing, deleting and transferring are all refused (`Training.Withheld`). | Implemented | ADR 0052, ADR 0151 | `ModerationTest.AWithheldTraining_IsOneItsOwnerCannotPutBackByEitherDoor`, `TrainingWithholdingTests.PublishAsync_AWithheldTraining_IsRefusedByName`, `TrainingWithholdingTests.Unpublish_AWithheldTraining_IsRefusedToo` |
| SAN-08 | An administrator releases a withheld training (`.../release`). It lands on `Unpublished`, never `Published`, whatever it was before, and its reason is cleared; publishing it again is the owner's call. Releasing a training that is not withheld is refused (`Training.NotWithheld`, 409). | Implemented | ADR 0052 | `TrainingWithholdingTests.Release_ATrainingThatWasPublished_StillLandsItUnpublished`, `ModerationTest.AReleasedTraining_IsTheOwnersToPublishAgain`, `ModerationTest.ReleasingATrainingNobodyWithheld_IsRefusedAsAConflict` |
| SAN-09 | A reason is present exactly while its state lasts (withheld / suspended), on both aggregates; the owner reads it afterwards from the aggregate, not from the fact. | Implemented | ADR 0052, ADR 0033 | `TrainingWithholdingTests.TheReason_IsPresentExactlyWhileTheStateIs`, `TrainerStandingTests.TheReason_IsPresentExactlyWhileTheSanctionIs` |
| SAN-10 | Every sanction and every lift is written to the log: suspensions and withholdings with their reason, and reinstatements and releases too, as is a trainer's rename. Nothing else keeps a history of them. | Implemented | ADR 0052 | — |

### 9. Administration lists (ADL)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| ADL-01 | The administration lists trainers (`GET /Administration/trainers`), newest first and paged, each with first and last name, contact address, standing and suspension reason. The list filters by standing (`Active`, `Suspended`, exact case) and by a term of at most 100 characters, matched as a substring of the first name, last name or contact address. | Implemented | ADR 0055 | `AdministrationListTest.ASuspendedTrainer_IsFindableByStandingAndByName`, `AdministrationListTest.AStatusNoDomainTypeDeclares_IsRefusedByNamingTheParameter`, `AdministrationListTest.ATermNothingAnswersTo_EmptiesThePageWithoutEmptyingTheEnvelope` |
| ADL-02 | The administration lists trainings (`GET /Administration/trainings`) in every status, newest first and paged, each naming its owner, with its status and withholding reason. The list filters by status and by a term matched as a substring of the title; filters compose and apply before the page is cut. | Implemented | ADR 0055, ADR 0059 | `AdministrationListTest.AWithheldTraining_IsFindableByStateAndCarriesItsReason`, `AdministrationListTest.AWithheldTraining_IsFindableByAWordOfItsTitle_AndTheTwoCriteriaCompose`, `AdministrationListTest.ATrainingRow_NamesItsOwnerRatherThanOnlyIdentifyingThem` |
| ADL-03 | A page is at most 100 rows (20 by default); a larger page size is refused rather than narrowed. A page past the last one, however large its number, is empty and still gives the total. | Implemented | ADR 0001, ADR 0029 | `AdministrationListTest.APageBeyondThePublishedMaximum_IsRefusedRatherThanServed`, `PaginationTest.PageSizeBeyondTheCap_IsRejected_NamingTheParameter`, `AdministrationListTest.APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts`, `PaginationTest.APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts` |
| ADL-04 | Trainers and anonymous callers are refused both lists (403, 401). | Implemented | ADR 0051, ADR 0055 | `AdministrationListTest.ATrainer_IsRefusedBothListings`, `AdministrationListTest.AnAnonymousCaller_IsRefusedBothListingsWithUnauthorized` |

### 10. Public catalog (DSC)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| DSC-01 | The catalog is read by anybody, with no token: search, facets, a training's page, a trainer's page and portraits (`/Catalog/...`, seven anonymous endpoints including the contact). | Implemented | ADR 0059, ADR 0062, ADR 0070, ADR 0074, #124 | `CatalogSearchTest.APublishedTraining_BecomesFindableByAWordOfItsTitle_ToACallerWithNoToken`, `CatalogDetailTest.AnOfferedTraining_IsReadInFullByACallerWithNoToken`, `CatalogTrainerProfileTest.AnOfferingTrainer_IsReadByACallerWithNoToken` |
| DSC-02 | What a visitor sees is exactly what is on offer: a `Published` training whose trainer is `Active`. Visibility is read from the search index (`IsPublished && !IsTrainerHidden`) for the list, the facets, both pages, the portraits and the contact. An unpublished, withheld or hidden training answers the same 404 as one that never existed. | Implemented | ADR 0050, ADR 0056, ADR 0059, ADR 0062 | `CatalogDetailTest.AWithheldTraining_AnswersTheSameNothingAsOneThatNeverExisted`, `CatalogDetailQueryTests.FindOfferedAsync_AnEntryWhoseTrainerIsHidden_AnswersNothing`, `TrainingSearchQueryTests.SearchAsync_AWithdrawnTraining_DoesNotOfferIt`, `TrainingSearchIndexerTests.RemoveAsync_ATrainingPublishedAgainSince_KeepsItInTheCatalog`, `TrainingSearchIndexerTests.HideTrainerCatalogAsync_ATrainerReinstatedSince_KeepsTheCatalogInPublicView` |
| DSC-03 | The index is eventually consistent: it follows the Catalog's facts after commit (FCT-01), and a page whose index entry is a moment stale answers "nothing" rather than an error. Once the facts are delivered, the index says what the Catalog says now, whatever the order or the number of the deliveries. | Implemented | ADR 0059, ADR 0024, ADR 0025 | `CatalogDetailQueryTests.FindOfferedAsync_ATrainingTheIndexDoesNotHold_AnswersNothing`, `CatalogSearchTest.AWithdrawalDeliveredDuringAnIndexing_StillLeavesTheCatalog`, `CatalogSearchTest.ASuspensionDeliveredDuringAnIndexing_StillHidesTheCatalog`, `CatalogSearchTest.AnIndexingInProgress_MakesTheNextOneWait_AndKeepsNoVisitorWaiting` |
| DSC-04 | A search term is at most 100 characters (else 400) and is cut into words of letters and digits. A word shorter than 2 characters is dropped, a repeated word counts once, at most 10 words are kept, and case does not matter. The index applies the same ten-word limit to each title. Each query word must be a prefix of at least one indexed title word. A term with no usable word answers the whole catalog. | Implemented | ADR 0059 | `TrainingSearchQueryTests.SearchAsync_TwoWords_AnswersOnlyWhatMatchesBoth`, `TrainingSearchQueryTests.SearchAsync_APrefix_AnswersTheWordsThatStartWithIt`, `SearchTermsTests.Of_MoreWordsThanTheBound_KeepsTheFirstTen` |
| DSC-05 | Only the title is searched; accents are kept as typed (not folded). | Implemented | ADR 0059 | `TrainingSearchIndexerTests.IndexAsync_APublishedTraining_WritesItWithTheWordsOfItsTitle`, `SearchTermsTests.Of_PunctuationAndAccents_SeparatesOnTheFirstAndKeepsTheSecond` |
| DSC-06 | A visitor may browse one or several shelves (`?topic=...` repeated). A training on any of them answers (union), each training once, and shelves compose with the term (intersection). An unknown topic, even among known ones, or a wrong case, is refused (400). | Implemented | ADR 0069, ADR 0080, #119, #132 | `CatalogSearchTest.TwoShelves_AnswerTheirUnion_ToACallerWithNoToken`, `TrainingSearchQueryTests.SearchAsync_TwoShelvesAndATerm_NarrowsByTheTermAcrossBoth`, `CatalogSearchTest.AnUnknownTopicAmongKnownOnes_IsRefusedAtTheDoor` |
| DSC-07 | The catalog is ordered newest first by default (`Newest`: the training's own creation instant, not its last publication), or alphabetically by title (`Title`). The name is case-insensitive, and an unknown order is refused (400). Both orders are total, ties broken by the training's identifier, so paging never shows a row twice or never. | Implemented | ADR 0071, ADR 0074, #121, #124 | `CatalogSearchTest.TheBareCatalog_AnswersTheYoungestTrainingFirst_ToACallerWithNoToken`, `CatalogSearchMappingsTests.ToOrder_ANamedOrder_AnswersItWhateverTheCasing`, `TrainingSearchQueryTests.SearchAsync_TheNewestOrderWithTiedAges_BreaksTheTieByIdentifier` |
| DSC-08 | A search result row carries only the training's identifier, its trainer's identifier and its title. Pages are 20 rows by default and at most 100; a larger size is refused. A page past the last one, however large its number, is empty and still gives the total. | Implemented | ADR 0001, ADR 0029 | `CatalogSearchTest.APageSizeBeyondTheCap_IsRefusedRatherThanSilentlyNarrowed`, `CatalogSearchTest.ASearchWithNoPagingAtAll_AnswersTheDefaultPage`, `CatalogSearchTest.APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts` |
| DSC-09 | The facets (`GET /Catalog/topics?term=`) count, per topic, the offered trainings the term leaves standing; a topic with none is absent rather than zero; they are listed alphabetically. | Implemented | ADR 0069, ADR 0080 | `CatalogSearchTest.TheCatalogsFacets_CountWhatTheTermLeavesStanding`, `TrainingSearchQueryTests.FacetsAsync_ATopicNothingOfferedDeclares_IsAbsentRatherThanZero`, `TrainingSearchQueryTests.FacetsAsync_SeveralShelves_AnswersThemAlphabetically` |
| DSC-10 | An offered training's page (`GET /Catalog/trainings/{id}`) shows its title, topics, description, prerequisites, acquired skills and indicative price (excluding VAT, rate, including VAT). It also shows its trainer's identifier and current name, read live so a rename shows at once, and the trainer's portrait when stripped. It never shows the trainer's contact address. | Implemented | ADR 0062, ADR 0070, ADR 0125 | `CatalogDetailTest.AnOfferedTraining_IsReadInFullByACallerWithNoToken`, `CatalogDetailQueryTests.FindOfferedAsync_AfterARename_AnswersTheNameAsItIsNow`, `AnonymousAccessRules.NoCatalogContract_CarriesAPrivateMember` |
| DSC-11 | A trainer's page (`GET /Catalog/trainers/{id}`) shows their first and last name, bio, stripped portrait and the list of their offered trainings in alphabetical order. A trainer with nothing on offer (suspended, or every training unpublished) answers the same 404 as nobody. | Implemented | ADR 0070, #120 | `CatalogTrainerProfileTest.TheOfferedList_IsAlphabeticalAndOnlyWhatIsOnOffer`, `CatalogTrainerProfileTest.ATrainerWithNothingOnOffer_AnswersTheSameNothingAsNobody`, `CatalogDetailQueryTests.FindOfferedTrainerAsync_ATrainerWhoSaysNothing_AnswersANullBio` |
| DSC-12 | A portrait is served to the public only through an offered training or an offering trainer, and only under its current photo identity: an old address stops resolving once the photo is replaced. So a trainer whose only training is withheld has no reachable portrait. | Implemented | ADR 0062, ADR 0063, ADR 0070 | `CatalogDetailTest.AWithheldTraining_MakesItsOwnersPortraitUnreachable`, `CatalogDetailTest.APhotoTheOwnerDoesNotHave_AnswersNothing`, `CatalogTrainerProfileTest.AnOfferingTrainersPortrait_IsServedToACallerWithNoToken` |

### 11. Contacting a trainer (CON)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| CON-01 | A visitor writes to an offering trainer (`POST /Catalog/trainers/{id}/contact`) without learning their address. The message is accepted (202) as a fact and emailed later to the trainer's contact address, with the visitor's address as `Reply-To`. | Implemented | ADR 0082, #133 | `ContactTrainerTest.ContactingAnOfferedTrainer_DeliversToTheContactAddress_ThroughRealSmtp`, `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_AKnownTrainer_SendsToTheContactAddressWithReplyToTheVisitor`, `CatalogApplicationServiceTests.ContactAsync_AnOfferedTrainer_PublishesTheFactAsWrittenAndCommits` |
| CON-02 | A trainer the catalog will not show (suspended, nothing on offer, unknown) cannot be written to (404), and nothing is published. | Implemented | ADR 0082 | `ContactTrainerTest.ATrainerTheCatalogWillNotShow_CannotBeWrittenTo`, `CatalogApplicationServiceTests.ContactAsync_ATrainerTheCatalogWillNotShow_AnswersNotFoundAndPublishesNothing` |
| CON-03 | The message gives the visitor's first and last name (1 to 100 characters each), address (1 to 320 characters, and one the domain accepts: `Trainer.InvalidEmail`, 400) and text (10 to 2,000 characters), and may name the training they were reading, which must be one the trainer offers (404 otherwise). The checks are `TrainerContact.AdmitAsync`'s, shared by both stacks. | Implemented | ADR 0082, ADR 0153 | `ContactTrainerTest.AMessage_FromAnAddressNoMailboxHas_OrAboutAColleaguesTraining_IsRefused`, `CatalogApplicationServiceTests.ContactAsync_AnAddressTheDomainRefuses_AnswersItAndPublishesNothing`, `ContactTrainerCommandHandlerTests.Handle_ATrainingOfAnotherTrainer_AnswersNotFoundAndPublishesNothing`, `CatalogDoorRules.EveryMessageToATrainer_IsAdmittedByTheCatalogsOneRule`, `ContactTrainerDialogTests.WritingAMessageShorterThanTheFloor_RefusesItAndNamesTheFloor` |
| CON-04 | On a valid request, a filled honeypot (`Website`, at most 200 characters) is answered exactly like a real message (202) and nothing is sent. | Implemented | ADR 0082 | `ContactTrainerTest.TheHoneypotFilled_IsAnsweredLikeAnyOtherMessage_AndNothingEverLeaves`, `CatalogApplicationServiceTests.ContactAsync_TheHoneypotFilled_AnswersSuccessAndTouchesNothing` |
| CON-05 | One trainer receives at most 20 messages a minute through the API, whoever sends them, counted by the trainer's identifier (429 beyond, no queue). One visitor sends at most 5 a minute through the BFF, counted by their address. | Implemented | ADR 0082 | `ContactTrainerTest.TheWindowOnOneTrainer_ClosesAgainstTheFlood_AndForNobodyElse`, `ContactTrainerTest.TheWindowOnOneTrainer_CountsEveryMessage_ByTheTrainersIdentifier`, `BffTests.A_visitors_sixth_contact_in_a_minute_is_refused_at_this_door` |
| CON-06 | The BFF demands a Cloudflare Turnstile token before forwarding a message: a missing or refused token answers 403 (it fails closed). With no key pair configured, the message is forwarded without a challenge. The API never learns a challenge existed. | Implemented | ADR 0083 | `BffTests.A_contact_message_with_no_token_is_refused_without_asking_cloudflare`, `BffTests.A_contact_message_with_a_genuine_token_reaches_the_api_and_never_the_proxy`, `BffTests.With_no_key_pair_a_contact_message_is_forwarded_without_a_token` |
| CON-07 | When the message names a training, the email names it only if it is still offered when the message is delivered; otherwise the message is delivered without it. A trainer erased in between receives nothing (logged). | Implemented | ADR 0082 | `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_TheTrainingStillOffered_HandsItsTitleToTheComposer`, `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_ATrainingWithdrawnSince_StillCarriesTheMessageWithoutNamingIt`, `SendContactMessageWhenTrainerContactedIntegrationEventHandlerTests.Handle_ATrainerWhoNoLongerExists_SendsNothing` |

### 12. Notices (NTF)

All are emails sent after the commit by an outbox consumer, composed by `INotificationComposer` in the recipient's language, read where the address is read (ADR 0091).

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| NTF-01 | Becoming a trainer sends a welcome email to the new trainer's contact address, in the language recorded on the account. | Implemented | ADR 0126, ADR 0091, ADR 0158 | `EmailTest.RegisteringATrainer_DeliversTheWelcomeEmail_ThroughRealSmtp`, `SendWelcomeEmailWhenTrainerCreatedIntegrationEventHandlerTests.Handle_SendsTheWelcomeEmail_ToTheCreatedTrainer`, `EmailTest.TheWelcome_IsWrittenInTheLanguageTheAccountRecorded` |
| NTF-02 | Changing the contact address warns the address that lost it, naming the new one. | Implemented | ADR 0091 | `EmailTest.ChangingTheContactEmail_WarnsTheAddressThatLostIt`, `NotifyPreviousAddressWhenTrainerContactEmailChangedIntegrationEventHandlerTests.Handle_WarnsTheOldAddress_AndNamesTheNewOne` |
| NTF-03 | A suspension tells the trainer why, at their **account's** address (not the contact address), in the account's language. | Implemented | ADR 0053, ADR 0056, ADR 0091 | `AdministrativeNoticeTest.SuspendingATrainer_SendsTheReason_ToTheAccountRatherThanTheContactAddress`, `AdministrativeNoticeTest.SuspendingARussianSpeakingTrainer_WritesToThemInRussian`, `SanctionNoticeIntegrationEventHandlerTests.Handle_ASuspension_SendsTheReasonToTheAccountAddress` |
| NTF-04 | A reinstatement tells the same account the sanction is over. | Implemented | ADR 0056 | `AdministrativeNoticeTest.ReinstatingATrainer_TellsTheSameAccount_TheSanctionIsOver`, `SanctionNoticeIntegrationEventHandlerTests.Handle_AReinstatement_TellsTheAccountTheSanctionIsOver` |
| NTF-05 | Withholding a training tells its owner's account which training and why. | Implemented | ADR 0052 | `AdministrativeNoticeTest.WithholdingATraining_NamesItAndItsReason_ToItsOwner`, `SanctionNoticeIntegrationEventHandlerTests.Handle_AWithholding_NamesTheTrainingAndItsReason` |
| NTF-06 | Releasing a training notifies nobody. | Implemented | ADR 0052 | `AdministrativeNoticeTest.ReleasingATraining_NotifiesNobody` |
| NTF-07 | A sanction notice whose account cannot be found is skipped and logged, never retried as a failure. | Implemented | — | `SanctionNoticeIntegrationEventHandlerTests.Handle_AnAccountTheQueryCannotFind_SendsNothingAndDoesNotThrow` |
| NTF-08 | A transfer is told to both trainers, each at their account's address and in their own language (XFR-09). | Implemented | ADR 0155 | `TrainingTransferTest.ATransfer_IsToldToBothTrainers_ThroughRealSmtp` |

### 13. Facts and questions for other contexts (FCT)

| ID | Rule | Status | Source | Tests |
|---|---|---|---|---|
| FCT-01 | The search index is kept by nine idempotent consumers of the Catalog's own facts. `TrainingCreated`, `TrainingPublished` and `TrainingEdited` index or reindex the training from the write model; `TrainingTransferred` reindexes it under the new owner. `TrainingUnpublished`, `TrainingWithheld` and `TrainingDeleted` remove it. `TrainerSuspended` hides every entry of the trainer, and `TrainerReinstated` shows them again. Each consumer follows the present state: a late removal keeps a training that is published again, a late suspension keeps the catalog of a trainer who is active again, a late reinstatement shows nothing of a trainer who is suspended or erased, and a late edit files the training under its current owner. | Implemented | ADR 0056, ADR 0059, ADR 0034 | `TrainingLifecycleIndexIntegrationEventHandlerTests.HandleAsync_AWithdrawal_RemovesTheTrainingAndIndexesNothing`, `SanctionIndexIntegrationEventHandlerTests.Handle_ASuspension_HidesTheCatalogInOneCallAboutTheTrainer`, `TrainingSearchIndexerTests.IndexAsync_TheSameFactTwice_ConvergesOnOneEntry`, `TrainingSearchIndexerTests.IndexAsync_AFactNamingAFormerOwner_FilesTheTrainingUnderItsCurrentOne`, `TrainingSearchIndexerTests.ShowTrainerCatalogAsync_ATrainerErasedSince_ShowsNothing`, `TrainingSearchIndexerTests.IndexAsync_AfterARemovalInTheSameSession_WritesTheTrainingAgain` |
| FCT-02 | Scheduling hears `TrainingUnpublished`, `TrainingWithheld`, `TrainingDeleted`, `TrainingTransferred`, `TrainerSuspended` and `TrainerDeleted`, and decides itself what becomes of the sessions (Scheduling INT-01 to INT-06). `TrainerReinstated` is published but Scheduling does not consume it (INT-07). | Implemented | ADR 0118, ADR 0120 | `PublishIntegrationEventWhenASanctionIsDecidedTests.Handle_ASuspension_PublishesTheTrainerAndTheReasonAsAString`, `PublishIntegrationEventWhenTrainingTransferredDomainEventHandlerTests.Handle_PublishesTheTransferredFact_CarryingBothOwners`, `PublishIntegrationEventWhenTrainerDeletedDomainEventHandlerTests.Handle_ATrainerWithAPortrait_PublishesBothIdentities` |
| FCT-03 | A fact is staged in the Catalog's own outbox in the same commit as the change, and delivered after it, once per consumer. A fact carries primitives, never a domain type: a withholding fact carries the title and the reason, a suspension fact the reason, a deletion fact the portrait's identity. | Implemented | ADR 0002, ADR 0024, ADR 0034, ADR 0132 | `PublishIntegrationEventWhenASanctionIsDecidedTests.Handle_AWithholding_PublishesTheTitleBesideTheReason`, `PublishIntegrationEventWhenTrainerCreatedDomainEventHandlerTests.Handle_PublishesTheTrainerCreatedFact_FlattenedToPrimitives` |
| FCT-04 | Other contexts ask the Catalog through ports and never read its tables: who owns a training (`ITrainingOwnerQuery`); whether it is on offer, meaning `Published` and its trainer not suspended, and which of several trainings the administration withholds, as identifiers and never the reason, both read from the write model (`ITrainingOfferQuery`); its indicative price and its title in any status (`ITrainingIndicativePriceQuery`, `ITrainingTitleQuery`); its prerequisites in any status (`ITrainingPrerequisitesQuery`); a trainer's account address and language (`ITrainerAccountQuery`); and which trainer an account is (`ITrainerIdentityQuery`). | Implemented | ADR 0116, ADR 0119, ADR 0120, ADR 0187, ADR 0203 | `TrainingPrerequisitesQueryTests.ThePrerequisites_ComeBackAsTheyWereWritten`, `TrainingOfferQueryTests.AWithheldTraining_IsNotOnOffer`, `TrainingOfferQueryTests.APublishedTrainingOfAnActiveTrainer_IsOnOffer`, `TrainingOfferQueryTests.OfSeveralTrainings_OnlyThoseWithheldAreNamed`, `WithheldTrainingRules.AParticipant_IsToldThatTheirTrainingIsWithheld_AndNeverWhy`, `TrainingTitleQueryTests.TheTitlesAskedFor_ComeBack_AndTheUnknownAreLeftOut` |

## Error codes

Every code of `TrainerErrorCodes` (14) and `TrainingErrorCodes` (24) is placed:

| Code | Row |
|---|---|
| `Trainer.InvalidEmail` | PRF-05 |
| `Trainer.InvalidFirstname`, `Trainer.InvalidLastname` | PRF-04 |
| `Trainer.BioEmpty`, `Trainer.BioExceeds500Characters` | PRF-07 |
| `Trainer.PhotoEmpty` | POR-01 |
| `Trainer.PhotoTooLarge` | POR-02 |
| `Trainer.PhotoFormatNotSupported` | POR-03 |
| `Trainer.PhotoContentMismatch` | POR-04 |
| `Trainer.PhotoUnreadable` | POR-05 (raised by the infrastructure's sanitizer, not the domain) |
| `Trainer.AlreadySuspended` | SAN-02 |
| `Trainer.NotSuspended` | SAN-04 |
| `Trainer.SuspensionReasonEmpty`, `Trainer.SuspensionReasonTooLong` | SAN-01 |
| `Training.InvalidTitle` | TRG-01 |
| `Training.DuplicateTitle` | TRG-02, TRG-04, XFR-06 |
| `Training.CatalogFull` | QUO-01, STA-02, STA-04 |
| `Training.InvalidDescription`, `Training.InvalidPrerequisites`, `Training.InvalidAcquiredSkills` | TRG-05 |
| `Training.InvalidTopic` | TRG-06 |
| `Training.TransferToSelf` | XFR-03 |
| `Training.RecipientCatalogFull`, `Training.RecipientUnverified` | XFR-05 |
| `Training.UnknownRecipient` | XFR-02 |
| `Training.AlreadyPublished` | STA-04 |
| `Training.AlreadyUnpublished` | STA-03 |
| `Training.TrainerSuspended` | STA-02, STA-04, XFR-04 |
| `Training.RecipientSuspended` | XFR-04 |
| `Training.TrainerUnverified` | STA-02 |
| `Training.AlreadyWithheld` | SAN-06 |
| `Training.NotWithheld` | SAN-08 |
| `Training.Withheld` | SAN-07, STA-04, STA-06, XFR-08 |
| `Training.StillPublished` | STA-06 |
| `Training.WithholdingReasonEmpty`, `Training.WithholdingReasonTooLong` | SAN-05 |
| `Training.InvalidIndicativePrice`, `Training.UnknownVatRate` | TRG-08 |

None is left unplaced. The Catalog also answers two shared codes: `ErrorCodes.NotFound` (404) and `ErrorCodes.ConcurrencyConflict` (412 on an edit with a stale version, 409 on a competing write without a version precondition, including a photo change, publication, transfer, deletion or sanction). See [ADR 0164](../adr/0164-distinguish-a-lost-write-from-a-failed-precondition.md).

HTTP status of each domain refusal, as the controllers of both hosts map it:
- 409 for `DuplicateTitle`, `AlreadyPublished`, `AlreadyUnpublished`, `AlreadySuspended`, `NotSuspended`, `AlreadyWithheld` and `NotWithheld`.
- 400 for every other code, `CatalogFull`, `Withheld` and `StillPublished` included.

## Open questions

| ID | Question | What master does today | Rules it holds back |
|---|---|---|---|
| ~~OPEN-36~~ | May an owner delete a **withheld** training through the API? | ADR 0151: no, `Training.Withheld`; the interdiction and its quota place stay. | STA-06, QUO-02, SAN-07 |
| ~~OPEN-37~~ | Should a **published** training be deletable through the API at all, now the screen only offers deletion once unpublished? | ADR 0151: no, `Training.StillPublished`; the owner withdraws it first, and an erased account still takes every training with it. | STA-06, STA-07 |
| ~~OPEN-38~~ | Must the visitor's reply address on a contact message be a valid address? | ADR 0153: yes, the domain's `Email` rule. | CON-03 |
| ~~OPEN-39~~ | Who is told of a transfer: the recipient, the giver? Must the recipient accept it? | ADR 0155: both are told; the recipient's consent is still not asked. | XFR-07, XFR-09 |
| ~~OPEN-40~~ | Must a training named in a contact message belong to the trainer written to? | ADR 0153: yes, or the message answers 404. | CON-03, CON-07 |
| ~~OPEN-41~~ | What is the longest contact address? | ADR 0153: 320 characters, in `Email` itself. | PRF-05 |
| ~~OPEN-42~~ | May a trainer read another trainer's portrait through the trainer surface, suspended or not? | ADR 0153: no; their own only, and a portrait on offer through the catalog. | POR-09 |
| ~~OPEN-43~~ | Are two titles differing only by case the same title for one trainer, at the database too? | ADR 0154: yes, under a case-insensitive collation the model declares, proven against SQL Server. | TRG-03 |
| ~~OPEN-44~~ | Should a write to somebody else's training answer 404, as Scheduling does (ADR 0122), rather than 403? | ADR 0152: yes, as a read does. | OWN-02 |
| ~~OPEN-45~~ | Should a withheld training's owner be able to edit it, and should a change then reach the administration? | ADR 0151: the edit stays allowed and silent; a review loop is a later decision. | TRG-13 |
| ~~OPEN-46~~ | Should the transfer ask the training's status (e.g. refuse a withheld training)? | ADR 0151: a withheld training is refused (`Training.Withheld`). | XFR-08 |
