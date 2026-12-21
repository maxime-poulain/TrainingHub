# 0187 — Tell a participant that their training is withheld, never why

- **Status:** Accepted
- **Amends:** [0185](0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)
- **Date:** 2026-12-21

## Context

An administrator withholds a training with a written reason (ADR 0052). The Catalog announces it
with `TrainingWithheldIntegrationEvent`, which carries the reason for one reader:
`SendWithholdingNoticeWhenTrainingWithheldIntegrationEventHandler` writes it to the training's
owner.

Scheduling answers that fact as it answers an unpublished training (ADR 0118, INT-04): a session
with seats taken is kept for its participants and closed to new ones. The two answers differed in
one thing. `WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler` staged
`TrainingSessionMaintainedIntegrationEvent` for each session it was the first to keep, and the
confirmed participants were written that their session continues (NOT-12).
`WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler` staged nothing.

ADR 0185 left the page as silent as the mail. "My enrollments" read a withheld training as one its
trainer withdrew: its title, without a link and without a word. That record deferred the question
as OPEN-51: "A decision to notify participants would add a notice and a word on this page."

A member holds a confirmed seat in "Practical DDD". An administrator withholds the training. The
title stops opening its sheet, the catalog answers "not found" for it, and nobody tells the member
that the session still takes place.

The project owner settled OPEN-51: an email without a reason says that the training is no longer in
the catalog and that the session still takes place, the word "Withheld" reads beside the title, and
the reason stays confidential.

## Decision

**A participant is told that the administration withholds their training, and never why.**

- **A withholding sends the notice a kept session already sends.**
  `SessionDecisions.WithdrawTrainingReversiblyAsync` is the one step the two consumers of a
  training's reversible withdrawal go through,
  `WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler` and
  `WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler`. It applies
  `TrainingWithdrawal.Reversible` and stages one `TrainingSessionMaintainedIntegrationEvent` for
  each session that withdrawal is the first to keep for its participants, in the commit that keeps
  it (ADR 0132). The confirmed participants then receive NOT-12 as it was written: the training no
  longer appears in the public catalog, the session remains on schedule and no action is needed.
  Its words name neither the administration nor a reason, and they do not change.
- **A session is announced once.** A session already kept stages nothing: one whose training was
  unpublished before it was withheld, or a fact delivered twice. A release stages nothing either.
  The Catalog publishes no fact for it and notifies nobody (NTF-06), the training lands on
  `Unpublished` (ADR 0052) and the session stays kept (ADR 0118), so nothing changes for whoever
  holds a seat.
- **The word is read from the Catalog, never stored.** `ITrainingOfferQuery.FindWithheldAsync`
  names which of some trainings the administration withholds, as identifiers.
  `EnrollmentSessionProjections.TitledAsync` asks it about the trainings of a page that are off the
  offer, and about no other. `EnrollmentSessionDto.TrainingIsWithheld` and
  `EnrollmentSessionHttpResponse.TrainingIsWithheld` carry the answer on a member's two reads of
  their own enrollments, in both stacks. Nothing is copied onto the enrollment or the session, so a
  release takes the word away at the next read.
- **"My enrollments" says the word beside the title**, in English, French and Russian (ADR 0089):
  "Withheld", "Retenue", "Изъят", the words the trainer and the administration already read.
  - The title stays as it was, neither struck through nor a link: the session still takes place.
  - The word is said of the training, whatever became of the enrollment, whose own status reads
    apart.
  - A present title that differs is still said under it.
- **The reason stays its owner's.** Four things keep it there, and one rule reads them:
  - `TrainingWithheldIntegrationEvent.Reason` is read by the notice to the owner and by nothing
    else.
  - Every question of `ITrainingOfferQuery` answers yes or no, or identifiers.
  - `TrainingSessionMaintainedIntegrationEvent` carries the session's identifier alone.
  - A member's read says four things of a training: its identifier, its present title, whether it
    is on offer and whether it is withheld.
- **This amends ADR 0185**, whose page read a withheld training as one its trainer withdrew, and
  settles OPEN-51.

## Consequences

- **The mail does not tell the two withdrawals apart, and the page does.** A participant reads the
  same notice whether the trainer unpublished the training or the administration withheld it. The
  word on the page says which. The project owner chose to say that much, and no more.
- **Not every holder of a seat is written to.** NOT-12 goes to confirmed participants of a session
  first kept by this withdrawal. A participant whose session was already kept is told nothing new
  by mail and reads the word on the page. So does a member whose enrollment ended.
- **A release is silent.** The word goes, and the title stays without a link until the trainer
  publishes the training again.
- **A member's read may ask the Catalog a third question.** Only a page that names a training off
  the offer asks which are withheld: one more round trip, whatever the page's length. A page whose
  trainings are all on offer asks nothing more than before.
- **The two reversible withdrawals of a training are one step now.** A change to the notice of one
  reaches the other, which is what INT-04 states: the same rule as an unpublished training. A
  trainer's suspension is no part of it: it cancels the sessions (INT-06), and the cancellation is
  what their participants are told.
- **The notice still waits for its delivery to judge the session.** A session canceled, over or
  postponed without a new date by then is skipped, as NOT-12 already decided.

## Alternatives considered

**Say nothing, as before.** A moderation stays between the administration and the training's owner.
Rejected by the project owner: a member who holds a seat sees the title stop opening and the catalog
answer "not found", and has to guess whether the session still takes place.

**Write to participants and add no word to the page.** The notice already says what matters.
Rejected: the page would go on showing a title that opens nothing, with nothing to explain it weeks
after the mail, and a participant whose session was already kept receives no mail at all.

**Give the reason, in the mail or on the page.** A participant could judge whether to keep the
seat. Rejected: the administration writes the reason to the training's owner, it may quote a
complaint or name a person, and it would have to cross into Scheduling, whose facts carry no
confidential note.

**A notice of its own, saying that the administration acted.** Its words could differ from those of
a trainer's withdrawal. Rejected: what a participant needs is the same in both cases, the session
goes on and nothing is asked of them, and a second fact, a second consumer and three more
translations would say it twice.

**Announce every withholding, a session already kept included.** No participant would miss the
mail. Rejected: those participants were already written that their session continues, and a fact
delivered twice would write to them again.

**Announce the release.** The word leaves the page, and a mail could say so. Rejected: the training
is still off the catalog and the session still takes place, so the mail would announce nothing a
participant acts on, and the Catalog would have to publish a fact it has no other reader for.

**A port of its own for the word.** The offer question would keep its two forms. Rejected: the
Catalog's `TrainingOfferQuery` already holds what "on offer" means from the same three states, and
a second adapter would have to agree with it on which trainings are withheld.

**One answer per training, a state to switch on.** One round trip instead of two. Rejected: it
would hand Scheduling the Catalog's lifecycle as a value, and the usual page, whose trainings are
all on offer, already stops after one question.

**Store the fact on the session when the withholding is heard.** The read would ask the Catalog
nothing. Rejected: a release would need a consumer of its own to clear it, a delivery that fails
would leave the word on the page, and the state is the Catalog's to state.

## Verification

`WithheldTrainingRules.AParticipant_IsToldThatTheirTrainingIsWithheld_AndNeverWhy` reads the
compiled bodies and the public members of the backend. The two consumers of a training's reversible
withdrawal call `SessionDecisions.WithdrawTrainingReversiblyAsync`, and nothing else does.
`TrainingSessionMaintainedIntegrationEvent` declares the session's identifier and nothing more.
`SendWithholdingNoticeWhenTrainingWithheldIntegrationEventHandler` alone reads
`TrainingWithheldIntegrationEvent.Reason`. Every method of `ITrainingOfferQuery` answers a `bool` or
a set of identifiers. `EnrollmentSessionDto` and `EnrollmentSessionHttpResponse` say of a training
its identifier, its title, whether it is on offer and whether it is withheld, the last as a `bool`.
It was made to fail three times: by reading `integrationEvent.Reason` in Scheduling's
`WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler`, by adding a
`TrainingWithholdingReason` property to `EnrollmentSessionDto`, and by taking the withheld consumer
back to `SessionDecisions.ApplyAsync`, around the shared step.

Tests carry the behavior:

- `SessionWithdrawalConsumerTests.AWithheldTraining_IsAnsweredAsAnUnpublishedOne` for the notice
  staged once, without the reason, and
  `SessionWithdrawalConsumerTests.WithholdingATrainingAlreadyUnpublished_StagesNoSecondNotice` for a
  session already kept.
- `TrainingOfferQueryTests.OfSeveralTrainings_OnlyThoseWithheldAreNamed` for the Catalog's answer,
  and `EnrollmentTrainingStandingTests` for the question asked only about trainings off the offer.
- `MyEnrollments_SayThatTheTrainingIsWithheld_UntilItIsReleased`, in
  `EnrollmentApplicationServiceTests` and in `EnrollmentHandlerTests`, for the two stacks.
- `EnrollmentsTests` for the page: the word in the three languages beside a title left as it was,
  the enrollment's own status beside it, a rename under it, and no word once the training is
  released.
- `AdministrativeNoticeTest.WithholdingATraining_TellsItsParticipantsThatTheirSessionContinues_AndNeverWhy`,
  run by both hosts, for the mail received, the two reads and the release.
