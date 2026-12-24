# 0216 — Open a question on the answer that changes nothing

- **Status:** Accepted
- **Date:** 2026-12-24

## Context

The site asks before it cancels an enrollment, gives up a class or removes an occurrence. Eighteen calls to
MudBlazor's `ShowMessageBoxAsync` asked those questions, and every one opened with the focus on the button that
confirms ([Issue #452](https://github.com/maxime-poulain/TrainingHub/issues/452)). Toto pressed Enter on
"Withdraw", the question opened, and a second Enter or a key held too long answered it. The enrollment was gone
before Toto had read anything.

No option changes that. The message box wraps its buttons in a focus trap of its own that opens on its last
child, so `DialogOptions.DefaultFocus` moves the focus to the dialog and the inner trap then takes it to the
button that confirms.

Escape closed four of those questions. The fourteen others stated no `DialogOptions`, and the provider's
default leaves Escape without effect. `EveryDialog_SaysWhetherEscapeCloses` (ADR 0093) reads the options a
screen builds, so a call that built none went unseen.

## Decision

**A question asked before an action opens on the answer that changes nothing, and every screen asks it through
`ConfirmationDialogs.AskAsync`.**

- **`ConfirmationDialog` puts that answer first and opens the focus there.** It takes one or two other answers,
  so a question with three keeps its three. The text of the harmless answer is a required parameter: no
  question can be asked without a way out.
- **Backing out is one answer, however it is given.** The button, Escape and a click outside all answer `null`,
  and the caller sends nothing.
- **No screen names MudBlazor's message box**, neither `ShowMessageBoxAsync` nor `MudMessageBox`.
- **A dialog with content of its own keeps its own component.** `LeaveSessionDialog` and the dialogs that hold a
  form open on the dialog itself, where Enter answers nothing. This record does not cover them.

## Consequences

- **Confirming takes a deliberate move** to the button that confirms, with Tab or the pointer.
- **Enter pressed twice closes the question before it is read.** Nothing is sent, the focus returns to the
  button that asked, and the person can ask again. A key held down opens and closes the question until it is
  released.
- **The site owns a small dialog the library already offers.** Its look follows the theme like any other
  dialog, and a change of the library's message box no longer reaches it.

## Alternatives considered

**`ShowMessageBoxAsync` with other options.** What the code had, and nothing to maintain. Rejected: the focus
trap around the buttons ignores the options, and reversing the order of the buttons only makes it open on the
first one, which then confirms.

**Opening on the dialog itself, as the dialogs with a form do.** A second Enter would leave the question open to
be read. Rejected: the focus would sit on no answer at all, so a person at the keyboard would not see where
they are, and the choice expected of them is one of two or three buttons.

**Asking each screen to state its focus and its Escape.** No shared code. Rejected: fourteen calls out of
eighteen had already left Escape out, and the next screen would too.

## Verification

`ConfirmationRules.EveryQuestion_IsAskedThroughTheSharedDialog` reads every screen of `src/Web`. It was made to
fail by asking one question of `TrainerCalendar.razor` with `ShowMessageBoxAsync` again, and by declaring a
`MudMessageBox` in `WaitingList.razor`.

`ConfirmationDialogTests` proves the order of the answers, what each one gives, Escape and the click outside.
`EnrollmentsTests.AQuestion_OpensOnTheHarmlessAnswer_AndEscapeSendsNothing` holds a question with two answers
and the one with three. They read the call that moves the focus, not where the browser puts it. That was
checked in Chromium on the same two questions: Enter twice, Enter held, Escape and a click outside sent
nothing, and Tab then Enter sent the answer reached.
