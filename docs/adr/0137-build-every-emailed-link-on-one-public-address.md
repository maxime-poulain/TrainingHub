# 0137 — Build every emailed link on one public address

- **Status:** Accepted
- **Amends:** [0084](0084-reset-a-forgotten-password-with-a-credential-the-database-cannot-leak.md)
- **Date:** 2026-12-17

## Context

ADR 0084 made the reset link's origin configuration:

> **The link's base address is configuration.** `PasswordReset:LinkBaseAddress` names the web
> origin a browser opens; it is required, validated whole at startup, and consumed by the store's
> adapter.

The verification link (ADR 0090) copied the pattern into `EmailVerification:LinkBaseAddress`, and a
comment beside its binding said why it was a second setting: "a deployment that moves one page
keeps the other's address". No deployment did. Every environment set both keys to the same value:
the two Development files, and both hosts in the compose file.

The cancellation notice now needs a third link. The text the business decided (OPEN-20) ends with
"Other sessions of this training may be available: {link to the training}", and the notice left the
link out because Scheduling knew no public address (NOT-10, OPEN-23). A third setting would hold the
same address a third time.

The two pages are not separate sites. A visitor opens `/reset-password`, `/verify-email` and
`/catalog/{trainingId}` on the same origin, the BFF's. Moving one of them is a broken deployment,
not a choice to support.

## Decision

**One address, `PublicSite:BaseAddress`, is the origin of every link an email carries.**

- `PublicSiteOptions` replaces `PasswordResetOptions` and `EmailVerificationOptions`, which held
  nothing else. It is required, an absolute URL, and validated at start-up, as ADR 0084 required of
  the reset link's address. It builds an address with `LinkTo("/path")`.
- The reset link and the verification link are built on it, with the same paths as before.
- **The participants' cancellation notice links to the training's public page,
  `/catalog/{trainingId}`**, in the decided sentence. The composer is handed the training's
  identifier, which the fact already carries.
- **When the training is withdrawn, or the catalog no longer holds it, the notice links to the
  catalog**, `/catalog`, and says other trainings may be waiting there. The training's own page
  would offer nothing.
- The compose file and both Development files set `PublicSite:BaseAddress` once per host, and the
  two former keys are gone.

## Consequences

- A deployment sets one public address instead of two. A configuration that still sets only the two
  former keys refuses to start, naming the missing `PublicSite:BaseAddress`. That is the moment to
  learn of the rename.
- OPEN-23 is settled, and NOT-10 loses the link from its list of omissions. The cancellation notice
  now follows the decided text everywhere but the refund sentence and the place.
- Any later notice that links to the site reads the same options, so no notice can link into a
  different deployment from its neighbors.

## Alternatives considered

- **A third setting, for the training links only.** It is the smallest change, but it would leave
  three keys holding one address, and only a reviewer's eye would keep them equal.
- **Reuse `EmailVerification:LinkBaseAddress` for the notices.** It would work, under a name that
  says something false.
- **Let Scheduling own a public address of its own.** The address is the site's, not a context's.
  The links are built where the emails are composed, in the corner of the infrastructure that no
  context owns.

## Verification

- **`OnlyThePublicSite_NamesTheOriginOfEmailedLinks`**, in `OptionsRules`, refuses any options class
  of the infrastructure, other than `PublicSiteOptions`, that declares a property named for a base
  address. It was made to fail by giving `SmtpOptions` a `LinkBaseAddress` again.
- `NotificationComposerTests` shows the training's link in the cancellation notice, and the
  catalog's link when the training is withdrawn or gone. The token stores' tests build their links
  on the shared address.
