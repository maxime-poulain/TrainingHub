# 0126 — Register a member, and make a trainer by choice

- **Status:** Accepted — amended by [0160](0160-let-every-signed-in-account-change-its-own-password.md): an administrator, who has no member's doors, still changes its own password; amended by [0206](0206-let-every-signed-in-account-choose-the-language-it-is-written-to-in.md): and chooses the language it is written to in
- **Date:** 2026-12-15
- **Amends:** [0040](0040-register-the-trainer-and-the-account-in-one-transaction.md), [0085](0085-let-the-account-erase-itself-trainings-and-all.md), [0090](0090-prove-the-address-before-the-catalog-grows.md)

## Context

Every account this platform opened was a trainer's. Registration created the Identity account and
the Catalog's `Trainer` in one transaction (ADR 0040), and the person's name lived on the trainer.

Participants are about to enroll in sessions. Most of them will never offer a training, and a
trainer profile they did not ask for would publish nothing true: no bio, no contact address worth
showing, an empty catalog. Everything an account does with itself — choosing a language, proving
its address, reading itself, leaving — also sat behind `TrainerPolicy`, so an account without a
trainer could do none of it, and its name had nowhere to live.

Asking at registration whether the account will offer trainings was considered and set aside: the
question comes before the person knows the platform, nothing lets them change their mind
afterwards, and the registration form is no place to ask what a trainer needs to start with.

## Decision

**An account is a member: it follows trainings. Offering them is a choice a member makes once
registered.**

- **A registration opens a member's account, and nothing else.** It opens the account, records its
  language and its name, stages the invitation to prove the address, and commits the whole through
  the transaction ADR 0040 opened, which now spans the Identity store and the outbox alone. It
  answers `201` with the account's identifier and `Location: /Auth/me`.
- **`POST /Auth/become-trainer` is the one door through which a trainer comes into being.**
  - It is open to any member, and it creates the trainer through the hook each host supplies, from
    a public name and a contact address the page fills from the account.
  - It answers `201` at `/Trainer/me` with the trainer's identifier and a fresh token that names
    it: the member's token names no trainer, and the trainer surface reads nothing else. The token
    is minted as signing in mints one, with the same lifetime.
  - An account that already offers trainings is answered `409`. The check reads the store; a
    unique index on the trainer's account settles two requests racing past it, and its violation
    is answered the same.
- **The browser offers the door in two places.** A member's account page invites them to become a
  trainer, and the application bar offers "Offer your trainings" to whoever does not yet — a
  visitor reaches the page through sign-in. The page is filled from the account, and the BFF moves
  the session onto the token the API answers, so the trainer's doors appear at once and the new
  trainer lands on their profile to complete it.
- **The name belongs to the account.** `AccountName`, a table of the Identity store keyed by the
  account and dying with it, holds the first and last name, written through `IAccountNameStore`
  like the language preference (ADR 0091). A trainer starts from it and edits a public name of
  their own. Accounts registered before this record get their trainer's name copied in once, by
  the migration that creates the table. No `MemberId`: the account stays named by `UserId`
  (ADR 0112).
- **`MemberPolicy` guards what any member does with their own account**: any signed-in account but
  an administrator's.
  - `PUT /Auth/language`, `POST /Auth/resend-verification` and `POST /Auth/erase-account` move from
    `TrainerPolicy` to it.
  - `GET /Auth/me` is new: the member's own account, with whether its address is proven and whether
    it is a trainer's.
  - `POST /Auth/become-trainer` is guarded by it too.
  - Erasing a member's account erases no trainer; the account fact is saved alone.
- **The token names a member by the account's name** when there is no trainer to name them by. The
  `trainer_id` claim stays a trainer's alone, and the whole trainer surface is still refused to
  anybody without it.
- **`ICurrentUserService.IsTrainer` says whether the caller is somebody's trainer.** `TrainerId` is
  unchanged and still raises without the claim, because every reader behind `TrainerPolicy` can
  rely on it. Code a member reaches asks first: `IsTrainer && session.TrainerId == TrainerId`. It
  turns true on the first request after becoming a trainer, since the session then carries the
  answered token. The port exposes no name: a name is read where it is stored, current, rather
  than from a token issued at sign-in.
- **The browser asks the same question.** `SessionPolicies.Member` mirrors `MemberPolicy`, and both
  hosts that render components register the two browser policies through one method. A member's
  menu offers "My account", a page outside the trainer's folders that shows the account, says
  whether the address is proven, invites them to offer trainings, and lets them leave. The
  verification banner reads a member's address from `GET /Auth/me`.

## Consequences

- **Anybody can open an account to follow trainings** without appearing as a trainer anywhere, and
  can become a trainer whenever they decide to, without a second account.
- **No request writes two bounded contexts at once any more.** Registration writes the Identity store
  and the outbox; becoming a trainer writes the Catalog and nothing else.
- **`POST /Trainer` still does not exist.** A trainer comes into being when its account asks to
  become one, through the account's own endpoint, or not at all.
- **Becoming a trainer extends the session once**, by the lifetime of the token it answers. There is
  still no refresh token: the API issues a new credential only where the caller's authority
  changed.
- **A trainer cannot go back to being a member alone.** Withdrawing a trainer would have to decide
  what becomes of their trainings and sessions; erasing the account remains the way out.
- **The migration that names the accounts reads the Catalog's `Trainer` table once**, from the
  Identity store. It is guarded so that a database whose Catalog does not exist yet skips it, and
  it is the only such statement.

## Alternatives considered

- **Choose at registration, with a radio button or two submit buttons.** Rejected: the decision is
  asked before the person knows the platform, two primary buttons at the end of a form invite the
  wrong click, nothing lets a member change their mind, and the form cannot ask what a trainer
  starts with.
- **A "trainer" checkbox on the profile.** Rejected: becoming a trainer creates an aggregate and
  changes what the token says, and a checkbox promises a reversal nothing can honor.
- **Keep every account a trainer, hidden until it publishes.** Rejected: a profile nobody asked for
  is data that says something false, and every trainer read would have to filter it out.
- **A `Member` aggregate in a context of its own.** Rejected for now: a member holds no rule of its
  own yet, only a name, and ADR 0112 already names the account in the kernel.
- **A subclass of `IdentityUser` carrying the name.** Rejected: every Identity type in the solution
  would change for two columns, where the language preference already showed the shape of a
  guest table keyed by the account.
- **A refresh endpoint the browser calls after becoming a trainer.** Rejected: an endpoint that
  re-issues a token on demand would let any session extend itself forever; answering the token
  where the authority changed issues one only when it must.

## Verification

- `MemberTest`, run by both hosts:
  - a registration answers `/Auth/me` and creates no trainer;
  - the account reads back its name and that it is nobody's trainer;
  - the trainer surface answers `403` to a member, who keeps language, verification and erasure;
  - a member becomes a trainer and the answered token opens `/Trainer/me`;
  - asking twice is a `409`, a refused contact address leaves a member, and an administrator and
    a visitor are refused.
- `TokenServiceTests` names a member by the account's name and a trainer by the trainer's.
- The BFF suite moves the session onto the answered token and passes a refusal through.
- The Blazor suite covers the member policy, the member's menu, the account page, the "become a
  trainer" page, the application bar's invitation and the banner's read.
- `AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser` was made to fail twice:
  by putting `PUT /Auth/language` back behind `TrainerPolicy`, and by having the registration
  create the trainer again.
