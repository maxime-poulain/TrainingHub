# 0113 — Hand the domain the present instant, never a clock

- **Status:** Accepted
- **Date:** 2026-12-13

## Context

No rule of the Catalog depends on what time it is. A training is published or it is not; a trainer
is suspended or is not. The only instants that domain holds are `CreatedOn` and `ModifiedOn`, and
the persistence layer writes those so that "the domain never has to be handed a clock".

Scheduling is made of rules about time. An occurrence starts in the future. A planned reschedule
is recorded at least forty-eight hours before the occurrence starts. A seat is taken only while
enrollment is open. A trainer's calendar forgets what has ended. Every one of them compares
something the aggregate holds with the present instant, so the first Scheduling aggregate has to
settle where the present instant comes from.

## Decision

**A domain behavior whose rule depends on the present instant receives it as a parameter, and no
domain type reads a clock.**

- **The parameter is a `DateTimeOffset` named `now`.** `TrainingSession.Publish(now)`,
  `TrainingSession.RescheduleOccurrence(..., now, ...)`, `TrainerCalendar.Reserve(..., now)`.
- **The domain names no clock.** Not `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`,
  `DateTimeOffset.Now` or `DateTimeOffset.UtcNow`, and not `TimeProvider` either.
- **The application layer reads the clock once per use case** and hands the same instant to every
  aggregate the use case touches. A session and the calendar of its trainer, changed in one
  transaction, are judged at one instant.
- **An instant is kept in UTC.** A value object that holds one normalizes it in its factory. The
  time of a place is converted where it enters the domain, by the factory that takes a day and a
  time of day: `OccurrenceSchedule.CreateInBrusselsTime`.

## Consequences

- **A signature says which rules depend on time.** `Cancel()` takes no instant and `Publish(now)`
  takes one; nobody has to read either body to know.
- **A test needs no clock.** It passes the instant it means, to the minute, which is how the
  forty-eight-hour boundary is tested on its exact edge.
- **The caller is trusted with the instant**, as it already is with every identifier it passes. A
  use case that handed over the wrong one would be a defect of the application layer, and nothing
  in the domain can tell.

## Alternatives considered

**Pass `TimeProvider` to the behavior, as a port.** It is the BCL's abstraction and it is
testable. Rejected: a port answers a fact the aggregate cannot settle alone (ADR 0030), and the
present instant is a value, not a question. Two aggregates each asking the provider would also be
judged at two instants inside one use case.

**An ambient clock the domain reads.** No signature changes. Rejected: it is a dependency no
signature shows, and a test has to replace a static to control it.

**Let the application layer check the time-dependent rules.** The domain stays free of instants.
Rejected: business rules live in the domain, and the forty-eight-hour notice is one.

## Verification

`NoDomainType_ReadsAClock` reads every source file of every domain project. It was made to fail by
comparing an occurrence's start with `DateTimeOffset.UtcNow` inside `TrainingSession`.
