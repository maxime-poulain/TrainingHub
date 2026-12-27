# 0144 — Offer the deletion of a training only once it is withdrawn

- **Status:** Accepted — amended by [0151](0151-delete-a-training-only-once-its-owner-has-withdrawn-it.md): the API now refuses what the screen does not offer, a published or a withheld training; amended by [0226](0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md): the state a deletion waits for is `Draft`, which a training that was never published is in from the start
- **Date:** 2026-12-17

## Context

ADR 0050 gave a training a lifecycle and kept its deletion, with a new role: withdrawing is the
everyday act, and `DELETE /Training/{trainingId}` *"remains for the training created by mistake,
and for erasure"*. The same record says of a withdrawn training that its owner *"can republish,
rename or delete"* it.

The screen went further than the record. `Trainings.razor`, the list of a trainer's own trainings,
lost its delete button in the commit that built the lifecycle and gained nothing in its place, and
`TrainingsTests.Renders_OffersNoWayToDeleteATraining` pinned the absence. So the act the record
kept has had no door since: a trainer who creates a training by mistake can withdraw it, and it
then stays in their list for good, unless they call the API by hand.

Two things have changed since ADR 0050 that a door has to answer for.

- **A deletion now reaches into another context.** The committed fact is answered in every session
  of the training (ADR 0118): a draft is discarded, a published session nobody joined is canceled,
  and a session with participants is still delivered and takes nobody new. None of it is undone by
  creating the training again.
- **The page has three states, not two.** A `Withheld` training (ADR 0052) is offered no lifecycle
  button at all, because its owner may not move it.

`Training.MarkForDeletion` refuses nothing, and the API deletes any training its owner asks it to.
What is undecided is what the screen puts one click away.

## Decision

**A trainer deletes a training from the list of their own only once it is withdrawn, and only
through a dialog that says the deletion is final and what it takes from the training's sessions.**

- **The button exists on an `Unpublished` card and on no other.** A `Published` training is
  withdrawn first, so nothing a visitor can see is one confirmation from gone, and the everyday
  button and the irreversible one never sit side by side on the same card. A `Withheld` training
  keeps no lifecycle button, deletion included.
- **It is the last control of the card, apart from the others**, in the theme's error color, named
  by its `aria-label`, and disabled for a suspended trainer like every other write (ADR 0053).
- **`DeleteTrainingDialog` asks first.** It names the training, says the deletion cannot be undone
  — the sentence `UnpublishTrainingDialog` was rewritten to stop saying, back where it is true — and
  says what becomes of the training's sessions, in the words of ADR 0118. Only a confirmation calls
  `ITrainingClient.DeleteTrainingAsync`; a training somebody else deleted meanwhile is reported as
  gone, not as a failure.
- **The API is unchanged.** The screen narrows what is one click away, not what is permitted:
  `DELETE` still answers a published training, for the erasure ADR 0050 kept it for. This record
  binds the front end alone.

## Consequences

- **The training created by mistake has a way out**, in two steps for one that was already
  published: withdraw, then delete.
- **A trainer reads the consequences before the act**, and reads them in the screen's three
  languages. The sentence about sessions is now a second place that states what ADR 0118 decided,
  and must change with it.
- **Two steps is a cost, accepted on purpose.** A trainer set on deleting a published training
  confirms twice, in two dialogs.
- **The screen and the API disagree about a published training, on purpose.** A client other than
  this front end can still delete one in a single call.
- **`Renders_OffersNoWayToDeleteATraining` is gone**, replaced by the tests that say on which card
  the button is and on which it is not.

## Alternatives considered

**No button, as the screen was.** It keeps the irreversible act away from the everyday ones
without a word of explanation, and it is the cheapest to hold. Rejected: ADR 0050 kept deletion for
the training created by mistake, and a decision with no door is a decision only the API's readers
can use. A withdrawn mistake also keeps its title taken for as long as it exists.

**A button on every card.** One step instead of two, and the screen would offer exactly what the
API permits. Rejected: it puts the deletion of a training visitors are reading, and whose sessions
people may be enrolled in, one confirmation away from the button that withdraws it, which is the
neighborhood ADR 0050 moved it out of.

**A button on the edit page only.** Out of the list, so further from an idle click. Rejected: the
edit page is where a trainer goes to correct a training, the list is where they decide what is in
their catalog, and the two existing lifecycle buttons already live on the card.

**Refuse the deletion of a published training in the domain.** The screen and the API would then
agree. Rejected: it changes what ADR 0050 decided for erasure, where a trainer's right to have their
data removed does not wait on a withdrawal, and the cascade that deletes a departing trainer's
trainings would have to withdraw each one first.

## Verification

`TrainingDeletionRules.NoScreen_DeletesATrainingWithoutSayingWhatItTakesAway` reads the front
end's sources: every file that calls `DeleteTrainingAsync` must raise `DeleteTrainingDialog`, and
the dialog must ask for the sentence that says the deletion is final and the one that says what
becomes of the sessions. It was made to fail twice: by calling `TrainingClient.DeleteTrainingAsync`
from `CreateTraining.razor`, which has no dialog, and by taking the paragraph about the sessions
out of `DeleteTrainingDialog.razor`.

The card that carries the button is held by bUnit tests, which is where a branch of a screen can be
seen: `TrainingsTests.Renders_APublishedTraining_OffersNoWayToDeleteIt`,
`Renders_AWithdrawnTraining_OffersToDeleteIt`, `Renders_AWithheldTraining_OffersNoLifecycleButtonAndKeepsTheEditOne`,
`Renders_ASuspendedTrainer_CannotReachTheDeletion`, and
`Deleting_AsksFirst_AndDeletesNothingWhenBackedOutOf`. The first was made to fail by putting the
button on a published card. `DeleteTrainingDialogTests` holds the dialog's copy and its two
answers.
