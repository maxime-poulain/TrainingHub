# Catalog — business rules

The [Catalog directory](../Catalog/05-business-rules.md) lists all 114 entries.
Use the [original section links](#rules) below to reach each current definition,
delivery status, source and test reference. This page retains the overview,
glossary, error codes and decision history for existing links.

See [Identity & Access](../IdentityAndAccess/05-business-rules.md) for accounts and sign-in
and [Scheduling](../Scheduling/05-business-rules.md) for Sessions and enrollments.
The [status guide](README.md#how-to-read-a-rule) explains delivery labels.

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
  - Creates trainings, as drafts or published at once, but only once their account's address is verified.
  - Edits their own trainings, publishes them, takes them back to a draft, deletes and transfers them, and reads their own list and their standing.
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

`TrainingStatus` is `Draft`, `Published` or `Withheld` (a closed class, not an enum). A draft is what its trainer keeps to themselves: never finished, or taken back from the catalog. It needs a title alone, and a published training is always complete (ADR 0226). "On offer" (visible to the public) is not a status. It is composed as `Published` **and** the owner `Active`, and never stored on the training (ADR 0050).

| Stage | How the code says it | What moves the training there |
|---|---|---|
| Draft | `TrainingStatus.Draft` | `Training.CreateDraftAsync` by its owner: an active trainer, account verified, title free for that trainer. Everything but the title may be missing, and the quota is not asked. |
| Published | `TrainingStatus.Published` + `FirstPublishedOn` | `Training.CreateAsync` at once, or `Training.PublishAsync` from `Draft`: active owner, quota not full, nothing missing. The first publication is dated, and later ones keep that date. |
| Back to a draft | `TrainingStatus.Draft` | `Training.Unpublish` by the owner, from `Published`. Keeps its title (still taken) and its content, and frees its place in the quota. Also where `Release` lands. |
| Withheld (kept back by the administration) | `TrainingStatus.Withheld` + `WithholdingReason` | `Training.Withhold(reason)` by an administrator, from `Published` or `Draft`. The owner can neither publish it nor take it back to a draft; it keeps its place in the quota. |
| Released | `TrainingStatus.Draft`, reason cleared | `Training.Release` by an administrator. Never back to `Published`: publishing again is the owner's call. |
| Hidden with its owner | Status unchanged; owner `TrainerStatus.Suspended` | Suspending the trainer. Nothing is written on the training; reinstating shows exactly what was published before. |
| Transferred | `Training.TrainerId` changes; status unchanged | `TrainingTransferDomainService.TransferAsync` changes the owner of a published training or a draft. A withheld training cannot be transferred (ADR 0151). |
| Deleted | Row removed; `TrainingDeletedDomainEvent` | `Training.MarkForDeletion` allows the owner to delete only a `Draft` (`DELETE /Training/{id}`). Account erasure uses `Training.EraseWithItsTrainer` in any state (ADR 0151). |

### A trainer's life

| Stage | How the code says it | What moves the trainer there |
|---|---|---|
| Active (born) | `TrainerStatus.Active` | `Trainer.Create`, through `POST /Auth/become-trainer` by a member who is not yet a trainer (one trainer per account). |
| Suspended | `TrainerStatus.Suspended` + `SuspensionReason` | `Trainer.Suspend(reason)` by an administrator. Their whole catalog leaves public view; their writes are refused; their Scheduling sessions are withdrawn (Scheduling INT-06). |
| Reinstated | `TrainerStatus.Active`, reason cleared | `Trainer.Reinstate` by an administrator. The catalog comes back exactly as it was; canceled sessions do not (Scheduling INT-07). |
| Erased | Row removed; `TrainerDeletedDomainEvent` | `Trainer.MarkForDeletion` when the member erases their own account (`POST /Auth/erase-account`, password required). Takes every training and the portrait with it. Final. |

### What the Catalog does not do (yet)

All verified in the code:

- No private copy of the changes to a published training: a change is public as soon as it is saved, unless the training goes back to a draft first (ADR 0226).
- No review before publication, no publication at a chosen date and no automatic save.
- No date, session, capacity or seat price on a training: only an optional indicative price (ADR 0124).
- No appeal, no review loop and no notice to the administration when a sanctioned trainer or training changes. A suspended trainer cannot edit anyway (ADR 0053).
- No notice when a training is released (`AdministrativeNoticeTest.ReleasingATraining_NotifiesNobody`), published, taken back to a draft or deleted. A transfer does notify both trainers (NTF-08, ADR 0155).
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
| Description, prerequisites, acquired skills | What the training covers, needs and gives, each at most 500 characters. A draft may leave them out, a published training has all three: `TrainingDescription`, `TrainingPrerequisites`, `AcquiredSkills`. |
| Topic (shelf) | A subject from a closed set of sixteen a training is filed under: `Topic`. |
| Indicative price | What a training usually costs as its trainer suggests it, excluding VAT, with a Belgian VAT rate; never what a participant pays: `IndicativePrice`. |
| Training status | `Draft` (kept by its owner), `Published`, `Withheld` (kept back by the administration): `TrainingStatus`. |
| Draft | A training its owner keeps to themselves, finished or not, created that way or taken back from the catalog: `TrainingStatus.Draft`. |
| First publication | The instant a training was published for the first time, kept when it goes back to a draft and is published again: `Training.FirstPublishedOn`. |
| Withholding reason | The administration's written reason for withholding a training, 1 to 500 characters: `WithholdingReason`. |
| On offer | Visible to the public: `Published` and its trainer `Active`. Composed, never stored: search index flags `IsPublished` and `IsTrainerHidden`; for Scheduling, `ITrainingOfferQuery`. |
| Quota | A trainer with ten or more published and withheld trainings in total can neither publish nor receive a training, and may still write drafts (QUO-01–04). See `Training.MaximumPerTrainer`, `TrainingCountsTowardTheQuotaSpecification` and `ITrainingCounter`. |
| Transfer | Handing a training to another trainer: `TrainingTransferDomainService`. |
| Verified | The trainer's account has confirmed its email address: `ITrainerVerification` (reads Identity's `EmailConfirmed`). |
| Search index | The read model of what a visitor may see: `TrainingSearchEntry` (title, owner, first publication, `IsPublished`, `IsTrainerHidden`), with its words (`TrainingSearchTerm`) and topics (`TrainingSearchTopic`). |
| Facet | How many offered trainings a topic holds, for the term typed: `TopicFacetDto`. |
| Order | `Newest` (default, by first publication) or `Title`: `CatalogOrder`. |
| Contact message | A visitor's message to an offering trainer, carried as a fact and emailed to the contact address: `TrainerContactedIntegrationEvent`. |
| Fact | What the Catalog publishes after a commit through its outbox: `TrainerCreated`, `TrainerContactEmailChanged`, `TrainerSuspended`, `TrainerReinstated`, `TrainerDeleted`, `TrainerContacted`, `TrainingCreated`, `TrainingEdited`, `TrainingPublished`, `TrainingUnpublished`, `TrainingWithheld`, `TrainingTransferred`, `TrainingDeleted` (each `...IntegrationEvent`). |
| Notice | An email the Catalog's facts cause, composed by `INotificationComposer` in the recipient's language: `Welcome`, `ContactEmailChanged`, `Suspension`, `Reinstatement`, `Withholding`, `ContactMessage`. |

## Rules

### 1. Trainer: becoming one, profile, erasure (PRF)

Moved to the Catalog guide.

- [PRF-01 · Becoming a Trainer](../Catalog/05-business-rules.md#prf-01-becoming-a-trainer)
- [PRF-02 · One profile per account](../Catalog/05-business-rules.md#prf-02-one-profile-per-account)
- [PRF-03 · Eligible callers](../Catalog/05-business-rules.md#prf-03-eligible-callers)
- [PRF-04 · First and last names](../Catalog/05-business-rules.md#prf-04-first-and-last-names)
- [PRF-05 · Contact address validation](../Catalog/05-business-rules.md#prf-05-contact-address-validation)
- [PRF-06 · Contact and sign-in addresses](../Catalog/05-business-rules.md#prf-06-contact-and-sign-in-addresses)
- [PRF-07 · Optional biography](../Catalog/05-business-rules.md#prf-07-optional-biography)
- [PRF-08 · Profile replacement](../Catalog/05-business-rules.md#prf-08-profile-replacement)
- [PRF-09 · Profile version](../Catalog/05-business-rules.md#prf-09-profile-version)
- [PRF-10 · Profile change events](../Catalog/05-business-rules.md#prf-10-profile-change-events)
- [PRF-11 · Reading the profile](../Catalog/05-business-rules.md#prf-11-reading-the-profile)
- [PRF-12 · Account erasure](../Catalog/05-business-rules.md#prf-12-account-erasure)
- [PRF-13 · Owned Trainings on erasure](../Catalog/05-business-rules.md#prf-13-owned-trainings-on-erasure)
- [PRF-14 · Portrait cleanup](../Catalog/05-business-rules.md#prf-14-portrait-cleanup)

### 2. Portrait (POR)

Moved to the Catalog guide.

- [POR-01 · Nonempty file](../Catalog/05-business-rules.md#por-01-nonempty-file)
- [POR-02 · Upload size](../Catalog/05-business-rules.md#por-02-upload-size)
- [POR-03 · Supported formats](../Catalog/05-business-rules.md#por-03-supported-formats)
- [POR-04 · Declared media type](../Catalog/05-business-rules.md#por-04-declared-media-type)
- [POR-05 · Damaged images](../Catalog/05-business-rules.md#por-05-damaged-images)
- [POR-06 · Privacy and dimensions](../Catalog/05-business-rules.md#por-06-privacy-and-dimensions)
- [POR-07 · Replacement and removal](../Catalog/05-business-rules.md#por-07-replacement-and-removal)
- [POR-08 · Public eligibility](../Catalog/05-business-rules.md#por-08-public-eligibility)
- [POR-09 · Owner access](../Catalog/05-business-rules.md#por-09-owner-access)

### 3. Training content (TRG)

Moved to the Catalog guide.

- [TRG-01 · Title length](../Catalog/05-business-rules.md#trg-01-title-length)
- [TRG-02 · Title uniqueness](../Catalog/05-business-rules.md#trg-02-title-uniqueness)
- [TRG-03 · Letter case](../Catalog/05-business-rules.md#trg-03-letter-case)
- [TRG-04 · Concurrent title conflicts](../Catalog/05-business-rules.md#trg-04-concurrent-title-conflicts)
- [TRG-05 · Text limits](../Catalog/05-business-rules.md#trg-05-text-limits)
- [TRG-06 · Accepted topics](../Catalog/05-business-rules.md#trg-06-accepted-topics)
- [TRG-07 · Topic selection](../Catalog/05-business-rules.md#trg-07-topic-selection)
- [TRG-08 · Indicative price limits](../Catalog/05-business-rules.md#trg-08-indicative-price-limits)
- [TRG-09 · VAT rounding](../Catalog/05-business-rules.md#trg-09-vat-rounding)
- [TRG-10 · Price changes](../Catalog/05-business-rules.md#trg-10-price-changes)
- [TRG-11 · Validation failures](../Catalog/05-business-rules.md#trg-11-validation-failures)
- [TRG-12 · Edit version](../Catalog/05-business-rules.md#trg-12-edit-version)
- [TRG-13 · Editing a withheld Training](../Catalog/05-business-rules.md#trg-13-editing-a-withheld-training)
- [TRG-14 · Draft content](../Catalog/05-business-rules.md#trg-14-draft-content)
- [TRG-15 · Publication requirements](../Catalog/05-business-rules.md#trg-15-publication-requirements)

### 4. Training lifecycle (STA)

Moved to the Catalog guide.

- [STA-01 · Creation](../Catalog/05-business-rules.md#sta-01-creation)
- [STA-02 · Creation checks](../Catalog/05-business-rules.md#sta-02-creation-checks)
- [STA-03 · Return to draft](../Catalog/05-business-rules.md#sta-03-return-to-draft)
- [STA-04 · Publication checks](../Catalog/05-business-rules.md#sta-04-publication-checks)
- [STA-05 · Repeated transitions](../Catalog/05-business-rules.md#sta-05-repeated-transitions)
- [STA-06 · Deletion](../Catalog/05-business-rules.md#sta-06-deletion)
- [STA-07 · Delete control](../Catalog/05-business-rules.md#sta-07-delete-control)
- [STA-08 · My trainings](../Catalog/05-business-rules.md#sta-08-my-trainings)
- [STA-09 · Save and change status](../Catalog/05-business-rules.md#sta-09-save-and-change-status)
- [STA-10 · Confirm withdrawal](../Catalog/05-business-rules.md#sta-10-confirm-withdrawal)
- [STA-11 · Draft appearance](../Catalog/13-acceptance-criteria.md#sta-11-draft-appearance)

### 5. Catalog quota (QUO)

Moved to the Catalog guide.

- [QUO-01 · Publication limit](../Catalog/05-business-rules.md#quo-01-publication-limit)
- [QUO-02 · Counted states](../Catalog/05-business-rules.md#quo-02-counted-states)
- [QUO-03 · Capacity checks](../Catalog/05-business-rules.md#quo-03-capacity-checks)
- [QUO-04 · Draft capacity](../Catalog/05-business-rules.md#quo-04-draft-capacity)

### 6. Transfer (XFR)

Moved to the Catalog guide.

- [XFR-01 · Change of owner](../Catalog/05-business-rules.md#xfr-01-change-of-owner)
- [XFR-02 · Recipient identifier](../Catalog/05-business-rules.md#xfr-02-recipient-identifier)
- [XFR-03 · Transfer to self](../Catalog/05-business-rules.md#xfr-03-transfer-to-self)
- [XFR-04 · Standing of both Trainers](../Catalog/05-business-rules.md#xfr-04-standing-of-both-trainers)
- [XFR-05 · Recipient verification and capacity](../Catalog/05-business-rules.md#xfr-05-recipient-verification-and-capacity)
- [XFR-06 · Title conflict](../Catalog/05-business-rules.md#xfr-06-title-conflict)
- [XFR-07 · Observed draft transfer behavior](../Catalog/05-business-rules.md#xfr-07-observed-draft-transfer-behavior)
- [XFR-08 · Withheld Training](../Catalog/05-business-rules.md#xfr-08-withheld-training)
- [XFR-09 · Transfer notices](../Catalog/05-business-rules.md#xfr-09-transfer-notices)
- [XFR-10 · API access](../Catalog/05-business-rules.md#xfr-10-api-access)

### 7. Who may do what (OWN)

Moved to the Catalog guide.

- [OWN-01 · Trainer access](../Catalog/05-business-rules.md#own-01-trainer-access)
- [OWN-02 · Ownership checks](../Catalog/05-business-rules.md#own-02-ownership-checks)
- [OWN-03 · Suspended access](../Catalog/05-business-rules.md#own-03-suspended-access)
- [OWN-04 · Restored access](../Catalog/05-business-rules.md#own-04-restored-access)
- [OWN-05 · Account verification](../Catalog/05-business-rules.md#own-05-account-verification)
- [OWN-06 · Administrative access](../Catalog/05-business-rules.md#own-06-administrative-access)

### 8. Sanctions (SAN)

Moved to the Catalog guide.

- [SAN-01 · Suspension reason](../Catalog/05-business-rules.md#san-01-suspension-reason)
- [SAN-02 · Repeated suspension](../Catalog/05-business-rules.md#san-02-repeated-suspension)
- [SAN-03 · Suspension effects](../Catalog/05-business-rules.md#san-03-suspension-effects)
- [SAN-04 · Reinstatement](../Catalog/05-business-rules.md#san-04-reinstatement)
- [SAN-05 · Withholding reason](../Catalog/05-business-rules.md#san-05-withholding-reason)
- [SAN-06 · Repeated withholding](../Catalog/05-business-rules.md#san-06-repeated-withholding)
- [SAN-07 · Withholding effects](../Catalog/05-business-rules.md#san-07-withholding-effects)
- [SAN-08 · Release](../Catalog/05-business-rules.md#san-08-release)
- [SAN-09 · Reason lifetime](../Catalog/05-business-rules.md#san-09-reason-lifetime)
- [SAN-10 · Audit history](../Catalog/05-business-rules.md#san-10-audit-history)

### 9. Administration lists (ADL)

Moved to the Catalog guide.

- [ADL-01 · Trainer list](../Catalog/05-business-rules.md#adl-01-trainer-list)
- [ADL-02 · Training list](../Catalog/05-business-rules.md#adl-02-training-list)
- [ADL-03 · Page boundaries](../Catalog/05-business-rules.md#adl-03-page-boundaries)
- [ADL-04 · List access](../Catalog/05-business-rules.md#adl-04-list-access)

### 10. Public catalog (DSC)

Moved to the Catalog guide.

- [DSC-01 · Anonymous access](../Catalog/05-business-rules.md#dsc-01-anonymous-access)
- [DSC-02 · Public visibility](../Catalog/05-business-rules.md#dsc-02-public-visibility)
- [DSC-03 · Index updates](../Catalog/05-business-rules.md#dsc-03-index-updates)
- [DSC-04 · Search terms](../Catalog/05-business-rules.md#dsc-04-search-terms)
- [DSC-05 · Search scope](../Catalog/05-business-rules.md#dsc-05-search-scope)
- [DSC-06 · Topic filters](../Catalog/05-business-rules.md#dsc-06-topic-filters)
- [DSC-07 · Result order](../Catalog/05-business-rules.md#dsc-07-result-order)
- [DSC-08 · Pagination](../Catalog/05-business-rules.md#dsc-08-pagination)
- [DSC-09 · Topic counts](../Catalog/05-business-rules.md#dsc-09-topic-counts)
- [DSC-10 · Training page](../Catalog/05-business-rules.md#dsc-10-training-page)
- [DSC-11 · Trainer page](../Catalog/05-business-rules.md#dsc-11-trainer-page)
- [DSC-12 · Public portrait access](../Catalog/05-business-rules.md#dsc-12-public-portrait-access)

### 11. Contacting a trainer (CON)

Moved to the Catalog guide.

- [CON-01 · Private contact](../Catalog/05-business-rules.md#con-01-private-contact)
- [CON-02 · Unavailable Trainer](../Catalog/05-business-rules.md#con-02-unavailable-trainer)
- [CON-03 · Message fields](../Catalog/05-business-rules.md#con-03-message-fields)
- [CON-04 · Honeypot](../Catalog/05-business-rules.md#con-04-honeypot)
- [CON-05 · Rate limits](../Catalog/05-business-rules.md#con-05-rate-limits)
- [CON-06 · Visitor challenge](../Catalog/05-business-rules.md#con-06-visitor-challenge)
- [CON-07 · Delivery checks](../Catalog/05-business-rules.md#con-07-delivery-checks)

### 12. Notices (NTF)

Moved to the Catalog guide.

- [NTF-01 · Welcome](../Catalog/05-business-rules.md#ntf-01-welcome)
- [NTF-02 · Contact address change](../Catalog/05-business-rules.md#ntf-02-contact-address-change)
- [NTF-03 · Suspension](../Catalog/05-business-rules.md#ntf-03-suspension)
- [NTF-04 · Reinstatement](../Catalog/05-business-rules.md#ntf-04-reinstatement)
- [NTF-05 · Withholding](../Catalog/05-business-rules.md#ntf-05-withholding)
- [NTF-06 · Release](../Catalog/05-business-rules.md#ntf-06-release)
- [NTF-07 · Missing account](../Catalog/05-business-rules.md#ntf-07-missing-account)
- [NTF-08 · Transfer recipients](../Catalog/05-business-rules.md#ntf-08-transfer-recipients)

### 13. Facts and questions for other contexts (FCT)

Moved to the Catalog guide.

- [FCT-01 · Search index consumers](../Catalog/12-technical-architecture.md#fct-01-search-index-consumers)
- [FCT-02 · Scheduling consumers](../Catalog/11-integration-contracts.md#fct-02-scheduling-consumers)
- [FCT-03 · Outbox delivery](../Catalog/12-technical-architecture.md#fct-03-outbox-delivery)
- [FCT-04 · Catalog query ports](../Catalog/11-integration-contracts.md#fct-04-catalog-query-ports)

## Error codes

Every code of `TrainerErrorCodes` (14) and `TrainingErrorCodes` (25) is placed:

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
| `Training.CatalogFull` | QUO-01, QUO-04, STA-02, STA-04 |
| `Training.InvalidDescription`, `Training.InvalidPrerequisites`, `Training.InvalidAcquiredSkills` | TRG-05 |
| `Training.InvalidTopic` | TRG-06 |
| `Training.Incomplete` | TRG-15, STA-02, STA-04 |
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
- 400 for every other code, `CatalogFull`, `Incomplete`, `Withheld` and `StillPublished` included.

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
