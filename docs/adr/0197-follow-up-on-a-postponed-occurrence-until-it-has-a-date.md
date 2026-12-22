# 0197 — Follow up on a postponed occurrence until it has a date

- **Status:** Accepted
- **Amends:** [0051](0051-give-the-administrator-authority-not-a-context.md), [0140](0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md), [0186](0186-treat-the-former-slot-of-a-postponed-occurrence-as-no-appointment.md)
- **Date:** 2026-12-22

## Context

An occurrence may be postponed without a new date (ADR 0183). ADR 0186 showed since when it waits
and stopped there: "Nothing reminds, escalates or sets a deadline." A trainer who forgets it holds
the participants' seats for as long as nobody opens the page.

The owner settled OPEN-52: the responsible trainer is reminded fourteen days after the postponement,
and the administration is alerted seven days later. The rule is the same whether one occurrence or
all of them wait. Nothing is canceled automatically.

## Decision

**A postponed occurrence is followed up on until it has a date: its trainer after fourteen days, the
administration seven days later, and each is recorded once per postponement in a ledger the database
keys.**

- **The ledger of ADR 0140, for another question.** `PendingDateFollowUp` is keyed by the occurrence,
  the instant of its postponement and whether the line is the administration's. The line and the
  integration event are written in one save. A second host meets the key and stages nothing.
- **The week counts from the reminder.** A host that was down on the fourteenth day reminds the
  trainer late, and the administration still waits seven days after that.
- **A new wait starts over.** An occurrence dated and then postponed again has another `PostponedAt`,
  and so other lines.
- **Read again at delivery.** Both consumers ask `IPendingDateQuery` whether that postponement still
  holds. A date set, or a cancellation, between the staging and the message leaves nobody to write to.
- **The batch decides, the reminder worker keeps time.** `PendingDates` reads the clock once and holds
  the two delays. `OccurrenceReminderWorker` calls it after its own batches (ADR 0121).
- **The boundary says who the administration is.** `IAdministrationAccountQuery` is a neutral port of
  the shared application layer, answered in `TrainingHub.Shared.Api` by the accounts that hold the
  role. This amends ADR 0051, under which the administration acted and was never written to. No inner
  layer names the role.

## Consequences

- NOT-38 is implemented and OPEN-52 is settled.
- Every administrator receives the alert, each in the language of their account, and the first to act
  is not known to the others until they open the page.
- A delivery that fails halfway through the administrators is retried from the first, so one of them
  may read the same alert twice (ADR 0033).
- After the alert nothing more is sent. The wait stays first on the administration's page.
- The occurrences already waiting for more than fourteen days when this ships are reminded at the
  first poll.
- The two delays are constants of the batch, not configuration: they are the owner's rule, and a host
  that changed them would change the promise.

## Alternatives considered

**Leave the wait to the page that lists it**, as the code did. No message to maintain. Rejected: it
reaches only somebody who already looks.

**Cancel the occurrence at the deadline.** The participants would be released. Rejected by the owner:
whether a class is given is the trainer's or the administration's decision.

**Mark the reminder on the occurrence.** No table is added. Rejected for the reason of ADR 0140: what
was sent is no rule of the session, and every stamp would raise the version a trainer is editing.

**Name the administration's address in configuration.** One mailbox, no query. Rejected: it knows no
language, and nothing keeps it in step with who holds the role.

## Verification

`PersistenceRules.ThePendingDateLedger_IsKeyedByOccurrencePostponementAndReader` reads the key off the
model the migrations are generated from. It was made to fail by leaving the reader out of the key.

`PendingDatesTests` holds both deadlines to the tick, the outage, the two hosts, the second
postponement and the message that finds nobody left to ask.
