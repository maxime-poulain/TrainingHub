# 0219 — Give every training of the development catalog a random price

- **Status:** Accepted
- **Amends:** [0079](0079-build-the-development-catalog-with-the-domain.md), [0125](0125-start-a-session-from-the-price-its-training-suggests.md)
- **Date:** 2026-12-25

## Context

ADR 0125 added the indicative price to a training and left the development catalog without one, its
trainings having been written without a price. The seeder hands `Training.CreateAsync` no price, so
a seeded database shows none on any public training page, and no session of a seeded training starts
from one. Seeing either takes pricing a training by hand first, which is the unexercised state ADR
0079 built the catalog to end.

## Decision

**Every training of the development catalog suggests a price, drawn at random from a constant seed
of its own.**

- **The amount is from 200 to 3,000 euros excluding VAT, in steps of 50.** The rate is one of
  `IndicativePrice.BelgianVatRates`, each as likely as the others.
- **The draw has a generator of its own.** `DevelopmentDataset` draws the prices from a `Random`
  seeded with `PriceSeed`, so no other draw moves: the same count answers the same people, titles,
  dates and states as before.
- **The price is built by the domain.** The seeder passes it through `IndicativePrice.Create`, like
  every other value of the corpus.

## Consequences

- **The public training page and a new session have a price to show** on a seeded database.
- **A database seeded before this decision keeps its trainings without a price.** The seeder skips a
  trainer whose account exists, and overwrites nothing. An empty database gets the prices.
- **A price says nothing about its training.** A one-day introduction may cost more than a long
  advanced course.
- **No seeded training shows the page without a price.** A training created by hand with none does,
  and `CatalogTrainingTests` covers that screen.

## Alternatives considered

**Suggest no price, as before.** Nothing is invented. Rejected: two screens of the product stay
empty on the database that exists to exercise them.

**Write a price into each blueprint of the corpus.** The prices would agree with the content.
Rejected: a random price is enough to exercise the screens, and ninety-six prices to keep
believable would be a cost with no reader.

**Draw the prices from the dataset's one generator.** One seed stays the whole of the randomness.
Rejected: every later draw would move, so a second run on a seeded database would find other
usernames and create a second catalog beside the first.

**Leave a share of the trainings without a price.** The page without a price would stay visible.
Rejected: the development catalog is asked to give each training a price.

## Verification

- `EverySeededTraining_SuggestsAPriceTheDomainAccepts` reads the placed dataset and the compiled
  seeder. It was made to fail by drawing amounts above `IndicativePrice.Ceiling`, and by handing
  `Training.CreateAsync` no price.
- `Build_TheSuggestedPrices_AreRoundAmountsSpreadOverTheRangeAndEveryRate` covers the range, the
  step and the rates.
- `EveryTraining_SuggestsThePriceTheDatasetDrewForIt` reads the two columns back after a seeding.
