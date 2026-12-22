# 0203 — Ask a member to confirm the prerequisites before they take a seat

- **Status:** Accepted
- **Amends:** [0185](0185-keep-on-each-enrollment-the-title-its-training-carried-when-the-seat-was-taken.md)
- **Date:** 2026-12-22

## Context

A training states what a participant needs beforehand (`TrainingPrerequisites`, TRG-05). The catalog
shows the text on the training's page, and nothing asks a member whether they read it. Somebody who
arrives without the level finds out on the first day, and nobody can say what they had been told
(#363).

The Catalog owns the text and its trainer changes it at will. Scheduling owns the enrollment and
never reads the Catalog's model or its tables (ADR 0116). A member takes a seat in four ways: they
enroll, accept a seat offer from the waiting list, accept a late invitation, or transfer. All four
end in `EnrollmentDomainService.EnrollAsync`. Joining the waiting list takes no seat, and no seat is
ever given without the member's own acceptance.

ADR 0185 kept the title of a training on the enrollment, and the title alone. The project owner now
wants a declaration of the participant's own: nobody verifies it, it proves no competence, and it
never by itself refuses anybody for their level.

## Decision

**A member confirms the prerequisites their training states before they take a seat, and their
enrollment keeps the text they confirmed.**

- **The enrollment keeps the text and the instant.** `PrerequisitesDeclaration` is a value object of
  the `Enrollment` aggregate. `Enrollment.Start` receives it, and nothing rewrites it. A later change
  to the prerequisites leaves it and asks nobody to confirm again.
- **Every way to a seat asks, in one place.** `EnrollmentDomainService.EnrollAsync` calls
  `StatedPrerequisites.Confirm` before it takes any seat. A member who confirmed nothing is refused
  with `Enrollment.PrerequisitesNotConfirmed`. Joining the waiting list asks nothing,
  and neither does what keeps the seat already held, such as a break and the return from it
  (ADR 0199). A transfer during a break takes a new seat and asks.
- **Nobody is asked for a seat they cannot have.** The session's own refusals come first, then
  another class at the same time. The declaration follows, and the warning about a short trip comes
  last, because the member may accept it. `TrainingSession.ReserveSeat` and `TakeOfferedSeat` run
  the check once their own rules have passed and before they change anything.
- **The member confirms the text they saw.** They read it with its `PrerequisitesReference`, a digest
  of that exact text, and send the reference back. When the text changed since, the request is
  refused with `Enrollment.PrerequisitesChanged`, a `409`, and the screen shows the new text.
- **A training that states none asks nothing.** Nothing is recorded then, even when a reference is
  sent: a member declares only what they were asked.
- **Scheduling asks through a port.** `ITrainingPrerequisitesQuery` answers the text or nothing, and
  the Catalog's infrastructure is the only one that implements it. `StatedPrerequisitesFactory`
  judges the answer by Scheduling's own rule, for the member who reads it and for the seat they then
  ask for.
- **Its participant alone reads it**, on their own enrollment. The trainer's roster, the notices and
  the integration events do not carry it.
- **It leaves with the participant.** `Enrollment.UnlinkExpiredParticipant` clears it (ADR 0184),
  because it is a statement about a person and no total needs it.
- **It is stored as two nullable columns** of `Enrollment`, `ConfirmedPrerequisites` and
  `PrerequisitesConfirmedAt`. The migration fills nothing: an earlier participant declared nothing.
- **This amends ADR 0185.** The title is no longer the only text of a training an enrollment keeps.
  The description and the acquired skills stay the Catalog's.

## Consequences

- **An API client has one more step.** Every enrollment in a training with prerequisites needs
  `prerequisitesReference`, read from `GET /Enrollment/prerequisites/{trainingSessionId}`. The field
  is optional in the contract, so an older client is refused with a code that says what is missing
  and not with a schema error.
- **Almost everybody is asked today.** The Catalog requires the text (TRG-05), so a trainer who asks
  for nothing writes so, and the member confirms that sentence.
- **The text stays in the language its trainer wrote.** Only the words around it are translated.
- **A change committed between the read and the save goes unnoticed.** The enrollment then keeps the
  text its member saw, which is what they declared.
- **Two contexts bound the text**, at 500 characters each. A Catalog bound raised alone would make
  Scheduling skip the longer texts in silence, so a rule compares the two.

## Alternatives considered

**Leave the text on the training's page, as before.** Nothing to build. Rejected: the member is never
asked, and nothing says what they were told.

**Send a boolean.** `prerequisitesConfirmed: true` is simpler to call. Rejected: it cannot say which
text was read, so a change between the display and the click would be recorded as confirmed.

**Send the text back.** The server would need no digest. Rejected: the caller would then supply what
the record says, and 500 characters would travel in a query string when an offer is accepted.

**Keep a version number of the prerequisites in the Catalog.** The record would be a number.
Rejected: the Catalog keeps no history of its texts, so the number would lead to nothing once the
text changed.

**Copy the text onto the session at publication.** One text per session, with no question to the
Catalog. Rejected: a member would confirm a text the catalog no longer shows, and a trainer who
clarifies the prerequisites would reach nobody who enrolls afterward.

**Put the text on every session offer.** It would save one request. Rejected: an offer, a waiting
entry and a late invitation would each carry it, and a list of sessions would repeat one text.

**Decide in the application layer.** Each use case could compare before it calls the domain.
Rejected: a new way to a seat could forget it, and the refusal belongs with the others an enrollment
gives.

**Let the trainer read the declaration.** They could prepare for the group. Rejected for now: it is a
statement a person makes about themselves, and the owner asked for no reader (OPEN-65).

## Verification

`PrerequisitesDeclarationRules` reads the compiled backend:

- `OnlyTheMembersConfirmation_MakesADeclaration` holds the one path that makes a declaration and the
  two behaviors that write it. It was made to fail by a second behavior of `Enrollment` that built
  one from a text and stored it.
- `EveryUseCaseThatTakesASeat_AsksForThePrerequisites` holds both stacks to the step that asks.
  It was made to fail by `EnrollmentChange` passing no prerequisites.
- `OnlyTheParticipantsOwnRead_CarriesTheDeclaration` names the types that may carry it. It was
  made to fail by a `ConfirmedPrerequisites` on the trainer's roster response.
- `TheTwoContexts_AgreeOnTheLongestPrerequisites` compares the two bounds. It was made to fail
  by a Catalog bound of 600 characters.

`PrerequisitesDeclarationTests` runs the four ways to a seat through the domain, and the order of
the refusals. `PrerequisitesTests` and `PrerequisitesHandlerTests` run the step through the two
stacks against a database, breaks included, and
`EnrollmentTest.ThePrerequisites_AreDeclaredBeforeASeatIsTaken_AndKeptAsTheyWereRead` over HTTP on
both hosts.
