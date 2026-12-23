# 0208 — Link a refused participant to the trainer only while they have a public page

- **Status:** Accepted
- **Amends:** [0147](0147-let-a-trainer-refuse-an-enrollment-for-a-motive.md)
- **Date:** 2026-12-23

## Context

ADR 0147 tells a refused participant how to write to the trainer: the email "links the way to write
to that trainer (ADR 0082); 'My enrollments' shows the same". Both link to
`/catalog/trainers/{trainerId}`, the page that carries the contact form.

That page is "offered or invisible" (ADR 0070): it answers only while the search index holds an
entry on offer for the trainer. A trainer keeps the right to refuse an enrollment after withdrawing
their only training, because its session stays published for its participants (ADR 0118). Nothing
asked whether the page existed, so the participant was sent to a page that is not found, and a
message to that trainer would have been refused as well (ADR 0153).

The page is the Catalog's and the refusal is Scheduling's. No question asked across the two contexts
said who has a public page. The nearest, `ITrainingOfferQuery`, is about trainings and reads the
write model, for a publication committed at once (ADR 0119).

The project owner decided
([Issue #423](https://github.com/maxime-poulain/TrainingHub/issues/423)): without a public page, the
link and its sentence are left out of the email and of "My enrollments".

The Verification section of ADR 0147 also went stale
([Issue #431](https://github.com/maxime-poulain/TrainingHub/issues/431)). It was written while that
record was proposed and says that nothing builds the decision, which is built. A merged body is never
rewritten (ADR 0039), so this record says below what defends ADR 0147 today, and its status points
here.

## Decision

**A refused participant is given the way to write to the trainer only while that trainer has a public
page, and the Catalog alone says whether they have one.**

- **One question, about trainers.** `ITrainerPublicPageQuery.FindWithPublicPageAsync`, declared where
  no context owns it (ADR 0116), takes the identifiers of some trainers and answers those who have a
  public page. A trainer with nothing on offer, a suspended one and one who no longer exists are
  absent alike.
- **The adapter that serves the page answers it.** `CatalogDetailQuery` implements
  `ICatalogDetailQuery` and this port, and both start from one definition of an entry on a public
  page. The index decides here too, as it does for the page (ADR 0062).
- **The notice asks when it is delivered.**
  `NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler` asks once it knows whom it writes to,
  and hands `INotificationComposer.EnrollmentRefused` the trainer or nothing. Without one, the notice
  leaves out the link and the sentence that introduces it, and says the rest unchanged.
- **"My enrollments" asks when it is read.** `EnrollmentSessionProjections`, which both stacks read
  through, asks once for a whole page about the trainers who refused one of its enrollments, and asks
  nothing when nobody was refused. `RefusedByTrainerId` is null for a trainer without a public page. The
  screen already shows a link only when that field holds a value.
- **The refusal is always told.** Its date, the refund due and everything else ADR 0147 promises stay
  as they were.

## Consequences

- **The two can differ, and both are right.** The email is a snapshot: a link sent while the page
  existed leads nowhere once the trainer withdraws, and nothing sends a second one. "My enrollments" is
  read live: the link leaves with the page and comes back with it.
- **The answer is as fresh as the page.** The index learns of a withdrawal through the outbox, so for
  that moment the link is given and the page answers too. A trainer who has just published is linked a
  moment later.
- **A question that fails delays the notice.** The delivery fails and the outbox tries again, rather
  than sending a notice that wrongly has no link. Each attempt asks again. A notice sent twice
  (NOT-07) may carry the link in one copy and not in the other.
- **A refused participant may have nobody to write to.** ADR 0147 counted on the link so that they
  have "somewhere to turn". While the trainer has no public page they have none, and nothing replaces it.
- **A page of enrollments that holds a refusal costs one more question of the Catalog**, whatever its
  length. The others cost nothing more.
- **`RefusedByTrainerId` no longer says who refused.** It names whom to write to. A client that needs
  the trainer of a refusal has to be given another field.

## Alternatives considered

**Keep the link always, as before.** Simple, and right for most trainers. Rejected: the participant
follows it at the moment they most want an answer, and finds nothing. The owner asked for the link to
go.

**Link to the catalog instead.** The cancellation notice does so for a training off the offer (NOT-18).
Rejected: other trainings are a next step for somebody whose session was canceled, and no answer for
somebody who wants to write to the trainer who refused them. The owner asked for the sentence to go
with the link, not for another one in its place.

**Ask `ITrainingOfferQuery` whether the session's training is on offer.** It exists and both
places could reach it. Rejected: a trainer with another training on offer keeps their page, and would
lose the link.

**A second adapter over the write model.** It would be fresher than the index by the outbox's delay.
Rejected: it would be a second definition of who has a page, which ADR 0062 and ADR 0070 forbid, and a
fresher answer than the page gives is a wrong one for a link to it.

**Let the screen ask for the page before it shows the link.** No port and no change to the API.
Rejected: one call per refusal and per reader, nothing for the email, and a link that appears late.

**A boolean beside `RefusedByTrainerId`.** The field would still say who refused. Rejected: every
client would have to remember to read both, and the one that forgot would show the dead link again.

**Carry the answer in `EnrollmentRefusedIntegrationEvent`.** The consumer would ask nothing. Rejected:
the fact says what happened, and whether a page exists when the notice leaves is not part of it.

## Verification

`RefusalContactRules.ARefusedParticipant_IsLinkedToTheTrainer_OnlyAfterTheCatalogSaidThePageExists`
reads the compiled bodies of the backend and the types of its infrastructure. Every adapter that
answers `ITrainerPublicPageQuery` also serves the page through `ICatalogDetailQuery`. The notice's
consumer and `EnrollmentSessionProjections` both ask the question. That consumer alone composes the
notice, and that projection alone sets `EnrollmentDto.RefusedByTrainerId`. It was made to fail by
taking the question out of the consumer, and by answering the port from a second adapter over the write
model. It proves that the question is asked, not what is done with the answer, which the tests below
hold.

Tests carry the behavior:

- `EmailTest.ARefusal_GivesTheWayToWriteToTheTrainer_OnlyWhileTheyHaveAPublicPage`, run by both hosts,
  for the mail received and the two reads, with a page and then without one.
- `CatalogDetailQueryTests.FindWithPublicPageAsync_NamesExactlyTheTrainersWhosePageAnswers`, which
  compares the answer with the page's own for each trainer.
- `EnrollmentNoticeConsumerTests.ARefusalByATrainerWithoutAPublicPage_IsStillAnnounced_WithoutAWayToWriteToThem`,
  and `EnrollmentNoticeConsumerTests.ARefusal_WhoseTrainersPageCannotBeAskedFor_SendsNothing` for the
  delivery that fails and is tried again.
- `NotificationComposerTests.ARefusalWithoutATrainerToWriteTo_LeavesOutTheLinkAndItsSentence`, in the
  three languages, with a price and without one.
- `RefusingTrainerPageTests` for the single question of a page of enrollments, and for no question when
  nobody was refused.
- `MyEnrollments_NameTheRefusingTrainer_OnlyWhileTheyHaveAPublicPage`, in
  `EnrollmentApplicationServiceTests` and in `EnrollmentHandlerTests`, for the two stacks.
- `EnrollmentsTests.ARefusalWithoutATrainerToWriteTo_KeepsTheNoticeAndTheRefund_AndOffersNoLink` for the
  screen.

What defends ADR 0147 today, in place of its own Verification section:

- `ParticipantHistoryRules.ARefusalKeepsItsMotiveOffTheMemberSurface` holds three things. In both hosts
  the refusal demands the policy of an active trainer and that of a member, which no administrator
  satisfies. `EnrollmentRefusedIntegrationEvent` carries five identifiers and nothing else, so the
  participant's notice has no motive to repeat. The contracts a participant reads hold an exact list of
  properties, and none is a motive or an explanation.
- `ParticipantHistoryRules.ParticipantHistoryExposesOnlyTheAgreedFieldsToTrainers` (ADR 0171) keeps the
  history, where a motive is read, on the trainers' surface and out of an administrator's reach.
- Tests, and no rule, hold what the alert about a negative record says:
  `NotificationComposerTests.NegativeRecordAlert_LeavesTheDetailsInTheLinkedHistory` compares its whole
  text, a number of entries and a link, and
  `EnrollmentNoticeConsumerTests.ANegativeRecordWarnsOnlyTheTrainerInAdditionToTheUsualNotice` holds who
  is sent it.
- ADR 0147 announced a rule that no use case of the administrator's surface reads or writes a refusal.
  None exists in those general terms: the two rules above close the doors that exist, and a new
  administrator's read of a refusal would pass both.
