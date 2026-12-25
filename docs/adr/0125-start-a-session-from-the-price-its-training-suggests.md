# 0125 — Start a session from the price its training suggests

- **Status:** Accepted — amended by [0219](0219-give-every-training-of-the-development-catalog-a-random-price.md): each training of the development catalog now suggests a price
- **Date:** 2026-12-15

## Context

ADR 0124 put the price a participant pays on the session. Two needs were left open by that record.

- **A visitor reading the catalog sees no price at all.** The catalog describes trainings, and a
  visitor deciding whether a training is worth looking into wants to know its order of magnitude
  before any session is planned.
- **A trainer prices every session by hand**, although most sessions of one training cost the same.

Both point at the training. But the training must not become the price of a seat again: ADR 0124
rejected that because one price cannot vary by season or place, and because changing it would
reprice sessions already offered. The training sits in the Catalog, and the session in Scheduling,
which never references the Catalog (ADR 0109).

## Decision

**A training may suggest a price; a new session starts from it and keeps its own from then on.**

- **`IndicativePrice` is a value object of the Catalog**, optional on `Training`:
  - an amount excluding VAT, in euros, to the cent, from 0 to 100,000;
  - a VAT rate among the four Belgian ones: 0, 6, 12 or 21 percent;
  - the amount including VAT is computed, rounded to the cent half away from zero.

  It has the session's rules, written again in the Catalog's own type rather than shared, because
  one context never references another and each aggregate owns the codes it raises
  (`Training.InvalidIndicativePrice`, `Training.UnknownVatRate`, ADR 0015). Its name says it is a
  suggestion, and ADR 0124's rule still refuses a `Price` in the Catalog.
- **The trainer sets it in the training's form**, in the creation and the edition alike. Leaving it
  empty suggests nothing, which is not a free training. An edit states the whole training, so an
  edit that sends no price withdraws the suggestion.
- **The public catalog shows it**, on the training's page only: the amount including VAT first,
  because that is what a visitor pays, then the amount excluding it.
- **Scheduling asks for it through `ITrainingIndicativePriceQuery`**, a third question declared
  where no context is named and answered by the Catalog's infrastructure alone (ADR 0116). It
  answers plain numbers, read from the write model so a price set a moment ago is the one a new
  session starts from.
- **It is asked once, when a session is created.** Both creation use cases ask
  `StartingPriceFactory`, which judges the numbers with the session's own `Price.Create` and hands
  the result to `TrainingSession.CreateDraft`. From then on the price is the session's: the
  trainer changes it with `ChangePrice`, and a training that suggests another price later
  reprices nothing. A suggestion the session's rules refuse is no suggestion, and the draft is
  created without a price.

## Consequences

- **A visitor sees an order of magnitude before any session exists**, and a trainer prices most
  sessions without typing anything.
- **What a participant pays is still read from the session alone.** The suggestion never reaches an
  enrollment.
- **The rates and the bounds are written twice**, once per context. Should Belgium change a rate,
  both types change together; a refused suggestion only costs a trainer one edit of their draft.
- **The development catalog suggests no price**: its five hundred trainings were written without
  one, and inventing numbers for them would be data nobody wrote.

## Alternatives considered

- **No price on the training.** Rejected: the catalog would say nothing about cost until a session
  is planned, and every session would be priced from nothing.
- **Make the session follow the training's price until it is changed.** Rejected: changing the
  training would reprice drafts and published sessions behind their trainer's back, the very thing
  ADR 0124 refused.
- **Share one VAT type in the kernel.** Rejected: the kernel holds no business concept beyond the
  account identifier (ADR 0112), and the two contexts agree on the rates because the law sets
  them, not because one depends on the other.
- **Ask the search index.** Rejected: the index learns of an edit only once the outbox delivered it,
  so a session created right after a price was set would miss it (ADR 0119).
- **Show it on every search result.** Deferred: it would extend the search index and its projection,
  and the page of the training is where a visitor decides.

## Verification

- `IndicativePriceTests` covers the bounds, the cent, the rates and the amount including VAT;
  `TrainingTests` covers a price kept on creation, replaced and withdrawn by an edit, and kept by a
  refused edit.
- `TrainingIndicativePriceStorageTests` and `TrainingIndicativePriceQueryTests` read the two
  nullable columns back as a price, or as none.
- Both stacks' creation tests start a session from a suggested price, from none, and from one the
  session refuses.
- `TheSuggestedPrice_IsAskedOnlyWhenASessionIsCreated` was made to fail by asking for the
  suggestion from the use case that changes a session's price.
