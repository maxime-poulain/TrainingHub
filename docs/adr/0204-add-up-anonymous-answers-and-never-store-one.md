# 0204 — Add up anonymous answers and never store one

- **Status:** Superseded by [0220](0220-keep-the-author-of-every-answer-and-never-show-them.md): an answer that will be published has to be changed, moderated and erased, so each one is now stored with its author
- **Amends:** [0180](0180-thank-participants-when-a-session-completes.md)
- **Date:** 2026-12-22

## Context

Issue #364 asks participants what they think of a session once it is completed: a rating from 1 to 5
for the content, the trainer, the organization and the recommendation. Each eligible enrollment answers
once, and nobody may learn who gave which answer.

The two requirements pull against each other. Holding an enrollment to one answer means remembering that it
answered. A second table of anonymous rows looks like a separation and is not one. The row is inserted in the
same transaction as the receipt, so an instant, a sequential key, a row version or the physical order
of the rows pairs them again. Even under a random key, four ratings are a fingerprint in a group of ten.

ADR 0180 also decided that the thank-you is composed without reading attendance sheets. The invitation
has to travel with it and concerns only those who attended.

## Decision

**The survey stores a receipt per enrollment and one tally, and never an answer.**

- **`FeedbackSurvey` owns both facts**, as an aggregate of Scheduling, one per completed session.
  `AnswerReceipts` is the list of enrollments that answered. `FeedbackTally` holds the number of answers and the
  total of each theme. A `FeedbackAnswer` is a parameter that ends in the tally.
- **The root's version settles two answers sent at once.** The second save is refused with 409. The same
  enrollment then finds its receipt. Another participant sends theirs again.
- **Nothing tells when an answer arrived.** Receipts are sorted by identifier and carry no instant. No event is
  raised, no fact reaches the outbox and no use case logs. The row's `ModifiedOn` is the time of the last
  answer alone.
- **The survey opens in the save that completes the session**, from `AttendanceSettlement`, and closes
  fourteen days later. The closing instant is stored, because readers show it.
- **Averages are read after the closing and from five answers.** `FeedbackAverages.Create` refuses both cases,
  and no reader is told how many answers there are. An earlier reading would give away an answer by the
  difference between two readings.
- **The consumer of the completion fact asks Scheduling whom to invite.** The fact still carries the
  session identifier alone and the thanks still claim nothing about attendance. Only the invitation added below
  them depends on it.

## Consequences

- **An answer cannot be corrected, withdrawn or erased.** Nobody can find it, its author included. The screen
  says so before the button.
- **Somebody with access to the database can still learn some things.** They can read who answered. Comparing
  the row before and after an answer, in two backups, in the transaction log or by reading it twice, gives that
  answer. While a survey has one receipt, its tally is that person's answer. When every rating is the same, the
  totals give everybody's. The five-answer threshold protects the product's readers, not the database.
- **The host's access log and traces keep the request**, which names the enrollment and the time and never the
  ratings. In Development, EF Core's sensitive data logging writes the totals it saves.
- **An average of five answers remains an average.** A participant who knows the other four can work out the
  fifth.
- **Two participants who answer in the same instant may collide**, and one of them sends again. That is the price
  of one row, which a session of a few dozen people pays rarely.
- **A tally is not a grade.** ADR 0170 forbids keeping an average of a participant's grades past their
  expiry. This one concerns a session and names nobody.
- **Sessions completed before this record have no survey.** Asking about a class given months ago would
  measure memory, and their thank-you has left.

## Alternatives considered

**One row per answer beside a table of receipts.** It is the usual shape, and it would allow a distribution or
a median later. Rejected: the shared transaction, the insertion order and the ratings themselves match
the two tables, for whoever reads them.

**The answer on the `Enrollment`.** One owner, one row and one version, with no collision between participants.
Rejected: it writes the author beside the answer.

**A single-use token sent by email in place of a receipt.** The database would not know who answered. Rejected:
the token has to be stored to be refused the second time, the outbox and the mail relay know whose it was, and
a member could not answer from My enrollments.

**Open the survey from a domain event handler.** It is how a cancellation opens its sheets. Rejected: the
completion event would have to carry the instant, and the settlement already holds the session and the time.

## Verification

`FeedbackRules.TheSurveysTable_KeepsTotalsAndReceiptsAlone` reads the EF Core model and failed when a
`LastAnsweredAt` property was added to `FeedbackSurvey`. `FeedbackRules.NoType_HoldsAnAnswer` failed when the
survey kept its last `FeedbackAnswer` in a field. `FeedbackRules.NoEvent_TellsThatSomebodyAnswered` failed on a
`FeedbackGivenIntegrationEvent`. `FeedbackSurveyPersistenceTests.TwoAnswersOfOneEnrollmentAtOnce_CountOnce` runs the
race against SQL Server.
