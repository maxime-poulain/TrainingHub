# 0221 — Remind of a survey once, the day before it closes

- **Status:** Accepted
- **Amends:** [0140](0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md)
- **Date:** 2026-12-26

## Context

A feedback survey stays open for fourteen days (ADR 0220). The thank-you that invites the participants is the
only message about it. Whoever puts it aside hears nothing more, and may miss the closing.

The owner asked for one email the day before the survey closes, only to those who have not answered
([#471](https://github.com/maxime-poulain/TrainingHub/issues/471)). ADR 0140 already reminds of an occurrence,
from a ledger with one line per participant. The same ledger here would write down who had not answered, and so
who had. ADR 0220 keeps that fact inside the answer.

## Decision

**A survey is reminded of once, twenty-four hours before it closes, to whoever is invited and has not answered,
from a ledger that names the survey and nobody.**

- **One line per survey.** `FeedbackReminder` is keyed by the survey alone. `FeedbackReminders` records the line
  and stages every reminder of that survey in one save. A second host meets the key and stages nothing.
- **A survey is settled whole.** One that everybody answered is recorded too. An answer deleted after the
  reminders left, or a mark corrected to present after that, brings no email.
- **One fact per participant.** `FeedbackReminderDueIntegrationEvent` carries the enrollment and the training, so
  a delivery that fails is retried for that participant alone (ADR 0034). The fact names an enrollment that has
  not answered, and never one that has.
- **Read again at delivery.** The consumer asks `IFeedbackInvitationQuery` whether that enrollment is still
  invited and has not answered. An answer, a mark corrected to absent, an erased account or the closing since the
  staging leaves nobody to write to.
- **Late, never after the closing.** A host that was down stages the reminder when it is back, while the survey is
  open.
- **The worker of ADR 0140 keeps time.** `OccurrenceReminderWorker` calls the batch after its own. The twenty-four
  hours are a constant of the batch, because they are the owner's rule and not a setting.

## Consequences

- NOT-56 is implemented. A participant receives two messages about a survey at most: the thank-you and this one.
- Whoever deletes their answer before the reminders leave is reminded like anybody else, because nothing says that
  they had answered.
- Until the outbox sweeps it, fourteen days after its delivery, a fact says that an enrollment had not answered a
  day before the closing. Whoever can read the database can already read who wrote an answer (ADR 0220).
- The surveys already open when this ships are reminded of like the others. One that closes within the day is
  reminded of at the first poll.
- The ledger grows by one line of two columns per completed session, and is never swept.

## Alternatives considered

**One line per participant, as for an occurrence.** Whoever deletes their answer in the last hours could still be
reminded. Rejected: the ledger would hold, for good, who had not answered a day before the closing. Whoever was
absent would also be judged again at every poll.

**One fact per survey, sent to everybody by the consumer**, as the thank-you is. It stages one row. Rejected: the
outbox settles a delivery per consumer, so a failure on the eighth participant would write to the first seven
again.

**A date on the survey that says when its reminders left.** No table is added. Rejected for the reason of ADR 0140:
what was sent is no rule of the survey.

**Leave the thank-you alone**, as the code did. No message to maintain. Rejected by the owner, who wants more
answers.

## Verification

`PersistenceRules.TheFeedbackReminderLedger_IsKeyedByTheSurveyAndNamesNobody` reads the key and the columns off the
model the migrations are generated from. With `RecordedOn` added to the
key, it failed on "a second line for the same survey is what the database must refuse", and passed once restored.

`FeedbackRules.NoEvent_TellsThatSomebodyAnswered` lets this one fact through by its type. With a compiling
`FeedbackAnswerGivenIntegrationEvent` added beside it, the rule failed and named that type, and passed once it was
removed.

`FeedbackRemindersTests` holds the instant to the tick, the outage, the two hosts, the deleted answer and the
message that finds nobody left to ask. `FeedbackReminderPersistenceTests` runs the lost race on SQL Server.
