# 0220 — Fill a development database with trainings that are all on offer

- **Status:** Accepted
- **Amends:** [0079](0079-build-the-development-catalog-with-the-domain.md), [0156](0156-hold-the-accounts-doors-by-length-lockout-and-a-window-per-visitor.md)
- **Date:** 2026-12-25

## Context

The seeder of ADR 0079 unpublishes some of its trainings, withholds others and suspends some of its
trainers, so that a developer's catalog shows only part of what was written. Its corpus holds
ninety-six trainings across twelve areas, which repeat visibly over a hundred and sixty trainers.
The development password of ADR 0156 is long to type.

## Decision

**Every training a development database is filled with is on offer: the seeder unpublishes and
withholds nothing and suspends nobody.**

- **The Development file switches the seeder on.** `DevelopmentData:Enabled` is `false` in
  `appsettings.json` and `true` in `appsettings.Development.json`, on both hosts. The test host
  switches it off.
- **The corpus grows to hundreds of titles over two dozen areas.** Biographies, teaching notes and
  names grow with it. The seeder draws from it deterministically, and `POST /DevelopmentCatalog`
  (ADR 0219) at random.
- **Development accounts use `totototototo`.** It is twelve characters, so it passes the policy of
  ADR 0156 as written. `DevelopmentData:Password` carries it on both hosts.

## Consequences

- The catalog shows every seeded training.
- The administration screens have no seeded example of a withheld training or a suspended trainer.
  Sanctioning one by hand takes one click.
- A database seeded before this change keeps its old accounts, states and password. The seeder adds
  the new people beside them.
- Every host started in Development fills an empty database, containers included. Two hosts
  starting together on one empty database can collide on an account, and the one that fails needs
  a restart.
- The password is weak. It opens accounts on a developer's machine alone.

## Alternatives considered

**Keep the hidden minority.** Every administrative filter had something to show. Rejected: the
developer asks to see every training.

**Make the shares configurable.** Both needs would be met. Rejected: a setting nobody asked for,
with a second path to test.

## Verification

`TheDevelopmentSeeder_HidesNothingItCreates` reads the seeder for the three calls that would hide a
training. It was made to fail by unpublishing a training inside `CreateTrainingAsync`.
`EverythingSeeded_IsOnOffer` runs the seeder and reads back every status.
`TheSeededPassword_SatisfiesTheProductionPolicy` holds the committed password to the policy.
