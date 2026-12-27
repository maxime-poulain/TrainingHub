# 0229 — Seed the development catalog while it holds fewer than five hundred trainings

- **Status:** Accepted
- **Amends:** [0079](0079-build-the-development-catalog-with-the-domain.md)
- **Date:** 2026-12-27

## Context

ADR 0079 fills a development database with a written catalog of five hundred trainings, behind three
gates: the OpenAPI generation pass, the Development environment and `DevelopmentData:Enabled`, absent
meaning off. Each host's `appsettings.Development.json` carried a `DevelopmentData` section with that
switch, the number of trainings and the password of the seeded accounts.

A clone therefore started with an empty product until somebody found the key. The owner asked for the
opposite: the section leaves `appsettings`, the seeding runs in Development alone, and it runs
whenever the database holds fewer than five hundred trainings.

## Decision

**A development host seeds the catalog whenever its database holds fewer than five hundred
trainings, and no committed configuration names the seeding.**

- **The three gates are the generation pass, the environment and the count.** `CountAsync` over the
  trainings at or above `DevelopmentSeedExtensions.TargetTrainings` leaves the database alone,
  whoever wrote them, drafts and withheld trainings included.
- **A run places the whole dataset and skips the trainers already there.** A database holding
  trainings written by hand can therefore end above five hundred.
- **`DevelopmentData:Enabled` set to `false` turns it off, and absent means on.** No committed
  `appsettings` file names the section. The integration suites set the key, since their hosts run in
  Development over an empty database.
- **The size and the password are constants of the seeder**, `TargetTrainings` and
  `SeededPassword`. The keys `DevelopmentData:Trainings` and `DevelopmentData:Password` are gone.
- **A trainer another host created first is skipped.** Two hosts started over one new database both
  find an account missing, and the unique index on the username refuses the second insert. The
  seeder catches that `DbUpdateException`, confirms the account exists and goes on. Any other refusal
  still stops the host.

## Consequences

- **A first start takes longer**, since the catalog is written before the host answers. On an empty
  database, the layered host answered its liveness probe after forty seconds, migrations included.
- **About a hundred and sixty welcome emails are sent without anybody asking for them**, with some
  twenty sanction notices. A developer whose relay delivers for real turns the seeding off first,
  or the relay holds undeliverable mail against them.
- **A database kept below five hundred runs the seeder at every start**, which finds every trainer
  present and creates nothing.
- **The password is compiled into every build**, which ADR 0079 had kept out of the assemblies. Only
  a Development host creates an account with it.
- **The compose stack seeds too**, since its containers run in Development.

## Alternatives considered

**Keep the switch off by default.** Nothing happens on a machine that was only meant to start.
Rejected: every new database stays empty until somebody reads how to fill it, and the owner asked
for the reverse.

**Create only the trainings missing to reach five hundred.** The database would end at exactly five
hundred. Rejected: the dataset places the same people on every run because it is built whole, and a
partial run would need a second shape of it.

**Keep the password in `appsettings.Development.json`.** No credential sits in an assembly.
Rejected: the seeding was asked to leave that file, and the environment gate is the safety in both
places.

**Hold a SQL Server application lock while seeding.** The second host would wait instead of wasting
the trainers it loses. Rejected: it is provider-specific, the suites that run the seeder over SQLite
could not exercise it, and the unique index already decides who wins.

## Verification

`TheDevelopmentDataset_OnlyOpensInDevelopment` reads the seeder for its gates. It was made to fail by
summing the rows instead of calling `CountAsync`. `NoCommittedConfiguration_NamesTheDevelopmentCatalog`
reads every committed `appsettings` file, and was made to fail by adding a `DevelopmentData` section
to the layered host's Development file.

`DevelopmentSeedExtensionsTests` runs the seeder over SQLite:
`ADatabaseHoldingTheTarget_IsLeftAlone_AndOneShortOfItIsFilled` fails when the count is compared with
`>`, and `ATrainerAnotherHostCreatedFirst_IsSkippedAndTheRestAreCreated` failed before the refused
insert was caught.
