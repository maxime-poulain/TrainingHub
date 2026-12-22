# 0160 — Let every signed-in account change its own password

- **Status:** Accepted — amended by [0206](0206-let-every-signed-in-account-choose-the-language-it-is-written-to-in.md): the password is no longer the only door an administrator shares with the members, who also share the choice of a language
- **Amends:** [0126](0126-register-a-member-and-make-a-trainer-by-choice.md), [0159](0159-change-a-password-while-signed-in-against-the-current-one.md)
- **Date:** 2026-12-19

## Context

ADR 0159 let a member change their password while signed in, behind the member policy. That
policy refuses an administrator (ADR 0126): an administrator has no member's doors, no enrollment,
no trainer to become, and no erasure of its own, because it was provisioned by hand (ADR 0051).

Its password was caught in that refusal by accident rather than by decision. The development
administrator still signs in with `admin` in every database seeded before ADR 0156, and a production
administrator whose password leaked had only a database operation to replace it. ADR 0159 reached
neither.

## Decision

**Every signed-in account changes its own password, an administrator's included, and that is the
one door of an account an administrator shares with the members.**

- **A policy of its own, `AccountPolicy`**, demands a signed-in caller and nothing more. The API
  registers it beside the member policy, and the browser mirrors it in `SessionPolicies` under the
  API's own name. `POST /Auth/change-password` asks for it; nothing else does.
- **The rules of ADR 0159 stand unchanged.** The current password is asked as sign-in asks it, so
  a wrong one counts toward the lockout. The new one is Identity's to judge. The change and the
  password-changed notice commit together, in the account's language, at the account's address,
  which Identity requires of every account.
- **The screen leaves the member's folder.** It moves to `Pages/Password/ChangePassword.razor`, at
  `/password`, guarded by the account policy. A member reaches it from their account page; an
  administrator from the administration's menu. It leads each back where they came from: the
  account page, or the administration.

## Consequences

- **An administrator replaces their password themselves**, in every environment, and a seeded
  development administrator still on `admin` can move to anything twelve characters long.
- **The member policy keeps its meaning.** Everything else an account does is still a member's,
  and the browser's `/account` folder still demands the member policy.
- **The address `/account/password` that ADR 0159 named is gone**; the account page links to
  `/password`.

## Alternatives considered

**Open the action with a bare `[Authorize]`.** One attribute fewer. Rejected: a bare
`[Authorize]` is how an administrator once walked into the trainer's surface (ADR 0078), and an
unnamed door is one no rule can count.

**Reset the development administrator to its configured password.** It fixes the stale `admin`
of a development database. Rejected for now: it would serve one environment only, and it would
need an anonymous endpoint that must never exist in production. Changing one's own password
serves every environment through a door that already exists.

## Verification

`MemberRules.TheAccountsOwnPassword_IsTheOneDoorAnAdministratorShares` reads every action of both
hosts and every page of the browser that asks for the account policy, and holds each to exactly the
password's. It was made to fail by asking for the account policy on another action.
`MemberRules.AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser` lets that one
policy through and nothing else. The TestKit's `PasswordChangeTest.AnAdministrator_ChangesTheirOwnPassword`
proves the change, the sign-in with the new password and the notice, against both hosts.
`ChangePasswordTests.AnAdministratorsChange_LeadsBackToTheAdministration` and
`MainLayoutTests.TheOpenMenu_OffersAnAdministratorTheThreeAdministrationDoorsToo` prove the screen
and the menu.
