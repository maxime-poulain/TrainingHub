# 0121 — Settle a session's enrollment once, in a worker each host runs

- **Status:** Accepted — amended by [0123](0123-never-cancel-a-session-for-its-minimum-once-it-has-started.md) to protect a session that has begun and by [0161](0161-preserve-the-enrollment-verdict-at-the-close.md) for departures before the worker runs and the lifetime of the verdict
- **Date:** 2026-12-14

## Context

A session is published with a minimum number of participants. The business said what that minimum
is for: when the enrollment closes, a session below it is canceled automatically. And, asked how
long that judgment lasts, it said a session is judged once — one that reached its minimum at the
close is confirmed, and a participant leaving afterwards does not cancel it for the others. A
session kept for its participants after its training was withdrawn (ADR 0118) is held to the same
minimum.

Nothing asks for this. Every rule of Scheduling so far ran because somebody did something: a
trainer's request, or a fact another context committed (ADR 0118). This one is due because time
passed: an enrollment period ends, and nobody is there to notice. The platform had one mechanism
that acts on its own — the outbox's delivery worker, a `BackgroundService` in each API host on a
`PeriodicTimer` driven by `TimeProvider`, with its cadence in validated options (ADR 0025,
ADR 0033) — and no scheduler.

## Decision

**A worker in each host settles, on a timer, the enrollments that have closed; the domain decides.**

- **The rule is the session's.** `TrainingSession` gains `EnrollmentSettled`, false until the
  session is judged and true for ever after, and `SettleEnrollment(now)`, reached through
  `TrainingSessionPlanningDomainService.SettleEnrollment` because a canceled session gives its
  trainer's hours back. It judges only what is due: a published session, not yet settled, whose
  enrollment closed at or before `now`. Below its minimum it is canceled, whoever enrolled; at or
  above, confirmed; either way settled. A session already over — which only an outage spanning it
  can produce — is settled without being canceled, so it does not stay due for ever. It cannot
  refuse, and a session that is not due is left as it is.
- **The repository answers which sessions are due**, a named question
  (`GetDueForEnrollmentSettlementAsync(now, count)`, earliest closed first), over columns and an
  index on `Status` and `EnrollmentSettled`. Whether a session is below its minimum is left to the
  domain, which settles every session it is handed, so none comes back.
- **`EnrollmentSettlement`, in `Shared.Scheduling.Application`, is the batch**, written once for
  both stacks like the reactions of ADR 0118: it reads the clock once, asks the repository, lets
  the domain service decide for each session beside its trainer's calendar, and commits through
  `ISchedulingUnitOfWork`. It shares that last step with the reactions, through one helper.
- **`EnrollmentSettlementWorker`, in Scheduling's infrastructure, is the timer**, registered by
  `AddSchedulingInfrastructure`, so both hosts run one without either doing anything. It runs a
  batch per scope until a short one, then sleeps one `PollInterval` — a minute by default, from
  the validated `EnrollmentSettlement` section. It decides nothing and holds no repository.
- **Two hosts may read the same batch.** They meet on the sessions' row versions: one commits, the
  other's save fails with a concurrency conflict, which the worker notes rather than reports,
  since the winner already settled what it read. No claim and no lease, unlike the outbox:
  settling a session is idempotent, delivering an email is not.

A rule, `EveryPeriodicWorker_SchedulesAndDecidesNothing`, holds the shape of every
`BackgroundService` the backend declares: it keeps time through `TimeProvider`, takes its cadence
from options, opens a scope per run, and holds no repository and no unit of work.

## Consequences

- **A session is canceled up to one interval after its enrollment closes**, a minute by default.
  The rule is judged in days; the integration suites shrink the interval to milliseconds.
- **A confirmed session stays confirmed.** A seat released after the close changes the count, not
  the verdict.
- **The participants of a session canceled this way are owed a notice and a refund** that belong to
  an enrollment and a payment this platform does not model yet; the seats it took stay on record
  for that day, as they do for a suspended trainer's sessions.
- **The settlement is not visible to the trainer yet.** The read model does not answer whether a
  session is confirmed; a screen that needs it adds it.
- **A periodic worker is exempt from the container rule by kind, not by name.**
  `OnlyTheCompositionRoot_RegistersServices` excused the outbox's worker by name for opening a scope
  per run; it now excuses every `BackgroundService`, and the new rule bounds what one may hold.
- **The SQLite test store converts instants.** SQLite cannot compare a `DateTimeOffset`, so the due
  question did not translate there; the store Scheduling's unit suites run against now maps every
  instant as a sortable number. SQL Server keeps its own type.

## Alternatives considered

**A scheduling library — Quartz.NET or Hangfire.** Cron expressions, persisted jobs, clustering.
Rejected for one job: a dependency, its tables and its operational model, where the outbox's shape
already runs in both hosts and two identical workers are harmless here.

**A delayed fact in the outbox.** At publication, commit an "enrollment closes" fact not to be
delivered before the close. Exact to the second and event-driven. Rejected: the outbox would learn
delayed delivery, and every change that moves or removes the close — a new enrollment period, an
unpublication, a cancellation — would have to reschedule or withdraw the fact it left behind.

**Judge a session until its first occurrence starts.** Every poll would cancel any closed session
below its minimum, without a verdict to store. Rejected by the business: a session confirmed to
its participants must not be canceled because one of them left.

**Compute the verdict when the session is read.** No worker at all. Rejected: a canceled session
gives its trainer's hours back and, one day, notifies its participants — a change that has to
happen, not a value a read can show.

## Verification

- `TrainingSessionSettlementTests` proves the rule in memory: not due before the close, canceled
  below the minimum with its hours freed, confirmed at it, judged once, the same for a session kept
  for its participants, settled without canceling once over, and a draft left alone.
- `EnrollmentSettlementTests` runs the batch against the real repositories over SQLite: only the
  due sessions are read, none comes back once settled, and a batch stops at its size.
- `TrainingSessionTest` in the shared TestKit proves the chain on both hosts against SQL Server: a
  session published after its enrollment closed, with nobody enrolled, reads `Canceled` once the
  worker has run.
- `EveryPeriodicWorker_SchedulesAndDecidesNothing` was made to fail by giving the worker the
  sessions' repository.
