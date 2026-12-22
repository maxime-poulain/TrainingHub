# 0185 — Keep on each enrollment the title its training carried when the seat was taken

- **Status:** Accepted — amended by [0187](0187-tell-a-participant-that-their-training-is-withheld-never-why.md): a participant now reads that the administration withholds their training, in a notice and in a word on the page this record left silent; amended by [0203](0203-ask-a-member-to-confirm-the-prerequisites-before-they-take-a-seat.md): an enrollment also keeps the prerequisites its participant confirmed
- **Amends:** [0128](0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)
- **Date:** 2026-12-21

## Context

ADR 0128 gave a member's enrollment the session it is for and its training's title. The title is
read from the Catalog whenever the list is read, through `ITrainingTitleQuery`, and "nothing is
copied onto the enrollment, so a session moved or canceled since, or a training renamed, is read as
it is now". The same record rejected the copy: "a copy ages, and a renamed training would be read
under its old title on every list."

That leaves a participant's history to whatever becomes of the training (OPEN-10). A member enrolls
in "Practical DDD". Its trainer renames it "Advanced DDD", withdraws it from the catalog and deletes
it. "My enrollments" first names a training the member never chose. Once the Catalog's row is gone
it falls back on one neutral label for every such enrollment, so two seats held on the same days
cannot be told apart. The page also made every title a link to `/catalog/{trainingId}`, which the
catalog answers "not found" for as soon as the training is off the offer.

Nothing can state the title afterward. The Catalog removes a training's row when its owner deletes
it or when their account is erased, a session with seats taken outlives its training (ADR 0118),
and Scheduling names a training by its identifier alone.

An enrollment already keeps one value as it was when the seat was taken: `AgreedPrice`, "frozen at
the session's price of the moment" (ADR 0127).

The project owner settled OPEN-10: the title alone is kept, the present title is shown beside it
when it differs, and a deleted training reads struck through with the word "Canceled" beside it.

## Decision

**An enrollment keeps the title its training carried when the seat was taken, and its participant
reads it beside the title the Catalog states now.**

- **The title is a value of the enrollment, set once.** `AgreedTitle` is a value object of the
  `Enrollment` aggregate: 1 to 100 characters, trimmed, compared without regard to capitals, refused
  with `Enrollment.InvalidAgreedTitle`. `Enrollment.Start` receives it beside the agreed price and
  nothing sets it again. A rename, a transfer, a withdrawal from the catalog or a deletion of the
  training leaves it, and so does whatever ends the enrollment. The title alone is kept: the
  description, the prerequisites and the acquired skills stay the Catalog's.
- **The Catalog is asked once, when the seat is taken.** `AgreedTitleFactory.FromTheTrainingAsync`
  asks `ITrainingTitleQuery` and judges the answer by Scheduling's own rule.
  `EnrollmentChange.EnrollAsync`, the step both stacks enroll through, calls it once the session is
  found and the seat is named, and hands the title to `EnrollmentDomainService.EnrollAsync`. The
  answer is read before the seat is taken, as the present instant is: a rename committed between the
  read and the save leaves the enrollment the title its participant was shown.
- **No title to keep is no refusal.** An enrollment taken before this record, a training the Catalog
  states no title for and a title `AgreedTitle` would refuse keep none. The seat is taken all the
  same.
- **It is stored as one nullable column.** `Enrollment.AgreedTitle`, `nvarchar(100)`, is converted
  and read back through `AgreedTitle.Create` (ADR 0032, ADR 0060). The migration adds the column and
  fills nothing: the title an older enrollment was taken under is not known, and the present one
  would state as agreed what nobody knows the participant read.
- **Only its participant reads it.** `EnrollmentDto.AgreedTitle` and
  `EnrollmentHttpResponse.AgreedTitle` carry it on a member's two reads of their own enrollments.
  The trainer's roster, the participant history, the administration's lists, the notices and the
  integration events read the Catalog's present title or none, as before.
- **A member's read also says whether the training is on offer.**
  `EnrollmentSessionDto.TrainingIsOnOffer` is answered for a whole page by
  `ITrainingOfferQuery.FindOnOfferAsync`, the question of ADR 0119 asked about several trainings at
  once. The Catalog's `TrainingOfferQuery` answers both forms from one definition.
- **"My enrollments" shows the kept title first**, in English, French and Russian (ADR 0089):
  - the title links to the catalog only while the training is on offer;
  - a present title that differs by more than its capitals is said under it, as "Now called …";
  - a training the Catalog no longer holds reads struck through, with "Canceled" beside it;
  - an enrollment that kept no title reads the present one, or the neutral label when the training
    is gone.
- **This amends ADR 0128.** One thing is now copied onto the enrollment, and the copy that record
  rejected is read beside the live title instead of in its place.

## Consequences

- **A participant's history outlives its training.** Two enrollments in deleted trainings on the
  same days are told apart by the titles they were taken under.
- **The copy ages, on purpose.** It is the wording the participant chose from. The staleness
  ADR 0128 refused is answered by showing the present title beside it.
- **A member's read asks the Catalog a second question per page**: which of the trainings it names
  are on offer, after what they are called. Each is one round trip whatever the page's length.
- **Two contexts bound a title.** The Catalog's `TrainingTitle` allows 5 to 100 characters and
  `AgreedTitle` 1 to 100. A Catalog bound raised past 100 would leave longer titles unkept without a
  refusal to show for it. `EnrollmentTest.AnEnrollment_KeepsTheTitleItWasTakenUnder_WhateverBecomesOfTheTraining`
  enrolls under a title of 100 characters on both hosts.
- **The title outlives its trainer.** A training removed with its trainer's account leaves its title
  on the enrollments taken in it. It follows the enrollment's retention: hidden from the participant
  with the enrollment after 24 months, and kept with the agreed price when the participant is
  unlinked (ADR 0184).
- **"Canceled" is said of the training, not of the seat.** A session with seats taken outlives its
  training, so an enrollment may read confirmed under a struck-through title. The project owner
  chose the word.
- **Deferred: what a participant is told when the administration withholds their training**
  (OPEN-51). The page reads it as a training its trainer withdrew: its title, without a link and
  without a reason. A decision to notify participants would add a notice and a word on this page.

## Alternatives considered

**Keep reading the title from the Catalog alone, as ADR 0128 decided.** One source, never stale.
Rejected: the source is deleted with the training, and a rename rewrites what a participant
remembers choosing.

**Keep a deleted training's title in the Catalog.** The port could then answer forever. Rejected:
a deletion would stop deleting, an erased trainer's wording would stay in the context that promises
to remove it, and a rename would still rewrite the history.

**Copy the title onto the session.** One copy for every seat. Rejected: a session lives through
renames, so two participants enrolled before and after one would read the same title, and one of
them a title they never saw.

**Keep the whole offer: description, prerequisites and acquired skills.** It would answer what the
participant was promised. Rejected by the project owner: recognizing an enrollment takes its title,
and the rest of the offer is not Scheduling's to archive.

**Show the kept title on every read: the roster, the participant history and the notices.**
Rejected: those readers act on the training as it is now, and a notice about a session to come
names what the catalog names.

**Refuse the enrollment when no title can be kept.** The value would never be absent. Rejected: the
member asked for a seat in a session that is offered, and an unreadable title is no reason to turn
them away.

**Fill the column of existing enrollments with the present title.** No enrollment would lack one.
Rejected: it would record as agreed a title the participant may never have read.

**Link every title to the catalog, as before.** Rejected: the catalog answers "not found" for a
training off the offer, and `TrainingIsOnOffer` is the fact that decides whether the page exists.

## Verification

`AgreedTitleRules.TheTitleAnEnrollmentKeeps_IsTakenOnce_WhenTheSeatIs` reads the compiled bodies and
the public properties of the backend. `AgreedTitleFactory` alone makes an `AgreedTitle`.
`EnrollmentChange.EnrollAsync` alone calls it, and every enrolling use case of both stacks goes
through that step. `Enrollment.Start` alone sets the value. No type but `Enrollment`,
`EnrollmentDto` and `EnrollmentHttpResponse` carries a property of that name. It was made to fail by
adding a `Retitle` behavior that sets `Enrollment.AgreedTitle` again, and by adding an `AgreedTitle`
property to the roster's `SessionParticipantHttpResponse`.

`CompiledCalls` named a call made inside an async lambda after its state machine, as `<EnrollAsync`.
It now reads the name after every opening bracket, so the rule names the step as it is written.

Tests carry the behavior:

- `AgreedTitleTests` for the bounds and the equality of the value,
  `EnrollmentDomainServiceTests.EnrollAsync_KeepsTheTitleTheTrainingCarries_AndWithdrawingLeavesIt`,
  and `EnrollmentUnlinkingTests.UnlinkExpiredParticipant_WhenTheGraceEnds_UnlinksAndKeepsWhatTotalsRead`
  for the title kept when the participant is unlinked.
- `EnrollmentRepositoryTests.TheTitleAnEnrollmentKeeps_ComesBackAsItWasStated_AndOutlivesAWithdrawal`
  and `EnrollmentRepositoryTests.AStoredTitleTheDomainRefuses_FailsTheRead_NamingTheColumn` for the
  column.
- `MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingIsRenamed` and
  `MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingLeavesTheCatalog`, in
  `EnrollmentApplicationServiceTests` and in `EnrollmentHandlerTests`, for the two stacks.
- `TrainingOfferQueryTests.OfSeveralTrainings_OnlyThoseOnOfferAreNamed` for the question asked about
  a page.
- `EnrollmentsTests` for the page: a rename, capitals alone, a deleted training and the enrollment's
  own status beside it, a training off the offer and an enrollment that kept no title.
- `EnrollmentTest.AnEnrollment_KeepsTheTitleItWasTakenUnder_WhateverBecomesOfTheTraining`, and
  `EnrollmentTest.TheWaitingList_ReservesTheReleasedSeatForItsRecipient` for a seat taken from an
  offer, both run by both hosts.
