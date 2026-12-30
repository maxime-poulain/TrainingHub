# Catalog acceptance criteria

## STA-11 Draft appearance

1. **Given** a Trainer’s [My trainings list](05-business-rules.md#sta-08-my-trainings)
   with draft, published and withheld cards, **when** the Trainer opens the list,
   **then** the draft card says “Draft” and has a light brass background. Published
   and withheld cards retain their usual appearance.

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| STA-11 | Implemented | #492 | `TrainingsTests.Renders_ADraft_SetsItsCardOnALightBrassOfItsOwn`, `TrainingsTests.EveryCard_SaysItsStatusInWords`, `TrainingsTests.TheStylesheet_MixesTheBrassOfADraftFromTheTheme` |

## Publication scenarios

These examples use the linked rules and their original test citations in both application styles.

1. **Given** an active, verified Trainer and an unused title, **when** the Trainer saves
   only that title as a draft, **then** the draft is created and stays off offer.
   [TRG-02](05-business-rules.md#trg-02-title-uniqueness) · [TRG-14](05-business-rules.md#trg-14-draft-content) · [STA-01](05-business-rules.md#sta-01-creation)
2. **Given** a suspended Trainer with an unverified account, **when** the Trainer creates
   a draft, **then** suspension is the first refusal.
   [STA-02](05-business-rules.md#sta-02-creation-checks)
3. **Given** a title-only draft and available capacity for an eligible owner, **when** the
   owner publishes it, **then** all missing parts are reported and it stays a draft.
   [TRG-15](05-business-rules.md#trg-15-publication-requirements) · [STA-04](05-business-rules.md#sta-04-publication-checks)
4. **Given** a draft, **when** its owner unpublishes it again, **then** the request fails
   with 409 and emits no event.
   [STA-03](05-business-rules.md#sta-03-return-to-draft) · [STA-05](05-business-rules.md#sta-05-repeated-transitions)
5. **Given** a published Training, **when** the owner requests deletion through the API,
   **then** the API refuses with 400 even though the list already omits the action.
   [STA-06](05-business-rules.md#sta-06-deletion) · [STA-07](05-business-rules.md#sta-07-delete-control)
6. **Given** unsaved edits to a published Training, **when** the owner cancels the return
   to draft in the confirmation dialog, **then** the published version remains unchanged.
   [STA-09](05-business-rules.md#sta-09-save-and-change-status) · [STA-10](05-business-rules.md#sta-10-confirm-withdrawal)
7. **Given** nine published Trainings and one withheld Training, **when** the eligible
   owner creates a draft with a valid unused title, **then** creation succeeds at capacity.
   [QUO-02](05-business-rules.md#quo-02-counted-states) · [QUO-04](05-business-rules.md#quo-04-draft-capacity)
8. **Given** nine counted Trainings and two complete drafts with distinct titles,
   **when** their eligible owner publishes both concurrently, **then** one succeeds
   and the other stays a draft with a full-catalog refusal.
   [QUO-01](05-business-rules.md#quo-01-publication-limit) · [QUO-03](05-business-rules.md#quo-03-capacity-checks)

## Content and pricing

1. **Given** a Trainer with a Training titled “First Aid”, **when** the Trainer creates
   another titled “FIRST AID”, **then** the second title is refused as a duplicate.
   [TRG-02](05-business-rules.md#trg-02-title-uniqueness) · [TRG-03](05-business-rules.md#trg-03-letter-case)
2. **Given** an indicative price of €99.99 excluding VAT at 21%, **when** the price
   is displayed, **then** the total is €120.99 alongside the base amount and rate.
   [TRG-08](05-business-rules.md#trg-08-indicative-price-limits) · [TRG-09](05-business-rules.md#trg-09-vat-rounding)
3. **Given** an existing Session priced at €80, **when** the Trainer removes the
   Training’s price suggestion, **then** the Session keeps its €80 price.
   [TRG-10](05-business-rules.md#trg-10-price-changes)
4. **Given** a saved edit, **when** another edit uses the previous version,
   **then** the API returns 412 and the first edit remains in place.
   [TRG-12](05-business-rules.md#trg-12-edit-version)

## Public discovery

1. **Given** the offered titles “Cloud Design” and “Cloud Computing”, **when** a visitor
   searches for “clo des”, **then** only “Cloud Design” matches both prefixes.
   [DSC-04](05-business-rules.md#dsc-04-search-terms) · [DSC-05](05-business-rules.md#dsc-05-search-scope)
2. **Given** a result on both selected topics, **when** the visitor filters by those
   topics together, **then** that Training appears only once.
   [DSC-06](05-business-rules.md#dsc-06-topic-filters)
3. **Given** an indexed Training just returned to draft without a description,
   **when** a visitor requests the detail page before the index catches up,
   **then** the page returns 404.
   [DSC-03](05-business-rules.md#dsc-03-index-updates)

## Portrait access

1. **Given** a portrait of 5,242,881 bytes within the request body limit, **when**
   the Trainer uploads it, **then** the file fails with `Trainer.PhotoTooLarge`.
   [POR-02](05-business-rules.md#por-02-upload-size)
2. **Given** a Trainer with a public offer and an unstamped legacy portrait,
   **when** a visitor requests the portrait, **then** no image is served.
   [POR-06](05-business-rules.md#por-06-privacy-and-dimensions) · [POR-08](05-business-rules.md#por-08-public-eligibility)
3. **Given** a replacement portrait with a new identity, **when** a visitor opens
   the previous public photo address, **then** it no longer resolves.
   [POR-07](05-business-rules.md#por-07-replacement-and-removal) · [DSC-12](05-business-rules.md#dsc-12-public-portrait-access)

## Profiles and access

1. **Given** a Member with no Trainer profile, **when** two valid requests to become
   a Trainer race, **then** one creates the profile and the other returns 409.
   [PRF-01](05-business-rules.md#prf-01-becoming-a-trainer) · [PRF-02](05-business-rules.md#prf-02-one-profile-per-account)
2. **Given** an active Trainer whose sign-in and contact addresses are different,
   **when** the Trainer changes the contact address, **then** the sign-in address stays unchanged.
   [PRF-06](05-business-rules.md#prf-06-contact-and-sign-in-addresses)
3. **Given** an active Trainer, **when** they request another Trainer’s Training by ID
   through the owner route, **then** they receive the same 404 as for an unknown ID.
   [OWN-02](05-business-rules.md#own-02-ownership-checks)
4. **Given** a suspended Trainer, **when** they read their own profile, **then** they
   can see their standing and the reason for suspension.
   [PRF-11](05-business-rules.md#prf-11-reading-the-profile) · [OWN-03](05-business-rules.md#own-03-suspended-access)
5. **Given** a suspended Trainer with a published Training, **when** they request
   unpublication, **then** the API returns 403 with an empty body.
   [OWN-03](05-business-rules.md#own-03-suspended-access)
6. **Given** a suspended Trainer, **when** they erase their account with the current
   password, **then** their profile and Trainings disappear in the same commit.
   [PRF-12](05-business-rules.md#prf-12-account-erasure) · [PRF-13](05-business-rules.md#prf-13-owned-trainings-on-erasure)

## Sanctions and administration

1. **Given** a suspended Trainer with a draft, a published Training and a withheld
   Training, **when** an administrator reinstates them, **then** the three states
   stay unchanged and only the published Training returns to public view after indexing.
   [SAN-04](05-business-rules.md#san-04-reinstatement) · [DSC-03](05-business-rules.md#dsc-03-index-updates)
2. **Given** a Training withheld after publication, **when** an administrator releases
   it, **then** it becomes a draft without a withholding reason. Publication remains
   the owner’s decision.
   [SAN-08](05-business-rules.md#san-08-release)
3. **Given** a suspended Trainer with an existing reason, **when** an administrator
   attempts a second suspension with a different valid reason, **then** the API
   returns 409 and preserves the first reason.
   [SAN-02](05-business-rules.md#san-02-repeated-suspension)
4. **Given** an administrator, **when** they request 101 Trainers per page,
   **then** the request fails instead of silently returning 100 rows.
   [ADL-01](05-business-rules.md#adl-01-trainer-list) · [ADL-03](05-business-rules.md#adl-03-page-boundaries)
5. **Given** a Trainer token, **when** the caller requests the administrative
   Training list, **then** the API returns 403.
   [ADL-02](05-business-rules.md#adl-02-training-list) · [ADL-04](05-business-rules.md#adl-04-list-access)

## Transfer outcomes

1. **Given** a published Training and an eligible recipient with room and a free title,
   **when** its owner transfers it, **then** the recipient alone owns the unchanged
   Training. [XFR-01](05-business-rules.md#xfr-01-change-of-owner)
2. **Given** a withheld Training and a distinct recipient who is suspended,
   **when** an active owner attempts the transfer, **then** the domain returns
   `Training.Withheld` before checking the recipient’s standing.
   [XFR-08](05-business-rules.md#xfr-08-withheld-training)
3. **Given** a recipient with an unverified account and ten counted Trainings,
   **when** an eligible owner transfers a published Training to that recipient,
   **then** the first refusal is `Training.RecipientUnverified`.
   [XFR-05](05-business-rules.md#xfr-05-recipient-verification-and-capacity)
4. **Given** a published Session of the former owner with enrolled Participants,
   **when** Scheduling handles the transfer, **then** the Session remains available
   to those Participants and closes to new enrollments.
   [FCT-02](11-integration-contracts.md#fct-02-scheduling-consumers) · [INT-01 and INT-02](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts)

The [draft transfer observation](05-business-rules.md#xfr-07-observed-draft-transfer-behavior)
remains separate from these acceptance scenarios.

## Contact and notices

1. **Given** a visitor and a Trainer with no current offer, **when** the visitor
   submits a valid message, **then** the API returns 404 and publishes no fact.
   [CON-02](05-business-rules.md#con-02-unavailable-trainer)
2. **Given** an otherwise valid message with a filled honeypot, **when** the API
   receives it, **then** the caller receives 202 and no message is sent.
   [CON-04](05-business-rules.md#con-04-honeypot)
3. **Given** a message accepted for an existing Trainer and a Training taken off
   offer before delivery, **when** the email is sent, **then** it omits the Training.
   [CON-07](05-business-rules.md#con-07-delivery-checks)
4. **Given** an owner with different contact and account addresses, **when** an
   administrator withholds the Training, **then** the owner’s account address
   receives the title and reason. [NTF-05](05-business-rules.md#ntf-05-withholding)
5. **Given** a pending sanction notice for a missing account, **when** the consumer
   handles it, **then** it logs the skip without scheduling a retry.
   [NTF-07](05-business-rules.md#ntf-07-missing-account)
6. **Given** two Trainers with different account languages, **when** their transfer
   notices are delivered, **then** each receives the message in their own language.
   [NTF-08](05-business-rules.md#ntf-08-transfer-recipients)
