---
name: traininghub-ui
description: TrainingHub's own visual identity and screen conventions for the Blazor WebAssembly front end with MudBlazor 9 — theme, faces, palette, the th-* class vocabulary, words in three languages, Brussels time, dialogs, bUnit tests. Use it whenever you write, restyle or review anything under src/Web/ (a .razor page, component or dialog, app.css, the theme in MainLayout) or the words a screen asks for in src/TrainingHub.Translations, even when the request does not mention design or styling. Read it before frontend-design, and let it win wherever the two disagree.
---

# TrainingHub UI

TrainingHub already has a look: ink and paper, a deep green and brass, three faces, and a library
metaphor — the catalog is a shelf of spines, a training is a sheet, a session's day is a ticket torn
from a desk calendar. A new screen is not a brief for a new identity. Its job is to be
unmistakably part of this one, in light and dark alike, so that a person moving from the catalog to
their sessions never feels they have changed products.

## How this skill relates to frontend-design

`frontend-design` is Anthropic's general skill, vendored unmodified so that an upstream update stays
a copy. Use it for what it does well here:

- the writing guidance — name what the person controls, keep an action's name through the flow,
  make an empty screen an invitation to act;
- restraint — one memorable element per screen, everything around it quiet;
- the quality floor — responsive down to a phone, visible keyboard focus, reduced motion respected;
- the calibration list of generated-page tells, for anything genuinely new.

Its starting stance does not apply, because it assumes there is no identity yet:

- **Do not plan a palette or choose typefaces.** Every color comes from the theme's variables and
  every face is one of the three already loaded. A new token, if a screen truly needs one, is added
  where the others live, in both themes, with the reason written beside it.
- **The product's own decisions are not tells.** IBM Plex Mono for labels, uppercase tracked
  section labels (`.th-cue-label`), a colored spine on a row — these were chosen for this product
  and recur on purpose. The calibration list judges what you add, not what is already here.
- **The design plan is short.** Instead of a token system, write down which existing shapes the
  screen reuses and the one signature element it adds, if any.

## The method

1. **Read the charter**, `references/traininghub.md`: where the identity lives, the faces and their
   jobs, the palette, the vocabulary of shapes, words, time, motion and access, testing hooks.
   Each line names the file that holds the real value, which wins if the two ever disagree.
2. **Look at the neighbors.** Open the screens nearest to the one you are writing — same surface,
   same kind of data — and reuse their classes and components before writing new ones. A day is a
   `DayTicket`; a list of trainings is a shelf of rows; a section is an outlined `MudPaper` titled
   with `.th-cue-label`.
3. **Spend boldness once.** If the screen earns a signature element, grow it from the library-desk
   world (a card, a ticket, a ledger line), make it the only new shape on the screen, and give it a
   commented section in `app.css` named for what it draws.
4. **Write the MudBlazor with `references/mudblazor.md` open**: MudBlazor 9 renamed parameters that
   now fail the build, and the dialogs, forms, paging, prerendering and API calls each have a
   pattern this repository already settled.
5. **Ship the words and the tests with the screen.** Every word comes from the surface's resource
   family in English, French and Russian; every element a test touches carries a `th-*` class; every
   branch has a bUnit test, because Sonar's gate wants 80% coverage of new code.

## Before calling a screen done

- No hex, `rgb` or `hsl` literal and no `font-family` outside the three faces, in Razor or CSS.
- No word between the tags of a `.razor`; keys exist in the neutral, `fr` and `ru` files.
- Days and times written through `SessionTimes`, never in the browser's zone.
- Light and dark both right; every animation has its `prefers-reduced-motion` override.
- A clean Release build with zero warnings, and the bUnit tests for each branch.
