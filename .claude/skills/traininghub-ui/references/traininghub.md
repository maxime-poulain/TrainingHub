# The TrainingHub charter

What a new screen of this application has to agree with. Read it before designing anything under
`src/Web/`; each line points at the file that holds the real value, which wins if this page ever
disagrees with it.

## Contents

1. Where the identity lives
2. Faces and their jobs
3. Palette
4. The vocabulary of shapes
5. Words
6. Time
7. Motion and access
8. Testing hooks

## 1. Where the identity lives

- `src/Web/TrainingHub.Blazor.Client/Layout/MainLayout.razor` — the `MudTheme`: both palettes and
  the typography. It is the one theme; there is no other override anywhere.
- `src/Web/TrainingHub.Blazor/wwwroot/app.css` — the one application stylesheet: the topic hues,
  the dark palette restated for the prerendered pass, and every `th-*` class. A screen's own styles
  go here, in a section named for what they draw, with a comment saying what the shape means.
- `src/Web/TrainingHub.Blazor/Components/App.razor` — the fonts the page loads.

No component carries a `style` color or a hex value: colors come from `var(--mud-palette-*)` or a
MudBlazor `Color`, so light and dark both stay right.

## 2. Faces and their jobs

Three faces, three jobs, and nothing else is loaded:

- **Bricolage Grotesque** — the display voice: `h4`–`h6`, titles, the figures a screen is read by
  (a day number, a row's title). Weights 600–800.
- **Source Sans 3** — the body: everything a person reads as text.
- **IBM Plex Mono** — the utility voice: labels, counts, captions, times, the machine's half of the
  screen. Section labels use `.th-cue-label` (uppercase, tracked, secondary color).

## 3. Palette

Ink, paper, a deep green and brass, with a near-black dark mode:

| Role | Light | Dark |
|---|---|---|
| Background | `#F6F5F1` | `#0E0F10` |
| Surface | `#FDFCFA` | `#191B1D` |
| Text | `#1E241F` | `#F2F3F4` |
| Secondary text | `#5A6157` | `#9BA1A6` |
| Primary (green) | `#1D4F3A` | `#57A883` |
| Secondary (brass) | `#B08A3E` | `#D2AC63` |
| Lines | `#E2DFD7` | `#2A2E31` |

Use them through the variables: `--mud-palette-primary`, `--mud-palette-surface`,
`--mud-palette-lines-default`, `--mud-palette-text-secondary`, and so on. Changing a dark value
means changing it in both `MainLayout.razor` and `app.css`'s `:root[data-theme="dark"]` block; an
architecture rule compares the two (ADR 0077).

Each catalog topic owns one muted hue, `--th-spine-<topic>`, the same wherever the topic appears.
They encode a fact — a topic is a shelf — so never use them as decoration.

## 4. The vocabulary of shapes

The product is a library and its desk. Existing shapes, to reuse before inventing:

- **The shelf and its rows** (`.th-shelf`, `.th-row`, `.th-spine`) — the catalog: a row is a spine
  on a shelf, one thick colored edge carrying the topic.
- **The sheet** (`.th-sheet`, `.th-sheet-spine`) — one training read in full, with its topic bands.
- **The day ticket** (`DayTicket`, `.th-day*`) — a day a session is delivered on, as a sheet torn
  from a desk calendar: weekday and month in mono, the day number in the display face, a top edge
  in the primary color. Every session time on the trainer's surface takes this shape.
- **The quiet way back** (`.th-back`), empty states as an icon over one sentence and one action,
  and outlined `MudPaper` sections titled with `.th-cue-label`.

A new signature element should belong to this world — something found on a library desk — and be
the only new shape on its screen.

## 5. Words

- **No word between the tags of a `.razor`.** Every word comes from a localizer, or the build fails
  (`NoScreen_ShowsAWordItDidNotAskFor`). Symbols such as `–` or `€` inside a template are fine; the
  euro sign belongs in the resource sentence, not beside it.
- **Each surface has its own family** in `src/TrainingHub.Translations` (`CatalogResources`,
  `TrainingResources`, `SessionResources`, `EnrollmentResources`, …), neutral English with `fr` and
  `ru` files carrying exactly the same keys. A new screen ships its words in the three languages.
- **Whole sentences, never fragments:** `{0}` templates where data joins, and a second entry where
  a plural would change the sentence's shape — or a wording without a plural ("Seats left: {0}").
- **American spelling** in the neutral file and in every identifier and comment.
- **Copy names what the person controls**, in sentence case: "Save the price", then "Price saved."
  An error says what went wrong and what to do; an empty state invites the one useful action.

## 6. Time

Sessions are planned and read in Brussels time and travel as instants. Write a day or a time with
`SessionTimes` (`Day`, `Time`, `Weekday`, `DayOfMonth`, `MonthAndYear`), and turn a picker's value
into what the API expects with `SessionTimes.AsApiDay` and a `TimeSpan`. Never format an instant in
the browser's own zone: a participant abroad would read the wrong hour.

## 7. Motion and access

- Motion is rare and earned: rows shelve in (`th-shelve`) with a small stagger, a spine widens on
  hover. Every animation has its `prefers-reduced-motion` override in the same file.
- Keyboard focus is visible: `outline: 2px solid var(--mud-palette-secondary)` with an offset, as
  on `.th-row:focus-visible`.
- A shape drawn for the eye carries its meaning for the ear: the day ticket hides its decorative
  parts with `aria-hidden` and gives the full date in `.th-visually-hidden`.
- Layouts work down to a phone: `MudStack` with `Wrap`, `MudGrid` items at `xs="12"`, and
  `MudTable` keeps its `DataLabel`s for the stacked layout.

## 8. Testing hooks

bUnit tests find elements by `th-*` classes, not by text or structure: give every element a test
will click or read a class named for what it is (`th-session-publish`, `th-planning-add`). Every
branch of a new screen gets a test — Sonar's gate requires 80% coverage of new code, and screens
are most of it.
