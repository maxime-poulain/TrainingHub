---
name: traininghub-ui
description: Builds and reviews TrainingHub Blazor screens within the existing ink, paper, green and brass identity, meaning MudBlazor components and dialogs, the three loaded typefaces, theme variables, the library-desk shapes (shelf rows, sheet, DayTicket), words in English, French and Russian from the translation resources, Brussels time through SessionTimes, the BFF and generated API clients, ETag edits and bUnit tests. Use for any change under src/Web or src/TrainingHub.Translations, any new page, dialog, form, list or empty state, any restyle, and always before frontend-design when the visual design changes.
---

# TrainingHub UI

TrainingHub already has a look: ink and paper, a deep green and brass, three faces, and a library
metaphor. The catalog is a shelf of spines, a training is a sheet, and a session's day is a ticket
torn from a desk calendar. A new screen is not a brief for a new identity. Its job is to be
unmistakably part of this one, in light and dark alike.

## Rules that hold for every screen

1. **No color literal.** No hex, `rgb` or `hsl` value in Razor or CSS. Colors come from
   `var(--mud-palette-*)`, a `--th-*` variable or a MudBlazor `Color`.
2. **No new typeface.** Only Bricolage Grotesque, Source Sans 3 and IBM Plex Mono, each in its job.
3. **No word between the tags of a `.razor`.** Every word comes from the surface's resource family in
   `src/TrainingHub.Translations`, with the same keys in the neutral, `fr` and `ru` files
   (`NoScreen_ShowsAWordItDidNotAskFor`).
4. **Days and times go through `SessionTimes`**, in Brussels time, never in the browser's zone.
5. **Reuse before inventing.** A day is a `DayTicket`, a list of trainings is a shelf of rows, and a
   section is an outlined `MudPaper` titled with `.th-cue-label`.
6. **Every branch has a bUnit test**, and every element a test touches carries a `th-*` class.

## How this skill relates to frontend-design

`frontend-design` is a general skill, vendored unmodified. Use it for its writing guidance, its
restraint (one memorable element per screen), its quality floor (responsive to a phone, visible focus,
reduced motion) and its list of generated-page tells, applied to what you add. Its starting stance does
not apply, because it assumes there is no identity yet:

- **Do not plan a palette or choose typefaces.** A new token, if a screen truly needs one, is added
  where the others live, in both themes, with its reason beside it.
- **The product's own decisions are not tells.** IBM Plex Mono labels, uppercase tracked section labels
  and a colored spine on a row were chosen for this product and recur on purpose.
- **The design plan is short.** Write down which existing shapes the screen reuses and the one
  signature element it adds, if any.

## Workflow

Copy this checklist and tick it as you go:

```
Screen change:
- [ ] 1. Charter and MudBlazor reference read in full
- [ ] 2. Neighbor screens open, shapes to reuse listed
- [ ] 3. At most one signature element, drawn from the library desk
- [ ] 4. MudBlazor written as its reference says
- [ ] 5. Changing data and stale pages exercised
- [ ] 6. Words in three languages and bUnit tests shipped
- [ ] 7. Verification loop green
```

1. **Read both references in full.** The charter, `references/traininghub.md`, holds where the
   identity lives, the faces, the palette, the shapes, the words, time, motion, access and testing
   hooks. `references/mudblazor.md` serves step 4.
2. **Open the neighbors.** Pick the screens closest to yours, on the same surface with the same kind of
   data, and reuse their components and classes before writing new ones.
3. **Spend boldness once.** If the screen earns a signature element, grow it from the library-desk
   world, such as a card, a ticket or a ledger line. Make it the only new shape on the screen and give
   it a commented section in `src/Web/TrainingHub.Blazor/wwwroot/app.css` named for what it draws.
4. **Write the MudBlazor as `references/mudblazor.md` says.** It covers renamed parameters that fail
   the build, dialogs, forms, paging, prerendering, API calls, ETags and bUnit.
5. **Test changing data.** For a paged view, load one item beyond the first page. For an action
   governed by time or capacity, exercise a stale page where the server refuses a choice that was
   available, and check the resulting state and the localized error. For overlapping requests, let an
   earlier response arrive last.
6. **Ship the words and the tests with the screen**, in the same commit. Sonar's gate wants 80%
   coverage of new code, and screens are most of it.

## Verification loop

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental
dotnet test tests/TrainingHub.Blazor.Client.Tests -c Release --no-build
dotnet test tests/TrainingHub.Architecture.Tests -c Release --no-build
```

The architecture suite checks the words in the templates, the keys in every culture file and the dark
palette restated in `app.css`. When something fails, fix it and rerun only what failed. To see the
screen itself, run the app with the dependencies started by `./scripts/start-dependencies.sh`.

## Done when

- [ ] No color literal and no `font-family` outside the three faces, in Razor or CSS.
- [ ] No word between the tags of a `.razor`, and every key exists in the neutral, `fr` and `ru` files.
- [ ] Days and times written through `SessionTimes`.
- [ ] Light and dark both right, and every animation has its `prefers-reduced-motion` override.
- [ ] Keyboard focus visible, layout usable on a phone, and decorative parts hidden from screen readers.
- [ ] A refusal the person can act on is shown where they can change their choice.
- [ ] A clean Release build with zero warnings, and a bUnit test for each branch.

## References

Step 1 reads both files in full, for a question or a review as much as for a change. The table says
where each one applies, not whether to read it.

| File | Applies to |
|---|---|
| `references/traininghub.md` | Designing or restyling anything under `src/Web/` |
| `references/mudblazor.md` | MudBlazor markup, a dialog, a form, a paged list, a prerendered component, an API call or a bUnit test |
