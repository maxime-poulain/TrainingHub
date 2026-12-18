# 0158 — Speak to each account in its language and its words

- **Status:** Accepted
- **Amends:** [0085](0085-let-the-account-erase-itself-trainings-and-all.md), [0089](0089-localize-every-surface-and-translate-the-refusal-at-its-funnel.md), [0091](0091-write-to-everyone-in-the-language-they-read.md)
- **Date:** 2026-12-18

## Context

The functional rules held three questions open about what an account is told.

- **OPEN-29.** The farewell was one text. It spoke of "your profile, your trainings and your
  portrait" and thanked the reader "for having taught with us", even when the erased account was
  a member who never offered a training.
- **OPEN-32.** The welcome was the one notice written in the culture of the request that caused it,
  the request that made a member a trainer, rather than in the language the account recorded at
  registration. A member who registered in French and became a trainer from an English page was
  welcomed in English.
- **OPEN-35.** The API's own account sentences ("Invalid username or password.", the two dead-link
  sentences, the password confirmation, the wrong password at the erasure, the account that
  already offers trainings) and Identity's refusals ("Passwords must be at least 12 characters.",
  "Username 'ada' is already taken.") were English in every language. The browser translated two
  of them on its side; registration and the reset showed the API's English to everybody.

## Decision

**An account is written to in the language it recorded and in words that fit what it was, and the
API's account sentences are read from the translations like the domain's.**

- **The welcome reads the language the account recorded**, through `IAccountLanguageQuery`, as
  the warning to a former contact address and the password-changed notice already do.
  `TrainerCreatedDomainEvent` carries the account, because the trainer row is not saved yet when
  the fact is staged. No application layer reads the culture of the request any more.
- **The farewell has two texts.** `AccountErasedIntegrationEvent` carries `WasTrainer`, decided by
  the store at the erasure (ADR 0156). A trainer is thanked for having taught, and told that the
  profile, the trainings and the portrait are gone; a member is thanked for having learned, and
  told that their seats in sessions to come were given back. The field is additive, so the fact
  keeps its version: a fact staged before it existed reads `false` and is answered with the
  member's text, which says nothing untrue to a trainer.
- **The account doors read their sentences from a family of their own**, `AccountResources`,
  beside `DomainErrorResources` and `ValidationResources`. The API's own sentences are keyed by
  name; Identity's refusals are keyed by Identity's codes and described by
  `LocalizedIdentityErrorDescriber`, which `AddApiIdentity` registers. It overrides only the
  refusals the product can meet: a taken or malformed username or address, a password too short,
  a wrong password, and the two generic failures. The code on the wire does not change.

## Consequences

- **Registration and the reset answer in the caller's language**, through the culture the BFF
  restates to the API (ADR 0100). The browser's own sentences for a failed sign-in and a dead
  verification link stay; they now agree with what the API would have said.
- **The composer takes one more argument**, and a farewell's paragraphs depend on it.
- **A family joins those ADR 0089 named**, for the API's own surface.

## Alternatives considered

**Keep the welcome in the request's culture.** It is the language the person is reading at that
moment. Rejected: every other notice is written in the recorded language, and a reader who chose
French once should not have to keep choosing it; the language selector records the choice
(ADR 0091) for exactly this.

**Put Identity's codes in `DomainErrorResources`.** One family for every refusal. Rejected: that
family holds the domain's codes and is held to them by a rule; Identity is not the domain, and its
codes would be keys no aggregate raises.

**Translate on the browser's side, as sign-in already does.** No API change. Rejected: a client
other than the browser would still read English, and Identity's interpolated sentences cannot be
rebuilt from a code alone.

## Verification

`NoApplicationLayer_ReadsTheCultureOfTheRequest` reads every compiled call to `CultureInfo`'s
`CurrentUICulture` and `CurrentCulture` in the application layers of both stacks; it was made to
fail by restoring the welcome's read of the request's culture.
`EveryAccountSentence_IsReadFromTheAccountFamily` holds that `AddApiIdentity` registers the
localized describer, that `AuthControllerBase` writes no English sentence of its own into a
problem, and that the family's keys and their readers agree both ways; it was made to fail by
writing one sentence back into the controller. The TestKit's
`EmailTest.TheWelcome_IsWrittenInTheLanguageTheAccountRecorded`,
`AccountErasureTest.AMembersFarewell_SpeaksOfNoTraining` and
`AuthTest.ARegistrationInFrench_IsRefusedInFrench` prove the three against both hosts, and
`NotificationComposerTests.TheFarewell_SpeaksOfTeachingOnlyToATrainer` the two texts in the three
languages.
