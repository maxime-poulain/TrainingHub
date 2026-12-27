# 0151 — Delete a training only once its owner has withdrawn it

- **Status:** Accepted — amended by [0226](0226-keep-a-training-as-a-draft-until-its-trainer-publishes-it.md): what an owner deletes is a draft, withdrawn or never published
- **Amends:** [0144](0144-offer-the-deletion-of-a-training-only-once-it-is-withdrawn.md)
- **Date:** 2026-12-18

## Context

ADR 0144 put the delete button on a withdrawn training's card and on no other, and said of the API:
*"The API is unchanged … `DELETE` still answers a published training, for the erasure ADR 0050
kept it for. This record binds the front end alone."* `Training.MarkForDeletion` refused nothing,
so the screen and the API disagreed on purpose, and the functional rules recorded three questions
that disagreement left open:

- **OPEN-37.** A client other than this front end deletes a published training in one call, the
  act ADR 0144 took out of one click's reach because visitors read it and people may be enrolled in
  its sessions.
- **OPEN-36.** An owner deletes a **withheld** training too. Deleting it lifts the interdiction for
  good, and frees the place in the quota ADR 0052 made a withheld training keep, so that being
  moderated is never the way to a free slot.
- **OPEN-46.** `TrainingTransferDomainService` hands over a withheld training. The interdiction
  follows it into a catalog that earned none, and takes a place in a quota its new owner never chose
  to give.

The erasure ADR 0050 kept deletion for no longer goes through that door: an erased account takes its
trainer with it (ADR 0085), and `DeleteTrainingWhenTrainerDeletedDomainEventHandler` removes every
training the trainer owned, whatever its state, inside the same save.

A fourth question sat beside them, **OPEN-45**: an owner may still edit a withheld training, and
nothing tells the administration. It needs no code, only a decision.

## Decision

**An owner deletes only a training they have withdrawn, a withheld training stays where the
administration put it, and only the erasure of its trainer removes a training whatever its state.**

- **`Training.MarkForDeletion` refuses a published training** with `Training.StillPublished`, and a
  withheld one with `Training.Withheld`. The owner withdraws a published training first, in the two
  steps ADR 0144 already asks of the screen. Both refusals leave as `400`, as publishing a withheld
  training does.
- **`Training.EraseWithItsTrainer` is the other door**, and it refuses nothing. It raises the same
  `TrainingDeletedDomainEvent`, so every reader built from the training learns of it as before.
  `DeleteTrainingWhenTrainerDeletedDomainEventHandler` is its one caller.
- **`TrainingTransferDomainService` refuses a withheld training** with `Training.Withheld`, before
  it asks anything about either trainer.
- **An owner may still edit a withheld training, and nothing re-examines it.** The edit changes
  nothing a visitor reads while the training is withheld, and the administration reads the training
  as it stands when it decides to release it. A review loop that tells the administration of the
  change is the one ADR 0053 names as absent, and stays a later decision.

## Consequences

- **The screen and the API agree.** ADR 0144's last point is withdrawn: a client deletes a
  published training in two calls, as the screen does in two dialogs.
- **A sanction is no longer undone by its owner.** A withheld training keeps its interdiction and
  its place in the quota until the administration releases it, and it stays in the catalog it was
  withheld in.
- **The training created by mistake still has its way out**, withdrawn and then deleted.
- **Two doors raise one fact.** A reader cannot tell an owner's deletion from an erasure, and needs
  not: the training is gone either way.
- **A trainer who wants a withheld training gone erases their account, or waits for a release.**
  That is the cost of a sanction its owner cannot lift, accepted on purpose.

## Alternatives considered

**The API as ADR 0144 left it.** One call deletes any training, and a client is trusted to ask
first. Rejected: the front end is not the only client, and a sanction its owner can lift with one
`DELETE` is a sanction in name only.

**Refuse only the withheld training.** It closes the hole in the sanction and keeps one call for a
published training. Rejected: ADR 0144 already decided that a published training is withdrawn
before it is deleted, for the visitors and participants it has, and that reason holds at every door.

**One deletion behavior that takes a flag saying who asks.** One member instead of two. Rejected: a
flag is a door anybody can open by passing `true`. Two named behaviors let a rule hold who calls the
one that refuses nothing.

**Let a withheld training change hands with its interdiction.** The sanction is on the training,
not on its owner, so it could travel. Rejected: the recipient would inherit a sanction they did not
earn, and a quota place they did not choose to give.

## Verification

`NoCode_ErasesATrainingButTheErasureOfItsTrainer` reads every compiled method body of the backend
and allows `Training.EraseWithItsTrainer` one caller,
`DeleteTrainingWhenTrainerDeletedDomainEventHandler`. It was made to fail by calling
`EraseWithItsTrainer` from the layered stack's `DeleteAsync` instead of `MarkForDeletion`.
`EveryDeletion_AnnouncesItself` (ADR 0050) now accepts both behaviors as announcing a deletion. The
refusals are proven by `TrainingLifecycleTests`, `TrainingTransferDomainServiceTests`, both stacks'
delete tests, and the TestKit's `TrainingLifecycleTest` and `ModerationTest`, against both hosts.
