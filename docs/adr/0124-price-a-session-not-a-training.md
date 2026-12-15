# 0124 — Price a session, not a training

- **Status:** Accepted
- **Date:** 2026-12-15

## Context

Participants will enroll in sessions and pay when they enroll, so a session needs a price. Two
places could hold it. The training, in the Catalog, is what a trainer describes and a visitor reads.
The session, in Scheduling, is what a participant joins: given days, a given place, a given trainer.

The business answered by the way prices behave. The same training costs more in one season than in
another, or in one city than in another. A price fixed on the training could not say so. Changing
it in the Catalog would also change, after the fact, what sessions already offered for enrollment
cost.

## Decision

**The price a participant pays belongs to the session, not to the training.**

- **`Price` is a value object of Scheduling:**
  - an amount excluding VAT, in euros, to the cent, from 0 to 100,000;
  - a VAT rate among the four Belgian ones: 0, 6, 12 or 21 percent;
  - the VAT and the amount including it are computed, rounded to the cent half away from zero.

  It is stored excluding VAT with its rate, as an invoice states it. Zero is a free session, and
  0 % covers a training exempt from VAT. One price covers the whole session, on site or remote.
- **`TrainingSession.Price`** is set by `ChangePrice`:
  - an edit under `If-Match`, like the rest of the description;
  - required to publish (`TrainingSession.NoPrice`);
  - frozen by the first enrollment (`TrainingSession.PriceFrozen`), like the enrollment period and
    the minimum, so everybody who joins a session pays the same.
- **The price is mapped as two columns**, `PriceExcludingVat` and `VatRate`, a complex property
  nullable as a pair (ADR 0032). The computed amounts are read, never stored.
- **The Catalog keeps no price a participant pays.** A training may later carry an indicative
  price, offered to a new session as a default, but what an enrollment is sold at is read from the
  session and nowhere else.

## Consequences

- **Each session states its own price**, and a trainer can offer the same training at different
  prices across the year or across places.
- **An enrollment will freeze the session's price at the moment it is taken.** Since the price
  cannot change once somebody enrolled, the frozen price is the session's for every participant.
  Keeping it on the enrollment still makes a refund independent of the session.
- **A trainer must now price a draft before publishing it.** The empty-draft refusal lists one more
  missing piece.

## Alternatives considered

- **Price the training.** Rejected: one price for every session cannot vary by season or place,
  and changing it would reprice sessions already offered.
- **Store the amount including VAT, with no rate.** Rejected: no invoice can be drawn from it, and
  the VAT would have to be recovered from a rounded total.
- **Any rate from 0 to 100 %.** Rejected: nothing would check that the rate exists. The four
  Belgian rates are the ones a training sold here carries.
- **Let the price change after enrollments, for new ones only.** Rejected by the business: a
  session costs the same for everybody in it.

## Verification

- `TrainingSessionPriceTests` covers the value object and the session's price:
  - the bounds and the cent;
  - the four rates;
  - the computed VAT;
  - a session refused for publication without a price;
  - a price frozen by the first enrollment.
- `TheSeatPrice_LivesOnTheSession_AndNowhereInTheCatalog` was made to fail by giving `Training` a
  `Price`.
