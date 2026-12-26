# 0226 — Keep a training as a draft until its trainer publishes it

- **Status:** Accepted
- **Amends:** [0001](0001-paginate-on-the-query-side-over-a-total-order.md), [0029](0029-answer-a-list-the-same-way-on-both-hosts.md), [0050](0050-retire-a-training-rather-than-delete-it.md), [0052](0052-make-an-administrative-removal-a-state-of-its-own.md), [0071](0071-give-the-catalog-a-second-published-order.md), [0144](0144-offer-the-deletion-of-a-training-only-once-it-is-withdrawn.md), [0151](0151-delete-a-training-only-once-its-owner-has-withdrawn-it.md), [0163](0163-serialize-catalog-growth-per-trainer.md)
- **Date:** 2026-12-26

## Context

ADR 0050 gave a training two states and no `Draft`, "because there is no drafting": `POST /Training` created a complete
training that was on offer the moment it was saved. A trainer who wanted to write in several sittings had to publish first
and unpublish afterwards, and a trainer with ten published trainings could write nothing at all, because creation asked
the quota.

The owner changed that ([#492](https://github.com/maxime-poulain/TrainingHub/issues/492)). A trainer starts a training with
a title, comes back to it, and publishes it when it is ready.

A draft also bends two decisions that read a training's creation as its arrival in the catalog. ADR 0071 sorts the newest
trainings by `CreatedOn`, so a training written in March and published in June would arrive below everything published in
between. ADR 0001 gives every paged list the order of creation, so the training somebody is working on would sink in their
own list under the ones they created later.

## Decision

**A trainer keeps a training as a draft until they publish it, and a published training is always complete.**

```
Training :  Draft ⇄ Published          a withheld training is released as a Draft
```

- **`Draft` replaces `Unpublished`.** One word names what a trainer keeps to themselves, whether they never finished it or
  took it back. `TrainingStatus` holds `Draft`, `Published` and `Withheld`. A release lands on `Draft`, never on
  `Published`, for the reason ADR 0052 gives. The verb keeps its name: unpublishing takes a published training back to a
  draft, through `Training.Unpublish`, `POST /Training/{trainingId}/unpublish` and `TrainingUnpublished*Event`.
- **A draft needs a title alone.** `Training.CreateDraftAsync` leaves the description, the prerequisites, the acquired
  skills and the topics to later. The title obeys its length and stays unique among the trainer's trainings, so they can
  find the draft again and publish it without a surprise.
- **The aggregate alone judges what a published training needs.** `MissingToBePublished` asks for a description,
  prerequisites, acquired skills and at least one topic, and answers one `Training.Incomplete` error per missing part.
  Three behaviors ask it: `CreateAsync`, `PublishAsync` and, while the training is published, `EditAsync`. The boundary
  requires the title and nothing else (ADR 0043).
- **A draft holds no place in the quota, and nothing limits how many there are.** `CreateDraftAsync` takes no counter.
  The quota is asked at each publication, whichever door it comes through, and a withheld training goes on counting,
  whether it was published before or not (ADR 0052).
- **Saving and moving are one operation.** `POST /Training` and `PUT /Training/{trainingId}` take an optional `status`,
  `Draft` or `Published`. Without it a creation publishes and an edit moves nothing. `TrainingEdition.ApplyAsync` holds
  the order for both stacks: a training leaves the catalog before its content is judged, because a draft may be
  incomplete, and enters it after, because the content being saved is the one that has to be complete. A refusal at any
  step saves nothing.
- **An edit that publishes takes the lock of ADR 0163,** and `TrainingEdition.Publishes` answers whether it does. Any other
  edit waits for nobody.
- **The newest training is the last one published for the first time.** `Training.FirstPublishedOn` is written by the first
  publication and by nothing else. A training taken back to a draft and published again is back, not new. It keeps its
  place.
- **“My trainings” is ordered by last change.** The training a person worked on last comes first, over a total order like
  every other list (ADR 0001): `LastChangedFirst`, which both stacks call. Every save of the training counts, its
  publication, its transfer and its withholding included. The administration's list keeps `NewestFirst`.
- **An unverified or suspended trainer creates nothing,** a draft included. Creating a training is still one of the two
  doors to owning one, which is where ADR 0090 asks.

## Consequences

- A trainer writes in several sittings, and a trainer at the quota prepares the next training before giving up a place.
- **A published training cannot be revised in private.** A change to it is public as soon as it is saved. Taking it back to
  a draft first cancels its sessions without participants and closes the others to new ones, and publishing it again
  brings none of that back (ADR 0118). The screen says so before it saves.
- **Three columns become nullable**, and the database no longer promises what the aggregate does: a published row without a
  description is a defect only the domain prevents. A reader that projects a training handles the absence.
- **A draft leaves the public page when the index has followed,** through the outbox, as an unpublished training did. The
  detail port still takes its visibility from the index alone (ADR 0062). Until the fact is delivered, a visitor may read
  a complete training just taken back to a draft, with the changes the same action saved. One that lost its
  description, prerequisites or acquired skills answers `404` at once, because the page has nothing whole to show.
- **Nothing bounds the drafts of one trainer.** A cap would come back as a rule of its own the day somebody abuses it.
- **A draft keeps its title.** A trainer renames or deletes a forgotten draft before using its title again.
- “Last change” is the training's own modification stamp, so an administrator who withholds or releases a training moves
  it in its owner's list too, and a training received by transfer arrives at the top of the recipient's.
- **The migration takes every stored training as first published at its creation**, which is what a training born published
  was, and turns `Unpublished` into `Draft`. Its `Down` loses the difference: a draft nobody ever published comes back as
  an unpublished training, with a filler sentence where a required text was missing, and the first publications are gone.

## Alternatives considered

**`Unpublished` beside `Draft`, the first for what was taken back, the second for what was never offered.** It keeps the
history in the word. Rejected: the two allow the same acts, count the same and show the same to a visitor, and a state
that changes nothing about what is permitted is the state ADR 0050 refused to add. `FirstPublishedOn` already tells them
apart for whoever needs to know.

**A private copy of the changes while the published version stays on offer.** It is what a trainer correcting a published
training would like best. Rejected: it is a second version of every field, with a merge, a title to keep unique twice and
an answer to give when the copy outlives its training. Nobody asked to revise in private, only to start in private. The
model does not prevent adding it later.

**Two calls, `PUT` and then `/publish`.** It needs no new parameter and keeps each endpoint to one act. Rejected: the
first can succeed and the second fail, so the form would report half a success, and taking a training back while emptying a
part would need the opposite order. The version check would also compare the second call with a version the first one just
replaced. `/publish` and `/unpublish` stay for the list, where nothing is edited.

**Fields required at the boundary when `status` is `Published`.** The refusal would come before any work. Rejected: an edit
without a `status` depends on the state of the training, which no contract knows, so the aggregate would have to ask again
and the rule would live twice. ADR 0043 gives it one owner.

**The newest training is the last one modified.** It needs no new column. Rejected: a corrected comma would put a training
back on top of the catalog, and the order would reward editing. The date of the last publication has the same flaw in two
clicks: unpublish, publish.

**`CreatedOn`, as ADR 0071 had it.** Already there and never moving. Rejected: it dates the first line of a draft, not the
day the public could read the training.

**Drafts counted in the quota, or capped on their own.** It would bound what one account stores. Rejected: a trainer with
ten published trainings would have to take one down to prepare the next, and the quota measures what the public is offered,
which a draft is not.

**The verb, the route, the facts and the error code renamed with the state**, as `ReturnToDraft` would be. One word less to
learn. Rejected: the act is still the opposite of publishing, `Training.AlreadyUnpublished` and the `TrainingUnpublished`
fact are contracts other readers hold, and Scheduling already says “unpublish” for the same act on a session.

## Verification

`TrainingDraftRules` holds the decision:

- `EveryBehaviorThatPublishesOrEdits_AsksWhatIsMissing` reads the behaviors of `Training`. It was made to fail by removing
  the question from `PublishAsync`.
- `EveryPublication_KeepsTheDateOfTheFirst` was made to fail twice: by a plain assignment in `PublishAsync`, which would
  date a training again when it comes back, and by a `CreateAsync` that no longer dates what it publishes.
- `NoDraft_AsksTheQuota` was made to fail by an `ITrainingCounter` among the parameters of `CreateDraftAsync`.
- `OnlyTheSharedEdition_EditsATraining` reads the compiled calls. It was made to fail by a call to `Training.EditAsync` in
  `EditTrainingCommandHandler`.

Three older rules follow the decision. `EveryCatalogIncrease_ProtectsTheReceivingTrainersQuota` now covers both edits and
accepts a lock left out for a draft alone. It was made to fail by skipping the lock on a condition of its own,
`training.FirstPublishedOn is null`, in `TrainingApplicationService.EditAsync`. `EveryStatusTransition_AnnouncesItself`
now sees a status written by a factory, and was made to fail by a `CreateAsync` that raised nothing.
`EveryMomentTheModelStores_IsStoredAtFullPrecision` now knows `FirstPublishedOn`, and was made to fail by a mapping without
its precision (ADR 0005).

What a rule cannot read is tested: `TrainingDraftTests` in the domain, and the shared TestKit over both hosts.
