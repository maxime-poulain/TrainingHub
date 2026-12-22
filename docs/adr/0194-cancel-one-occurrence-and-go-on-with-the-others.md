# 0194 — Cancel one occurrence and go on with the others

- **Status:** Accepted
- **Amends:** [0117](0117-change-a-session-and-its-trainers-calendar-through-one-domain-service.md), [0140](0140-remind-each-participant-a-day-before-each-occurrence-from-a-ledger.md), [0142](0142-let-a-participant-change-seat-for-one-occurrence.md), [0182](0182-prorate-refunds-by-undelivered-teaching-time.md)
- **Date:** 2026-12-22

## Context

A session could only be canceled whole. ADR 0140 and ADR 0142 say so in as many words: an
occurrence cannot be canceled alone, and there is no canceled occurrence. A trainer who gives up one
class of five therefore had three wrong choices: cancel the four others, postpone the class without
a date nobody intends to set, or leave it planned and declare it not given once its hour has passed.

[Issue #320](https://github.com/maxime-poulain/TrainingHub/issues/320) asked who may cancel one
occurrence, until when, and what is owed for it. The owner decided: the responsible trainer or the
administration, with a reason, while another occurrence was given or is still to come. Otherwise the
whole session is canceled. The lost share is owed pro rata at the end.

## Decision

**One occurrence can be canceled while another was given or is still to come; it leaves the
session's occurrences and is owed to whoever enrolled before.**

- **It leaves the collection, and a record of it stays.** `TrainingSession.CancelOccurrence` moves it
  from `Occurrences` to `CanceledOccurrences`, a list of `CanceledOccurrence` values that keep the
  slot, the cause, the confidential note, the author, the instant and the moves before it. What
  counts seats, plans, reminds, opens a sheet or settles an occurrence reads `Occurrences` and needs
  no exception. This amends ADR 0142.
- **Before it begins, on the slot the organizer was shown.** An occurrence that has begun, one
  interrupted and then moved included, was taught in part and keeps its evidence. A postponed
  occurrence may be canceled at any time, because its former slot is no appointment (ADR 0186).
  `OccurrenceCancellationChange` refuses a start that is not the present one, and a repeat, with a
  conflict.
- **Never the last one.** An occurrence recorded as not given teaches nobody, so it does not count as
  another. A session with nothing else to teach is canceled whole and its enrollments end with it
  (ADR 0135).
- **One save for the session and the calendar.** `TrainingSessionPlanningDomainService.CancelOccurrence`
  releases the hours of whoever was to teach it, the substitute included, and ends a pending
  invitation. This amends ADR 0117.
- **The share is owed at the end.** `LostTeaching` adds the canceled hours to what the price covers,
  for each participant who enrolled before the cancellation, and to what was not delivered. It amends
  ADR 0182, which divided by the occurrences the session still had. Nobody is paid in the application.
- **A canceled occurrence owes no reminder.** The ledger of ADR 0140 finds it no more, and the
  consumer that reads it again at delivery writes nothing. Participants and trainers are told once,
  by e-mail and, for the participants, by text message as for a canceled session.

## Consequences

- CAN-07, CAN-08, CAN-09, FIN-25 and NOT-36 are implemented, and ENR-28 changes with them.
- `TrainingSession.CanceledOccurrences` is stored as a document beside the session, written from its
  own stored shape (ADR 0115). Existing sessions have none.
- Another participant may enroll after the cancellation. They were promised one occurrence fewer at
  the same price, and nothing is owed to them for it.
- A participant reads the canceled occurrence and its cause apart from the others. The note is read
  by the organizers alone.
- The cancellation is final. A trainer who changes their mind has no way to put the occurrence back.

## Alternatives considered

**Keep the occurrence in the collection with a canceled status.** One list tells the whole story.
Rejected: every reader of `Occurrences`, in the domain, the projections and SQL, would need the same
filter, and one that forgot it would keep a seat, a reminder or a sheet alive.

**Keep canceling the session whole**, as the code did. No partial state exists. Rejected: it takes
away classes the trainer is willing to give.

**Let the last occurrence be canceled and end the session with it.** One action covers both.
Rejected by the owner: ending every enrollment deserves the confirmation that says so.

**Refund the share at once.** The participant waits less. Rejected: a later cancellation or a class
not given would change the same amount again, and FIN-12 establishes it once.

## Verification

`OccurrenceDecisionRules.ACanceledOccurrence_LeavesTheSchedule_IsStillOwed_AndIsNeverTheLast` cancels
one of two occurrences, asks what each participant lost and tries the last one. It was made to fail by
leaving the canceled occurrence in `TrainingSession.Occurrences`.

`OccurrenceCancellationTests` holds the domain's sequences, `DeclinedOccurrenceReadTests` the amounts
read from the database, and `AttendanceTest` the whole path over HTTP on both hosts.
