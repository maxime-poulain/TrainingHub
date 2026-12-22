# 0202 — Keep a participant's practical needs on their enrollment alone

- **Status:** Accepted
- **Date:** 2026-12-22

## Context

A participant who needs a step-free entrance or captions had no way to say so on the platform. They
wrote to the trainer, and the need stayed in a mailbox long after the session.
[Issue #362](https://github.com/maxime-poulain/TrainingHub/issues/362) asked for a request made in
the product.

None of these needs is a diagnosis, and any of them can suggest one. The danger is less the screen
that asks than everything a value reaches once it is stored: an event, an email, a log line, a
trainer's history, a backup.

The owner decided the list, the readers and the lifetime: five practical needs and no free text,
explicit consent, read by the trainer and the administration, deleted from storage as soon as it no
longer serves.

## Decision

**A participant's practical needs live on their enrollment alone, and leave it through one read made
for whoever must act on them.**

- **A closed list and a recorded consent.** `AccommodationRequest` holds at least one
  `AccommodationNeed` out of five and the `AccommodationConsent` that covers them, with its instant.
  No request exists without a consent. A refusal never repeats what was sent, and an unknown member
  in the request body is refused, so a sentence has no way in.
- **One nullable column.** The request is one value of the `Enrollment`, stored as a JSON document on
  its row. Changing it replaces it whole, under a new consent. Deleting it empties the column.
- **The end of the enrollment deletes it.** Every transition out of `Confirmed` goes through one
  private method of the aggregate, which clears the request. No use case can forget it.
- **The end of the session deletes it too.** A cancellation already ends the enrollments (ADR 0135).
  A completion leaves them confirmed, so a domain event handler deletes their requests in the
  transaction that completes the session. The consumer of an erased account deletes the requests of
  every confirmed enrollment, started sessions included.
- **One read for the organizers.** The responsible trainer reads every class, a replacement trainer
  the classes they teach, the administration all of them, and only while the class is not over.
  Anybody else gets a 404. The roster, the attendance sheet and the member's history say nothing.
- **A class the participant is not expected at shows nothing.** A break keeps the seat and the
  enrollment ([ADR 0199](0199-keep-the-seat-of-a-participant-on-break.md)), so the request stays.
  For the classes missed nobody has anything to arrange, and the read leaves them out until the
  participant returns early. A request cannot be made for them alone.
- **A notice may say that a request needs attention, and never which need nor whose.** A new place
  can undo what was arranged (SES-29). The trainers' existing email about the move then says that
  requests have to be checked, and the screens count them. Both are derived at the read from the
  request's instant and the history of moves. Nothing more is stored, and no event is raised.

## Consequences

- ENR-85 to ENR-89, NOT-45 and NOT-46 are implemented.
- No trace of a deleted request remains in the live database, not even that there was one. Nobody
  can later prove what was asked for.
- A trainer is not told when a request arrives. They find it on their schedule (OPEN-62).
- After a move, a request stays marked until its participant agrees again. Nothing records that a
  trainer has checked it.
- The request does not follow a transfer to another session, which has other organizers, and an
  exclusion corrected later does not bring it back.
- A completed session is one whose every class has an outcome, up to seven days after the last one.
  Nobody but the participant reads the request in between.
- Copies of the database keep what they held until they expire, as for every deletion (OPEN-63).

## Alternatives considered

**Leave it to a message**, as before. Nothing to protect in the product. Rejected: a mailbox has no
closed list, no consent and no deletion.

**A table or an aggregate of its own.** It isolates the data and its permissions. Rejected: it would
need its own deletion on each of the ways an enrollment or a session ends, and one forgotten path
would leave a need behind without its reason.

**Let the participant describe the need.** Five choices will not cover everybody. Rejected by the
owner: a free text invites a diagnosis, and nothing can check that it holds none.

**Mark the request as deleted.** The history stays complete. Rejected by the owner: the point is that
the data is gone.

**Raise an event when a request is made or changed.** The trainer could be told at once. Rejected:
the fact would sit in the outbox and the log for days to announce what the screen shows, and its mere
existence says something about one person.

**Let the trainer mark each request as arranged.** The reminder after a move would stop. Rejected for
now: it is one more fact about somebody's needs to keep and delete, and nobody asked for it.

## Verification

`AccommodationRules.OnlyTheRequestAndItsReaders_CarryANeed` follows the need through the members of
every backend type and holds the exact list of those that may carry one.
`AccommodationRules.NoNotice_IsComposedFromANeed` reads the parameters of the notices. They were made
to fail together by a roster entry that held a request, an enrollment fact that listed needs in plain
text and a notice that took them as a string.

`AccommodationRequestTests` holds every transition that ends an enrollment, `AttendanceSettlementTests`
the completion, `EnrollmentErasureConsumerTests` the erased account, and `AccommodationRequestChangeTests`
the readers in both stacks. `SchedulingPersistenceTests` races a request against the completion and the
erasure on SQL Server.
