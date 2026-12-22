# 0206 — Let every signed-in account choose the language it is written to in

- **Status:** Accepted
- **Amends:** [0126](0126-register-a-member-and-make-a-trainer-by-choice.md), [0160](0160-let-every-signed-in-account-change-its-own-password.md)
- **Date:** 2026-12-22

## Context

ADR 0126 put `PUT /Auth/language` behind `MemberPolicy`, which refuses an administrator. ADR 0160
opened one door past that refusal, the password's, and called it the only one. When both were
decided, an administrator was written to about their own account and nothing else.

ADR 0197 changed that. The administration is alerted when a postponed occurrence stays without a
date (NOT-38), and each administrator is written to in the language of their account. An account
provisioned by hand records none, and its holder had no way to record one: the application read a
preference it refused to let its owner state, and fell back to English for good.

The refusal also reached the screen. The language selector is offered to everybody, and the BFF
records a signed-in visitor's choice on the account before it moves the cookie (ADR 0091). An
administrator who chose French had the recording refused, was answered `502`, and kept reading
the pages in the language they had.

## Decision

**Every signed-in account chooses the language it is written to in, an administrator's included:
the language and the password are the two doors of an account an administrator shares with the members.**

- **The door is the one ADR 0160 built.** `PUT /Auth/language` asks for `AccountPolicy`, on both
  hosts, through the controller they share. No policy, route, status or screen is added.
- **Nothing else opens.** Reading `GET /Auth/me`, asking for the verification link again, becoming a
  trainer, erasing the account and enrolling still ask for `MemberPolicy`.
- **The BFF keeps its rule.** It moves the cookie only once the account recorded the choice, and
  answers `502` when the API refuses for any reason but an expired session.

## Consequences

- **An administrator reads the alert of NOT-38 in their own language**, and the selector of the
  application bar works for them as for anybody.
- **`AccountPolicy` no longer guards a credential alone.** It guards what an account decides about
  itself without being a member. Each action it opens is listed by a rule, so a third one needs a
  record.
- **An account provisioned by hand still starts without a language**, and is written to in English
  until its holder chooses.
- **Two first choices sent at the same instant can meet on the table's key.** One is recorded and the
  other fails without changing anything. A member's language is recorded at registration, so only an
  account that never had one is concerned. It is accepted: the holder chooses again.

## Alternatives considered

**Keep the refusal and hide the selector from an administrator**, or let the selector move the cookie
alone. No authority changes. Rejected: the pages would follow the choice or lose the selector, and the
alert would still arrive in a language its reader could not choose.

**Have the BFF read the API's `403` as a success.** One line, in the one place that answers `502`.
Rejected: it reports as recorded a choice that was not, for every account the API ever refuses.

**Let `MemberPolicy` accept an administrator.** Every door opens at once. Rejected: an administrator
would enroll, become a trainer and erase an account provisioned by hand, against ADR 0051 and
ADR 0126.

**Give the administrator an action of its own under `/Administration`.** It leaves ADR 0160 untouched.
Rejected: two routes would write one preference, and the BFF would have to know who is asking.

**A bare `[Authorize]`.** Rejected for the reason of ADR 0160: an unnamed door is one no rule can count.

## Verification

`MemberRules.AnAdministrator_SharesTwoDoorsOfAnAccount_AndNoOther` reads every action of both hosts and
every page of the browser that asks for the account policy, and holds them to the password and the
language, and to the password's page. It was made to fail twice: by asking for the account policy on
the resend of the verification link, and by putting `PUT /Auth/language` back behind `MemberPolicy`.

The TestKit's `MemberTest.AnAdministrator_ChoosesTheLanguageTheyAreWrittenToIn` records a choice against
both hosts and reads it back through `IAdministrationAccountQuery`, the query the alert reads its
recipients from. `MemberTest.AnAdministrator_IsRefusedTheOtherDoorsOfAMember` holds the rest shut, and
`BffTests.A_choice_the_api_refuses_to_record_leaves_the_cookie_as_it_was` keeps the BFF's rule.
