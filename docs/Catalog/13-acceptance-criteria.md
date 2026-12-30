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
