# 0140 — Remind each participant a day before each occurrence, from a ledger

- **Status:** Accepted — amended by [0142](0142-let-a-participant-change-seat-for-one-occurrence.md): the reminder of an occurrence states the seat held that day and its way in; amended by [0194](0194-cancel-one-occurrence-and-go-on-with-the-others.md): an occurrence can be canceled alone, and is then owed no reminder; amended by [0197](0197-follow-up-on-a-postponed-occurrence-until-it-has-a-date.md): the reminder worker also follows up on the occurrences without a date, from a ledger of their own; amended by [0199](0199-keep-the-seat-of-a-participant-on-break.md): an occurrence missed on break is owed no reminder, and leaves no row in the ledger; amended by [0200](0200-make-up-a-missed-class-as-a-guest-of-another-session.md): a guest who makes up a class is reminded of it like a participant; amended by [0221](0221-remind-of-a-survey-once-the-day-before-it-closes.md): the reminder worker also reminds of a survey about to close, from a ledger that names nobody
- **Date:** 2026-12-17

## Context

A participant enrolls weeks before a session and hears nothing more until it starts, unless it is
canceled, moved, or its remote room changes (ADR 0132, ADR 0139). The business asked for a reminder:
twenty-four hours before each occurrence of a session, every participant whose enrollment is
confirmed is emailed what they need to attend. A session of three days sends three reminders.

Like the settlement of a closed enrollment (ADR 0121), this is due because time passed, and nobody
is there to notice. Unlike it, it sends email, and an email cannot be taken back: ADR 0121 could
let two hosts race on a row version because settling is idempotent, and said so, "delivering an
email is not". Two hosts run in production, a host restarts, and a relay fails for an hour; none of
that may send a reminder twice or lose it.

The platform already has what delivers reliably: the outbox, with its lease, its backoff, its
poison handling and a delivery settled once per consumer (ADR 0025, ADR 0033, ADR 0034). It has no
way to stage a fact later, and ADR 0121 refused to teach it one.

## Decision

**A worker in each host stages, a day before each occurrence, one reminder per confirmed
enrollment, recorded in a ledger whose key refuses a second one; the outbox delivers it.**

- **A reminder is bookkeeping about a delivery, and no aggregate holds it.** Whether a reminder was
  sent changes nothing a session or an enrollment may do, so neither gains a flag, a behavior or a
  domain event. The domain is untouched.
- **The ledger is a table of Scheduling's own**, `OccurrenceReminder`, behind
  `IOccurrenceReminderLedger`. One line settles one reminder, and **its key is the enrollment, the
  occurrence and the start**. The database refuses a second line for the same three, whichever host
  writes it.
- **`OccurrenceReminders`, in `Shared.Scheduling.Application`, is the batch**, written once for
  both stacks. It reads the clock once and asks the ledger which reminders are owed: the confirmed
  enrollments of published sessions, for each occurrence that starts after now and within the lead
  time, with no line yet. For each it records a line and stages
  `TrainingOccurrenceReminderDueIntegrationEvent` in Scheduling's outbox, and commits all of it in
  one save through `ISchedulingUnitOfWork`. A reminder is staged if and only if its line is
  written. Two hosts that read the same batch meet on the key: one save goes through, the other is
  refused whole and stages nothing.
- **One fact per participant and occurrence.** The outbox then settles each participant's reminder
  on its own: a delivery that fails is retried, with backoff, for that participant alone, and a
  delivered one is never sent again (ADR 0034).
- **`OccurrenceReminderWorker` is the timer**, the shape `EveryPeriodicWorker_SchedulesAndDecidesNothing`
  holds: a `PeriodicTimer` on `TimeProvider`, a scope per batch, its cadence, batch size and lead
  time in the validated `OccurrenceReminder` section. It keeps no state: what is owed is asked of
  the database at every poll, so a restart loses nothing.
- **The reminder is read when it is written.** The fact says a reminder was due, and for which
  start. The consumer reads the enrollment, the session and the occurrence through
  `IOccurrenceReminderQuery` and writes nothing when the enrollment is no longer confirmed, the
  session no longer published, the occurrence removed, moved since, or already started.
- **A moved occurrence is owed a reminder of its new start.** The start is part of the key, so a
  reschedule needs no cleanup: the old line matches nothing, and the new start is owed a line of
  its own, a day before it, even when the old reminder already went out.
- **A seat taken inside the lead time is owed no reminder of that occurrence.** The confirmation
  sent that minute already says when and how to get in (ADR 0138). The line is recorded as waived,
  so the reminder does not come back at every poll. Later occurrences are reminded as usual. An
  occurrence rescheduled since the seat was taken is reminded however close its new start is: the
  confirmation announced a start that no longer holds.
- **A reminder missed is sent late, until the occurrence starts.** After an outage, an occurrence
  two hours away is still reminded; one that has started is not.
- **Twenty-four hours is a length of time, counted on the instant.** On the day the clocks change,
  the reminder of a 09:00 occurrence leaves at 08:00 or 10:00 by the clock. The email states the
  day and the hours as Brussels reads them, like every notice (ADR 0091).
- **The trainer is sent no reminder.** The reminder is for the participants; the trainer planned
  the day and is told of every change to who attends it (ADR 0136).
- **The reminder says what a participant needs to attend, and no more**: the training, the day and
  its hours, which day of the session it is, the kind of seat held and the way in from that seat
  alone (the place, or the remote room, ADR 0138), and the trainer's name. It is composed in the
  reader's language (ADR 0091).

## Consequences

- No endpoint, command or query is added. Both hosts run the worker because
  `AddSchedulingInfrastructure` registers it, so the two stacks behave alike with no code of their
  own.
- A reminder leaves up to one poll interval late, a minute by default, plus the outbox's own.
- The ledger grows by one line per participant and occurrence and is never swept. A line is five
  small columns; a retention rule can be added when the table's size asks for it.
- The owed set is found by a join over the sessions' status, the occurrences' start and the
  enrollments' status. It has no index of its own yet.
- A session canceled, or a seat given back, in the seconds between the staging and the delivery
  sends nothing, because the consumer reads again. One canceled after the email left cannot unsend
  it; its participants receive the cancellation notice (ADR 0132).
- The delivery is at-least-once, as everywhere (ADR 0025): a host that dies after the relay accepted
  the message and before the outbox recorded it sends that one reminder again.
- An occurrence cannot be canceled alone in this model. It is moved, removed before the first
  seat, or canceled with its session, and each of the three is covered above.

## Alternatives considered

- **A flag on the occurrence, raised through the aggregate.** `TrainingSession` would mark each
  occurrence as reminded and raise a domain event. It reuses the row version for the race, but it
  puts delivery bookkeeping in the model, contends with a trainer editing the session, and knows
  nothing of who was enrolled when: a participant who enrolls later, or a retry for one participant,
  needs a line per participant anyway.
- **One fact per occurrence, fanned out by the consumer.** Fewer outbox rows. But the outbox settles
  a delivery per consumer, not per recipient: a relay failing on the eighth of twenty participants
  would resend the first seven on the retry.
- **Send from the worker, and record after.** No outbox row, but the worker would have to reinvent
  the lease, the retry and the backoff, and a crash between the send and the record would send
  twice or never.
- **A delayed fact staged at enrollment.** Exact to the second. Rejected as ADR 0121 rejected it:
  the outbox would learn delayed delivery, and every reschedule, cancellation and withdrawal would
  have to find and withdraw the facts it left behind.
- **A scheduling library.** Quartz.NET or Hangfire bring persisted jobs and clustering, and a
  second operational model beside the outbox, for one more job (ADR 0121).
- **Remind at the same hour the day before, by the clock.** It reads naturally in a sentence, but
  "twenty-four hours before" is what was asked, and a length of time needs no time zone to compute.

## Verification

- **`TheReminderLedger_IsKeyedByEnrollmentOccurrenceAndStart`**, in `PersistenceRules`, reads the
  key from Scheduling's model. It was made to fail by keying the ledger on the enrollment and the
  occurrence alone.
- **`NoDomainType_HoldsAReminder`**, in `WorkerRules`, refuses a type or a member of Scheduling's
  domain named for a reminder. It was made to fail by adding a `ReminderSentAt` to the occurrence.
- `OccurrenceRemindersTests` runs the batch over SQLite through the real ledger: a reminder a day
  before, never twice, per occurrence, for confirmed enrollments only, nothing for a canceled
  session, the new start of a moved occurrence before and after its reminder, a waived late seat, an occurrence
  brought forward right after a seat was taken, a
  late catch-up, the batch size, two hosts on one batch, and the day the clocks change.
- `OccurrenceReminderConsumerTests` covers the consumer, including a failed delivery reported to
  the outbox; `OccurrenceReminderQueryTests` the read over SQLite; `NotificationComposerTests` the
  email. `OccurrenceReminderPersistenceTests` runs the batch and the lost race against SQL Server.
