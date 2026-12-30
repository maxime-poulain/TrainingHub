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
