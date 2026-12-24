# 0215 — Serve every page to anybody and let the router ask for the sign-in

- **Status:** Accepted
- **Amends:** [0009](0009-hold-the-access-token-in-the-bff-instead-of-the-browser.md)
- **Date:** 2026-12-24

## Context

Jean receives an email that links to `/replacements`. Jean is not signed in when they follow it. The browser
shows an empty page ([Issue #447](https://github.com/maxime-poulain/TrainingHub/issues/447)).

A page that asks for a session carries an `[Authorize]` attribute. `MapRazorComponents` copies it onto the
page's endpoint, so the BFF's own authorization refused the address before the application was served. ADR 0009
answers a refusal with a bare `401` or `403`, because the caller it had in mind is a fetch client. A person who
follows a link is not one. `RouteRefusal` offers the sign-in and keeps the address asked for, but it runs in the
application that was never served.

A signed-in Jean met the same page. The session cookie is `SameSite=Strict`, so the browser sends none with a
click made in a webmail. ADR 0009 accepted that because nothing relied on links from elsewhere. The emails now
do.

## Decision

**The BFF serves every page to anybody, and the application's router decides who may open it.**

- **`Program.cs` maps the components with `AllowAnonymous`.** The `[Authorize]` attribute of a page keeps its
  meaning for `AuthorizeRouteView`, which offers the sign-in to a visitor and tells a signed-in caller that the
  page is not theirs.
- **What is served carries nothing it was trusted with.** A page that asks for a session is never one of the
  prerendered routes of ADR 0072, so its first answer is the application alone, the same for every caller.
- **The data keeps its guard.** Every call under `/api` still needs the session, and `/bff` still needs the
  application header. Both still answer a refusal with a status and never a redirect.
- **The cookie stays `SameSite=Strict`.** Once the page is open, the application asks `/bff/user` from its own
  origin, and the browser sends the cookie with that call. Jean, signed in, reaches the page of the link without
  signing in again.

## Consequences

- **Every address of the application opens the application.** This covers a link in an email, a bookmark, a
  reload after the session ended, and an administration address typed by a trainer.
- **The address of a page no longer says by its status whether the caller may open it.** A private page answers
  `200` with an empty application. A crawler that meets such an address learns the site's name and description.
- **A visitor downloads the application before they are asked to sign in.** `/login` already costs the same.
- **A page that asks for a session cannot join the prerendered routes** without a new decision.

## Alternatives considered

**Keep the bare refusal.** The BFF answers its own authorization the same way everywhere. Rejected: for a person
who follows a link, an empty answer is a broken site.

**Redirect the refusal to `/login` with the address asked for.** The visitor would reach the form in one step.
Rejected: a signed-in Jean who clicks in a webmail arrives without a cookie and would be asked to sign in again.
The return address would also be written in two places.

**Relax the cookie to `SameSite=Lax`.** ADR 0009 names it as the retreat, and a link from a webmail would then
carry the session. Rejected: it gives up a protection and does nothing for a visitor who is not signed in.

**Answer an unauthorized page with a status and a small page of its own.** The status would stay exact.
Rejected: it needs its own words in three languages for what `RouteRefusal` already says.

## Verification

`AnonymousAccessRules.EveryPage_IsServedToAnybody_AndAGuardedOneIsNeverPrerendered` reads the pages that ask for
a session from the compiled application, and the mapping in `Program.cs`. It was made to fail by removing
`AllowAnonymous` from the mapping, then by asking for a session on the catalog's page.

`BffTests.A_link_to_a_guarded_page_opens_the_application_without_a_session` and
`BffTests.A_page_the_caller_has_no_authority_for_opens_the_application` ask the real host. They failed with `401`
and `403` before the change. `RouteRefusalTests` and `LoginTests` prove what the application does next.
