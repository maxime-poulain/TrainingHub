# 0159 — Change a password while signed in, against the current one

- **Status:** Accepted — amended by [0160](0160-let-every-signed-in-account-change-its-own-password.md): the change is every signed-in account's, an administrator's included, behind `AccountPolicy`, at `/password`
- **Amends:** [0084](0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md)
- **Date:** 2026-12-18

## Context

The only way to change a password was the emailed reset link (ADR 0084). A member who knew their
password and wanted another had to pretend they had forgotten it. The functional rules held this
open as **OPEN-33**, together with changing the address, the username and the name. Changing the
address would reopen the checks ADR 0090 skipped, because a verified account would have to become
unverified again; the three others are smaller.

## Decision

**A member changes their password against the current one, asked as sign-in asks it, and the
change rings the alarm a reset rings.**

- **`POST /Auth/change-password`**, behind the member policy, so a suspended trainer keeps it
  (ADR 0157). The body carries the current password and the new one typed twice.
- **The current password is asked through `CheckPasswordSignInAsync` with the lockout on**, as the
  erasure asks it (ADR 0156): a wrong one counts, and a locked-out account is refused even the right
  one. The new one is Identity's to judge, twelve characters of anything.
- **The change and the password-changed fact commit in one transaction**, the reset's shape. The
  owner is told at their own address, in their own language. The notice now says the password was
  changed "through a reset link or a session of yours", since both can do it.
- **The browser offers it on the account page**, `/account/password`, through the generated client:
  the call needs the session's token and nothing of the BFF's own.
- **The address, the username and the name stay as they are.** Each is its own decision: the
  address because of ADR 0090's checks, the username because it is the sign-in name. They wait for
  a need.

## Consequences

- **Tokens already issued survive until they expire**, at most `Jwt:ExpireMinutes`: the residual
  ADR 0084 accepted for a reset applies to a change too. A stolen session that changes the password
  keeps working until its token expires; the owner is warned and can take the account back by a
  reset.
- **The password-changed notice no longer says only "a reset"**, in the three languages.

## Alternatives considered

**Change through a reset link only.** No new door. Rejected: it makes a person who knows their
password wait for an email to choose another, and teaches them to treat the reset as the normal way.

**Revoke every session on a change.** Closer to what a person expects. Rejected for now: tokens are
stateless, a residual ADR 0084 recorded, and revocation is its own decision, which a reset already lives without.

**Change the address and the username in the same record.** One door for the account's details.
Rejected: the address reopens verification, and the username is a credential; neither should ride
in on the password's change.

## Verification

`TransactionRules.TheChangeOfAPassword_DemandsTheCurrentOne_AndRingsTheAlarm` reads every member
of the shared auth controller that calls `ChangePasswordAsync` and asks for the lockout-counting
check, the fact and the completed transaction; it was made to fail by turning the lockout off on that
check. The TestKit's `PasswordChangeTest` proves the change, the alarm, the lockout,
the field-keyed refusals and the anonymous refusal against both hosts, and `ChangePasswordTests`
the screen.
