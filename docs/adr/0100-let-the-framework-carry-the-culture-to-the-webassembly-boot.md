# 0100 — Let the framework carry the culture to the WebAssembly boot

- **Status:** Accepted
- **Amends:** [0088](0088-answer-in-the-visitors-language-and-resolve-it-at-the-door.md)
- **Date:** 2026-12-08

**What this changes in 0088.** That record resolves the visitor's language once, at the BFF's
door, and hands the answer to the WebAssembly client through the document: *"the resolved answer
stamped on the document, where the WebAssembly boot reads it back"*. It said why it had to design
that handoff itself — the framework's own, *"`UseCultureFromServer`, exists only from .NET 11"* —
and what would happen next: *"On .NET 11, `UseCultureFromServer` replaces the boot's interop read;
the cookie and the resolution chain stay as they are."* ADR 0098 moved the solution to .NET 11.
The resolution chain, the cookie, the supported list, the `Accept-Language` restated to the API and
the `<html lang>` label all stand. Only the client's way of receiving the answer changes.

## Context

ADR 0088's handoff was one interop call before `RunAsync`: read `document.documentElement.lang`,
check it against `SupportedLanguages`, set both default thread cultures, fall back to English on
anything unexpected. It worked, and it was the only reason the client's `Program.cs` touched a
culture at all.

.NET 11 ships the framework's version of the same thing, and a reading of the shipped assemblies —
not the release notes, whose public toggle was removed between previews — settles what it does:

- **The server captures.** `AddInteractiveWebAssemblyComponents` registers a scoped
  `CultureStateProvider` that records `CultureInfo.CurrentCulture` and `CurrentUICulture` into the
  page's persisted component state, under the WebAssembly render mode. It is on when the
  configuration key `Components:UseCultureFromServer` says so, and when the key is absent, whenever
  an `IStringLocalizerFactory` is registered. The BFF registers one, because its prerendered
  layout injects `IStringLocalizer` (ADR 0088).
- **The client applies.** `WebAssemblyHost.RunAsync` restores the persisted state, then applies
  the stored culture — current and default-thread, formatting and language — and only then loads
  the satellite assemblies and renders the first component.

Measured against the running BFF after ADR 0098, before any change here: a `/login` page asked in
French — a route that does not prerender — carried `"fr"` twice in its
`Blazor-WebAssembly-Component-State`. So since the move to .NET 11 the same fact was already
reaching the client through two channels, and the framework's one ran second, inside `RunAsync`,
after the interop read had set its value. Two channels for one fact can only agree or disagree,
and ADR 0088's own sentence is *never resolve a culture a second time somewhere else*.

## Decision

**The WebAssembly boot resolves no culture of its own. The server's resolution reaches it in the
page's persisted state, carried and applied by the framework, and `<html lang>` is the document's
label and nothing more.**

- **The client's `Program.cs` loses the interop read**, the supported-list check, the fallback and
  both assignments. It builds the host and runs it, with a comment saying where the culture comes
  from instead.
- **The switch is the framework's default, left unset on purpose.** The BFF already registers
  `AddLocalization`, and that registration is what turns the capture on; its comment now says so.
  Setting `Components:UseCultureFromServer` explicitly was the alternative, and it would have made
  a decision overridable from configuration that no deployment should be able to turn off: without
  it the client has no culture source at all. What holds the handoff is a fact about the page, not
  a setting — the BFF suite decodes the persisted state and finds the resolved culture in it.
- **`<html lang>` stays**, rendered on every route by `App.razor`: the document's honest label for
  a browser, a screen reader and a crawler. Its comment stops calling it a handoff.
- **Changing language still sets the cookie and reloads**, as ADR 0088 decided: the culture is
  applied once per boot, so a new language is a new page from the server, whose state carries it.

## Consequences

- **The client cannot disagree with the server about the language**, because it no longer forms
  an opinion. The disagreement this prevents is concrete: a Russian browser holding a French cookie
  is answered in French by the server, and would boot in Russian if the client took its culture
  from the browser.
- **The fallback to English inside the client is gone, and nothing replaces it there.** The
  server's resolution always lands in the supported list — the localization middleware only
  answers a culture it offers, defaulting to English — so the persisted value is always one the
  client can apply. A page that boots WebAssembly without a persisted culture would be a page this
  host did not render; none exists.
- **The client keeps `BlazorWebAssemblyLoadAllGlobalizationData`.** The framework loads the
  satellite assemblies for the culture it applies; whether the ICU data could shrink with it is a
  question about download size, separate from this one, and left for a record that measures it.
- **A rule keeps the second channel from returning.** A well-meaning "fallback, just in case" is
  the most likely way back, and it would be a second resolution with all the problems of the
  first.

## Alternatives considered

**Keep the interop read as well.** Belt and braces, except the braces always win: the framework
applies its culture inside `RunAsync`, after any code written before it, so the read is overwritten
whenever the state is present — which is every page this host renders. What remains is code that
looks load-bearing and is not, and two sources for one fact, the arrangement 0088 forbids.

**Turn the framework's capture off and keep 0088's handoff.** Possible —
`Components:UseCultureFromServer=false` — and it would preserve a mechanism this repository wrote
itself, for no gain: the framework's version runs before the satellites load, needs no JavaScript,
and is the one the framework will go on maintaining.

**Pin `Components:UseCultureFromServer` to `true` in configuration.** Discussed above: it makes
explicit what the framework already does, at the cost of a knob that only ever breaks things when
turned. The fact in the BFF suite fails if the capture ever stops, whatever turned it off.

## Verification

- **The shipped assemblies, decompiled**: `Microsoft.AspNetCore.Components.WebAssembly.Server`
  11.0.0 for the capture and its default, `Microsoft.AspNetCore.Components.WebAssembly` 11.0.0 for
  where `RunAsync` applies the stored culture relative to the satellites and the first render.
- **`The_page_hands_its_language_to_the_webassembly_boot`** in the BFF suite, over a prerendered
  route and the sign-in page, for a header, a language nobody offers, and a cookie that outranks
  the header: the persisted state carries the server's resolution twice, culture and language.
  Watched failing with `Components__UseCultureFromServer=false`.
- **`TheWebAssemblyBoot_ResolvesNoCultureOfItsOwn`**, watched failing against the boot this record
  replaces: it named the interop read and both assignments.
- **A browser pass in Chromium** against the BFF host, on `/login`, which only the client renders:
  a French browser read *Nom d'utilisateur*; a Russian browser holding a French cookie read
  *Nom d'utilisateur*; a French browser holding a Russian cookie read *Имя пользователя*; a German
  browser read *Username*. With the capture switched off, the two cookie cases failed — the client
  followed the browser — which is what shows the pass distinguishes the handoff from its absence.
  The German case passes either way, since a missing satellite falls back to the neutral English,
  and is kept for the label only.
