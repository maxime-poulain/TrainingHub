# 0105 — Let the framework guard the pages, and keep the proxy's guard

- **Status:** Accepted
- **Amends:** [0009](0009-hold-the-access-token-in-the-bff-instead-of-the-browser.md)
- **Date:** 2026-12-08

**What this changes in 0009.** That record brought cookies back and, with them, request forgery,
and answered it with `SameSite=Strict` and a required `X-Requested-With` header checked by the BFF
on `/api` and `/bff` (narrowed by ADR 0063 for safe same-origin reads). The pages themselves were
left to the framework's token-based antiforgery through `app.UseAntiforgery()`. .NET 11 ships a
cross-origin protection that covers exactly those pages with no call at all. This record lets it,
removes `UseAntiforgery`, and keeps the proxy's guard — the framework's protection does not reach
it, and the reason is worth writing down.

## Context

ASP.NET Core 11 registers a default `ICsrfProtection` in every `WebApplication` and inserts its
`CsrfProtectionMiddleware` after routing whenever the application has endpoints, unless the
configuration key `DisableCsrfProtection` is set. Read in the shipped assemblies rather than the
release notes, whose description changed between previews:

- **It judges only endpoints carrying `IAntiforgeryMetadata` with `RequiresValidation`.** Safe
  methods pass; an unsafe request passes when `Sec-Fetch-Site` is `same-origin` or `none`, or when
  an `Origin` matches the host or a credentialed CORS policy; otherwise it is denied.
- **It refuses nothing itself.** It sets the antiforgery validation feature to invalid, and the
  endpoint that reads a form — a Razor component page, a minimal API binding a form — answers 400.
- **The endpoint middleware accepts it in `UseAntiforgery`'s place.** An endpoint with antiforgery
  metadata and neither middleware is a 500 on every request; either one satisfies the check.

Then the endpoints themselves, enumerated in each host:

- **The BFF**: every Razor component page carries the metadata. None of the `/bff` endpoints, none
  of the YARP routes, none of the crawler endpoints do.
- **Both API hosts**: no endpoint carries it. MVC actions binding `IFormFile` do not acquire it, and
  the API authenticates with a bearer token, which a forged request cannot attach anyway.

So on .NET 11 the BFF ran two forgery protections over the same pages — the framework's new one,
inserted for it, and the token-based one it had asked for — and neither over the proxy, which is
where every write goes.

## Decision

**The pages are the framework's: `UseAntiforgery` leaves the BFF's pipeline and nothing turns the
cross-origin protection off. The `/api` and `/bff` guard stays this host's own.**

- **`app.UseAntiforgery()` is removed**, with the comment that ordered it after authentication. The
  comment above `UseBff` now says which protection covers which endpoints and why.
- **The proxy guard is unchanged.** The framework's middleware cannot replace it: the proxied routes
  carry no antiforgery metadata, and if they did, the middleware would only mark the request
  invalid for an endpoint that never reads the mark — YARP forwards it regardless. The custom guard
  is also stricter where it matters: a write needs the header this application sets, and no
  attestation of origin excuses one.
- **The API hosts keep the framework's default.** The middleware is inserted there too and has
  nothing to judge; turning it off would be a setting with no effect today and a hole the day an
  endpoint binds a form.
- **`Nothing_TurnsTheFrameworksCrossOriginProtectionOff`** reads the source, the settings and the
  deployment files for `DisableCsrfProtection`, because that key now does more than disable a
  protection: with `UseAntiforgery` gone, it turns every page into a 500.
- **`A_form_another_site_posts_to_a_page_is_refused_by_the_framework`**, in the BFF suite: a form
  posted to `/login` with `Sec-Fetch-Site: cross-site` and a foreign `Origin` answers 400, reaches
  neither the API nor the login endpoint, with no `UseAntiforgery` in the pipeline.

## Consequences

- **One protection per kind of endpoint**, each the one able to do the job: the framework's for the
  pages, which read forms, this host's for the proxy, which forwards.
- **The pages' protection is now origin-based rather than token-based.** A cross-site form is
  refused by what the browser says about where it came from. A browser too old to send either
  `Sec-Fetch-Site` or `Origin` is let through — which costs nothing here, because no page handles a
  form: the front end is interactive WebAssembly, and every write goes through `/api` or `/bff`.
- **The antiforgery token is still issued** into each page's persisted state, because
  `AddRazorComponents` registers antiforgery and the components ask for it; it is simply no longer
  validated by a second middleware.

## Alternatives considered

**Keep `UseAntiforgery` beside the framework's protection.** Two mechanisms over the same endpoints,
whose interaction nobody here has to understand until they disagree — and the .NET 11 templates
removed the call for that reason.

**Replace the proxy guard with the framework's protection**, by attaching antiforgery metadata to
the YARP routes and the `/bff` endpoints. The middleware would mark forged writes invalid and the
proxy would forward them anyway. A protection whose verdict nothing reads is not one.

**Turn the protection off in the API hosts.** It guards nothing there today, and a configuration
key that exists to be set in one host is one that eventually gets copied into the other.

## Verification

- **The shipped assemblies, decompiled**: `Microsoft.AspNetCore` for the registration and the
  insertion, `CsrfProtectionMiddleware` and `DefaultCsrfProtection` for the judgment,
  `EndpointMiddleware` in `Microsoft.AspNetCore.Routing` for the check it satisfies.
- **The endpoints, enumerated** in throwaway probes against the BFF's and the layered host's test
  hosts: antiforgery metadata on the nineteen pages and nowhere else in the BFF, nowhere in the API.
- **The new BFF fact**, passing with and without `UseAntiforgery`, and failing — a 500, not a 400 —
  with `DisableCsrfProtection=true`, which is what the rule above exists to prevent.
- **The whole BFF suite**, and a Chromium pass loading the sign-in page, the catalog and the
  registration page from a host with no `UseAntiforgery`.
