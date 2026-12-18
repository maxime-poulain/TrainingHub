# 0153 — Open the catalog's doors only to what the catalog shows

- **Status:** Accepted
- **Amends:** [0082](0082-let-a-visitor-reach-a-trainer-without-learning-their-address.md)
- **Date:** 2026-12-18

## Context

Two doors let somebody who is not a trainer's owner reach something of theirs, and the functional
rules recorded four questions about them.

- **OPEN-38.** `POST /Catalog/trainers/{trainerId}/contact` checks the visitor's reply address for
  length alone. The contract defers its shape to *"the domain's judgment"* (ADR 0043), and no domain
  type was asked: a malformed address became the `Reply-To` of an email the trainer answers.
- **OPEN-40.** The message may name a training, which the notice's subject repeats. Nothing checked
  that the training was one the trainer offers: any offered training's title could be put into an
  email to anybody.
- **OPEN-41.** `Email`, the domain's address, had no bound, and the column that stores one is 320
  characters wide. A longer valid address passed the domain and failed the save.
- **OPEN-42.** `GET /Trainer/{id}/photo` served any trainer's current portrait to any signed-in
  trainer, withdrawn or suspended ones included, while the catalog serves a portrait only for what
  it offers (ADR 0063).

## Decision

**A visitor writes only to a trainer the catalog offers, about a training that trainer offers, from
an address the domain accepts, and the trainer surface serves a trainer their own portrait alone.**

- **`TrainerContact.AdmitAsync`, in `Shared.Catalog.Application`, admits a message for both
  stacks.** It asks, in order: is the trainer on offer (`ErrorCodes.NotFound`, as before), is the
  reply address one `Email.Create` accepts (`Trainer.InvalidEmail`, 400), and is the training it
  names, if any, one that trainer offers (`ErrorCodes.NotFound`). A training of another trainer is
  answered as one that does not exist, because to the visitor's question it does not.
- **`Email` refuses an address longer than 320 characters**, `Email.MaximumLength`, the longest an
  address can be and the width of its column.
- **`GET /Trainer/{id}/photo` answers a trainer's own portrait, and `404` for anybody else's.** The
  address keeps its shape, so the profile and the standing banner that read it are unchanged; a
  portrait somebody else may see is served by the catalog's own route.

## Consequences

- **The `Reply-To` a trainer answers is an address**, and the subject of a notice names a training
  of theirs.
- **The domain's address rule is the visitor's too**, under the code it already had. A visitor
  reads `Trainer.InvalidEmail` for their own address; the code names the rule, not whose address it
  is.
- **No portrait leaves through the trainer surface but the caller's own.** A colleague's portrait
  is read where a visitor reads it, through the catalog, and only while something of theirs is on
  offer.

## Alternatives considered

**`[EmailAddress]` on the contract.** One attribute, answered at the door. Rejected: ADR 0043 keeps
the shape of a value the domain's, and the attribute and the domain's validator disagree in both
directions.

**Answer a training of another trainer with `400`.** It tells the visitor the identifier is wrong
for this trainer. Rejected: it also tells them the identifier names a training somebody offers,
which a `404` does not, and the catalog answers every other question about what it will not show
with `404`.

**A `GET /Trainer/me/photo` route in place of the identifier.** The address would say whose
portrait it is. Rejected for now: it changes the API surface and the generated client for the same
answer, and the identifier route already names the caller in every request the front end sends.

## Verification

`EveryMessageToATrainer_IsAdmittedByTheCatalogsOneRule` reads every production file that builds a
`TrainerContactedIntegrationEvent` and fails when it does not ask `TrainerContact.AdmitAsync`. It
was made to fail by building the fact in the layered stack's `ContactAsync` without the admission.
`EmailTests.Create_LongerThanAnyMailbox_IsRefused`, both stacks' contact tests, and the TestKit's
`ContactTrainerTest.AMessage_FromAnAddressNoMailboxHas_OrAboutAColleaguesTraining_IsRefused` and
`PhotoTest.AColleaguesPortrait_IsNotServedOnTheTrainerSurface` prove the rest against both hosts.
