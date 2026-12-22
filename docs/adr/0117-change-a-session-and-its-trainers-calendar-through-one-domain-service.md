# 0117 — Change a session and its trainer's calendar through one domain service

- **Status:** Accepted — amended by [0178](0178-keep-unavailability-on-the-trainers-own-calendar.md) for private intervals, delivery and publication — amended by [0183](0183-confirm-temporary-teaching-per-occurrence.md) for temporary teaching assignments; amended by [0194](0194-cancel-one-occurrence-and-go-on-with-the-others.md): a single occurrence is canceled through the same service, which frees whoever was to teach it
- **Date:** 2026-12-14
- **Amends:** [0036](0036-model-the-decision-that-has-no-home-as-a-domain-service.md)

## Context

Scheduling holds two aggregates. `TrainingSession` owns its occurrences and their rules: a draft
is planned, an occurrence starts in the future, two occurrences of one session never overlap, a
reschedule owes notice. `TrainerCalendar` owns the trainer's commitments across every session:
one trainer is never in two places at once. Each guards an invariant the other cannot see.

Planning an occurrence changes both, and both must agree. The first use case wrote that agreement
in the application layer, twice — once in `TrainingSessionApplicationService`, once in the
handler of `PlanTrainingOccurrenceCommand`:

```csharp
trainingSession.ScheduleOccurrence(occurrenceId, schedule, now)
    .Bind(() => trainerCalendar.Reserve(trainingSession.Id, occurrenceId, schedule, now))
```

Every behavior still to come has the same shape. Moving an occurrence moves its commitment,
removing one frees it, canceling a session frees all of them, and each is two calls that must
follow in the right order with the right identifiers, on both stacks. Three things were wrong with
leaving that to the callers.

- **The agreement is a domain rule, written outside the domain.** Both methods were public, so a
  caller could plan an occurrence and forget the calendar, or reserve hours for a session that
  holds no such occurrence. Nothing failed; the two aggregates simply disagreed from then on.
- **It was written once per stack.** Two copies of the same coordination are two places for it to
  drift, which is what one shared domain exists to prevent.
- **It was not atomic in memory.** The session changed before the calendar was asked. A refusal
  from the calendar left a session already mutated; the transaction was never committed, so
  nothing reached the database, but the object in hand said otherwise, and a test reading it
  learned nothing true.

Two rules had no home at all. A draft is discarded rather than canceled, the model said, but
nothing refused to discard a published session — the repository deletes whatever it is handed —
and canceling accepted a session whose every occurrence had already ended.

## Decision

**A change that concerns a training session and its trainer's calendar is made through
`TrainingSessionPlanningDomainService`, and through nothing else.**

- **The service is the second entry in ADR 0036's ledger, and keeps its shape**: recorded, named
  in full, static, stateless, every public method answering a bare `Result`. It amends that record
  on one point: what arrives as parameters may be the two aggregates the decision changes, rather
  than ports answering a fact. The aggregates are already loaded by the use case that must save
  them; a port would only hide that the decision changes both.
- **Each method takes the session and its trainer's calendar, in that order**:
  `ScheduleOccurrence`, `ChangeOccurrenceSchedule`, `RemoveOccurrence`, `RescheduleOccurrence`,
  `Cancel`, `Discard`. A calendar that is not the session trainer's is a programming error and
  throws, as a null argument does — it is not a business refusal a caller could handle.
- **The aggregates' behaviors become `internal`, so the service is the only public path.** It is
  ADR 0036's answer to ADR 0030's first objection, applied again: an occurrence planned without
  its commitment does not compile outside the domain. `TrainerCalendar.OpenFor` stays public — a
  calendar is created alone — and so do the behaviors that concern the session alone: changing
  its delivery, its enrollment period or its minimum, publishing it, reserving and releasing a
  seat.
- **Both refuse, or both change.** A session behavior the service reaches takes the calendar's
  half as a `Func<Result>` and runs it after its own checks and before its own mutation. The
  session's rules are therefore answered first, the calendar's second, and a refusal from either
  leaves both as they were.
- **The calendar forgives what it pruned.** It drops a commitment once it has ended, so a draft
  whose occurrence has passed may own an occurrence the calendar no longer remembers. Moving it
  commits the new hours afresh, and removing it is accepted with nothing to free.
  `TrainerCalendar.UnknownCommitment` is withdrawn: the service never asks the calendar about an
  occurrence the session does not hold, so no caller could meet it.
- **Two rules move into the session.** Only a draft is discarded (`TrainingSession.NotDraft`), and
  a session whose every occurrence is over is no longer canceled (`TrainingSession.AlreadyOver`).
  One still under way may be: a trainer who falls ill on the second day of three cancels what is
  left.

## Consequences

- **The coordination is written once, and both stacks call it.** Planning an occurrence is one
  call in the layered service and one in the handler; each loads both aggregates, hands them the
  instant it read, and commits both through `ISchedulingUnitOfWork`.
- **The tests build sessions the way the application does.** A session in a test is planned
  through the service against a calendar of its own trainer, so a fixture can no longer reach a
  state production cannot.
- **What the service does not own stays where it was.** Whether the caller is that trainer, and
  whether the training is theirs, is the application's question (ADR 0116). Concurrency between
  two writers of one calendar is the row version's (ADR 0114). The service decides what must hold
  between two aggregates already in hand, and nothing about how they were found.
- **Rescheduling, canceling and discarding have a domain before they have an endpoint.** The
  use cases that will expose them call the service and add no coordination of their own.

## Alternatives considered

**Let the application layer keep coordinating.** The status quo. Rejected: it is a domain rule
written twice outside the domain, and it is the "rule a caller can forget" ADR 0030 refused.

**Double dispatch: `session.ScheduleOccurrence(calendar, ...)`.** One aggregate takes the other
and drives it. It removes the duplication without a service, but makes `TrainingSession` the owner
of a decision that is as much the calendar's, couples one aggregate's public surface to the other,
and still leaves `TrainerCalendar.Reserve` public for a caller to call alone.

**Raise a domain event and let the calendar react.** The calendar would follow the session inside
the same transaction. Rejected: an overlap would be discovered by a handler, after the session had
already changed, and the refusal would arrive as an exception rather than a `Result` the
boundary can translate. The calendar's rule is a precondition of planning, not a consequence.

**Merge the two aggregates.** A session cannot see the trainer's other sessions, and a calendar
that owned every session would lock all of a trainer's sessions for every enrollment. The split
is ADR 0114's and stays.

**Compensate instead of checking first.** Mutate the session, ask the calendar, undo on refusal.
Rejected: an undo is a second implementation of every behavior, and the order the service imposes
makes it unnecessary.

## Verification

`TrainingSessionPlanningDomainServiceTests` prove, for every method, that a refusal from either
aggregate leaves both unchanged and that a stranger's calendar throws; `TrainerCalendarTests` now
reach the calendar through the service alone. The rules were broken before they were trusted:
`TheDomain_NamesNoService` and `EveryDomainService_ExistsByRecord` went red while the service was
unpinned, and the two rules this record adds went red when `TrainingSession.Cancel` and
`TrainerCalendar.Reserve` were made public again.
