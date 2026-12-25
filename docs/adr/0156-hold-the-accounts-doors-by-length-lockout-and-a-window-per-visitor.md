# 0156 — Hold the account's doors by length, lockout and a window per visitor

- **Status:** Accepted — amended by [0220](0220-fill-a-development-database-with-trainings-that-are-all-on-offer.md): the development password of trainers is `totototototo`
- **Amends:** [0079](0079-build-the-development-catalog-with-the-domain.md), [0085](0085-let-the-account-erase-itself-trainings-and-all.md), [0090](0090-prove-the-address-before-the-catalog-grows.md)
- **Date:** 2026-12-18

## Context

The functional rules held five questions open about the account's doors.

- **OPEN-34.** The password policy asked four characters and a lowercase letter, the framework's
  defaults with three of them turned off. Nobody had decided it.
- **OPEN-28.** The erasure asked the password through `UserManager.CheckPasswordAsync`, which
  counts nothing: a stolen sixty-minute session could guess the password without limit, where
  sign-in locks the account after five.
- **OPEN-27.** The erasure decided whether there was a trainer half from the token's `trainer_id`.
  A token issued before its holder became a trainer erased the account and left the trainer behind
  it.
- **OPEN-31.** Sign-in, registration and the verification link had no window: the lockout bounds
  the guesses at one account, not how many accounts one visitor tries, nor how many one visitor
  opens. ADR 0090 left the verification link unwindowed on purpose, because guessing 256 bits is no
  plan.
- **OPEN-26.** Registration answers `409` and names the field already taken, which tells a stranger
  that a username or an address has an account.

## Decision

**An account's doors are held by length, by the lockout and by a window per visitor, and the store
decides whether an erasure has a trainer half.**

- **A password is twelve characters of anything**, with no rule about which kinds of character it
  mixes: `RequiredLength = 12`, every `Require*` off. Length is what makes a password hard to guess;
  composition rules push people toward predictable substitutions.
- **The erasure asks the password as sign-in does**, through `CheckPasswordSignInAsync` with the
  lockout on: a wrong password counts, and a locked-out account is refused alike, with the same
  field message.
- **The store says whether there is a trainer half.** `ITrainerIdentityQuery` is asked for the
  account; a token that disagrees with the store is answered `401`, and the erasure is asked again
  with a session that knows. No erasure leaves a trainer behind its account.
- **The BFF holds one window per visitor on sign-in, registration and the verification link**, ten
  in fifteen minutes, beside the recovery window ADR 0084 gave it. The link joins it not because it
  can be guessed but so that no anonymous door of an account is left unbounded. It sits there for ADR 0082's reason: the BFF sees the
  visitor's address, and the API behind it sees only the BFF's. At the API, the only real partition
  is the account, which the lockout and the verification window already hold.
- **Registration still names the field already taken.** A person registering needs to know the
  username is gone, and the window above bounds how fast a stranger can ask; the sign-in and the
  recovery keep answering alike for a known and an unknown account.

## Consequences

- **The development credentials grow to twelve characters**: `administrator-dev` and
  `traininghub-dev` in the committed `appsettings.Development.json`, which the README states.
- **A stolen session no longer guesses the password**, and a stale one no longer orphans a trainer.
- **A visitor who mistypes ten times in fifteen minutes waits**, which is the cost of the window.
- **A stranger who knows a username can still lock its account for five minutes**, again and again,
  from different addresses. The lockout is what stops guessing; the residual is accepted and this
  sentence is its record.
- **Registration's enumeration is accepted on purpose**, bounded by the window.

## Alternatives considered

**The framework's defaults: six characters, all four kinds.** Familiar. Rejected: composition rules
are what current guidance advises against, and six characters are short.

**A window at the API, partitioned by the caller's address.** One place for every client. Rejected:
behind the BFF every browser arrives with one address, and the window would be one global window
anybody could exhaust for everybody.

**Read the trainer half from the token, and refresh tokens on becoming a trainer.** The BFF already
does. Rejected as the only guard: a token obtained otherwise, or before the refresh, still orphans a
trainer, and the store answers the question for the cost of one indexed read.

**A generic answer to registration.** No enumeration at all. Rejected: a person told "something went
wrong" on a taken username cannot fix it, and the account would have to be confirmed by email before
it could say why.

## Verification

`TheErasure_DemandsTheCallersOwnPassword` now asks that the erasure call `CheckPasswordSignInAsync`
with `lockoutOnFailure: true`; it was made to fail by restoring `CheckPasswordAsync`.
`PasswordPolicyTests` reads the options the API registers. The TestKit's
`AccountErasureTest.WrongPasswordsAtTheErasure_LockTheAccountAsSignInDoes` and
`AccountErasureTest.ATokenOlderThanTheTrainer_ErasesNothing_UntilTheSessionIsOpenedAgain` prove the
erasure against both hosts, and `BffTests.A_visitors_eleventh_sign_in_is_refused_at_this_door` and
`BffTests.A_verification_link_is_counted_in_the_same_window_as_sign_in` the window.
