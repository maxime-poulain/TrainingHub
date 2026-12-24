# MudBlazor and Blazor in this repository

The traps that cost a build, a review or a quality gate here. MudBlazor is pinned in
`Directory.Packages.props`; check its version before trusting anything below, and read the
component's own documentation when a parameter is not listed here.

## Contents

1. Parameters that changed in version 9
2. Dialogs and message boxes
3. Forms and inputs
4. Lists, tables and paging
5. Prerendering
6. Talking to the API
7. Testing with bUnit

## 1. Parameters that changed in version 9

- MudBlazor ships an analyzer, and an illegal attribute is a build error (`MUD0002`) whose message
  names the replacement. Read it rather than guessing: `MudTabs.PanelClass` became
  `TabPanelsClass`, for instance.
- `MudToggleIconButton` binds `@bind-Toggled`. `MudList`, `MudListItem`, `MudChip` and
  `MudChipSet` need `T`, even when they only display.
- `MudButton` has no loading parameter: disable it on a busy flag and put a small
  `MudProgressCircular` inside.
- `MudStepper` is marked as still under development, with breaking changes possible: prefer a page
  with `MudTabs` or separate sections.

## 2. Dialogs and message boxes

- A dialog component has `MudDialog` at its root and takes
  `[CascadingParameter] private IMudDialogInstance MudDialog { get; set; }`; it ends with
  `MudDialog.Close(DialogResult.Ok(value))` or `MudDialog.Cancel()`.
- Open it through a small static helper in `Infrastructure/` (`ReasonDialogs`, `EnrollDialogs`,
  `OccurrenceDialogs`): typed `DialogParameters<TDialog>`, `ShowAsync<TDialog>`, unwrap the result.
  State `CloseOnEscapeKey = true` explicitly — the provider's default is unset (ADR 0093).
- A confirmation is `ConfirmationDialogs.AskAsync(DialogService, title, message, yesText:, cancelText:)`,
  with `noText:` for a third answer. It answers `bool?`: `true` for yes, `false` for no, `null` when the
  person backs out. MudBlazor's own message box opens on the button that confirms (ADR 0216).
- A refusal the person can act on is shown inside the dialog (a `MudAlert`), where they can change
  their choice; a toast leaves before it is read.

## 3. Forms and inputs

- A `MudForm` whose fields are all single-line needs `OnEnterPressed`, or a rule fails
  (`FormRules`). A screen of independent parts can skip `MudForm` and enable each save button on
  presence instead; the domain judges meaning and its refusal is shown by name.
- `MudDatePicker` binds `@bind-Date` to a `DateTime?`; `MudTimePicker` binds `@bind-Time` to a
  `TimeSpan?` with `AmPm="false"`. `MudNumericField` takes non-null `Min`/`Max`, and `0.0` for a
  double.
- `MudSelect` over a nullable type: `T="int?"` and items valued `@((int?)value)`.

## 4. Lists, tables and paging

- A server-paged list here is a `MudTable` over the page's `Items` with a `MudPagination` below it
  (1-based), not `MudTablePager`, whose built-in English strings would bypass the localizers.
- Give every `MudTd` a `DataLabel` so the stacked phone layout still names each value.
- A list of a handful of richer items reads better as outlined `MudCard`s in a `MudStack`.

## 5. Prerendering

- Only the catalog's routes prerender (ADR 0072); every other page renders in the browser alone.
- A component that sits on a prerendered page and injects a client needs that client registered
  on the server host too (`src/Web/TrainingHub.Blazor/Program.cs`), or the prerender fails.
- Data that moves by the minute (seats left) loads in `OnAfterRenderAsync(firstRender)`, so the
  prerender does not freeze a stale value under a button that wakes later. Data worth indexing
  travels through `PersistentComponentState`, as the catalog pages do.
- Nested `AuthorizeView`s need distinct `Context` names; `MudMenu`'s `ActivatorContent` already
  owns `context`.

## 6. Talking to the API

- The generated clients live in `TrainingHub.GeneratedClients`; register each in
  `Extensions/ServiceCollectionExtensions.cs` before a screen injects it.
- Refusals arrive as `ApiException<ProblemDetails>`; show them with
  `ProblemDetailsMessages.Read(problem, fallback)`, which reads the translated domain sentences.
  Any other exception goes to `Console.Error` and the person gets one localized sentence.
- For a conditional edit, send the `ETag` from the GET as `If-Match`, including the quotes.
  On success the API returns `200 OK` with the updated resource and its new `ETag` (ADR 0010).
  The generated edit methods expose only the body. Before the next edit, reload the resource
  with the generated GET method and read the `ETag` from `SwaggerResponse<T>.Headers`
  (see `wrapResponseMethods` in `generator.nswag`).
- A missing or invalid `If-Match` on a conditional edit returns `428`. A stale version returns
  `412`. Warn the user and let them review the current version before retrying. If a write
  without a precondition loses a race, the API returns `409` (ADR 0164). Never retry automatically.

## 7. Testing with bUnit

- Derive from `ComponentTest`; register mocks of the generated clients in the constructor.
- A dialog is tested through a rendered `MudDialogProvider` and the real `IDialogService`; to
  drive a page that opens one with a known answer, mock `IDialogService.ShowAsync<TDialog>(string,
  DialogParameters, DialogOptions)` and return an `IDialogReference` whose `Result` is the answer.
- `AddAuthorization()` with `SetAuthorized` and `SetPolicies` stands in for the caller.
- Assert on `th-*` classes and on the snackbar's messages (`Shown()`), in the neutral English.
