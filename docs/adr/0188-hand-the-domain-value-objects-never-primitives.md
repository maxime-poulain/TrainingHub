# 0188 — Hand the domain value objects, never primitives

- **Status:** Accepted
- **Date:** 2026-12-22

## Context

`Trainer.Create` takes a `Name`, an `Email` and a `Bio`. `TrainerProfileFactory`, in the application
layer, builds them from the request and gathers their errors. The same holds for `Training`, and
for most of Scheduling.

It did not hold everywhere. Fourteen operations of the Scheduling domain took fifteen primitives:

| Type | Operations | Primitive |
|---|---|---|
| `AttendanceSheet` | `DeclareTaughtMinutes`, `CorrectTaughtMinutesByAdministrator`, `RecordObservation` | minutes, text |
| `Enrollment` | `RecordReprimand`, `CorrectReprimand`, `Reinstate`, `RecordExclusionDocument` | justification, action |
| `EnrollmentDomainService` | the same four, `EnrollAsync` and `ChangeSeat` | the same, and a travel reference |
| `TrainerReplacement` | `Finish` | outcome |

`AttendanceSheet.Evaluate` took a grade, a comment and motives the same way. Each of these aggregates
validated a text or a number beside the rule it exists for.

A primitive also says nothing about what it holds. `RecordReprimand` accepts a comment where it
expects a justification, and the compiler agrees. With an `Email` parameter, only an email fits.

## Decision

**The application layer turns primitives into value objects, and the domain receives them already valid.**

- **It holds for every public or internal method of an aggregate, an entity or a domain service,**
  factories included. None takes a text, a number, a `Guid`, a calendar date or a time of day.
- **The application layer handles the refusal of each value,** after it has established whose
  resource this is, so somebody else's still answers not found first. It gathers the errors of
  independent values and answers them together.
- **A primitive becomes a value in one place: the value object's own factory.** A value object made
  of another takes that value and not the primitive behind it. `OccurrenceEvaluation.Create` takes an
  `EvaluationScore`.
- **Three things are not business values:** a yes or no, the present instant (ADR 0113) and a
  cancellation token.
- **A position an aggregate numbered itself stays a number:** the index of a reprimand in its
  history, a place in the waiting list and the revision of a participant's attendance times the
  author last read. The rule names each one.

What a factory or a behavior answers is unchanged: that is ADR 0130.

## Consequences

- **An aggregate states only its own rules.** The format of a text or the range of a number is
  settled before it is called.
- **Swapped arguments of different types no longer compile.**
- **Four value objects are new:** `TaughtMinutes`, `DisciplinaryJustification`, `HandoverStep` and
  `TravelAcknowledgment`. What the database stores is unchanged.
- **An invalid value is refused before the aggregate's state is looked at.** Invalid teaching minutes
  on an occurrence that was not interrupted used to answer `NotInterrupted` and now answer
  `InvalidTaughtMinutes`. An empty justification is refused before the authority of its author.
- **A test builds its values first.** `Evaluations` and `Justifications` do it in one call.

## Alternatives considered

**Let each aggregate build its values from primitives.** This is what those operations did. The
caller is shorter and all validation starts in the domain. Rejected: the signature cannot tell two
texts apart, and the aggregate mixes format with business rules.

**Hand the aggregate a parameter object of primitives.** One argument instead of several. Rejected:
the domain would then know the shape of what the application layer received.

**Give the boolean flags a type too.** `forCenter` and `accept` can be swapped as well. Left aside: a
flag has no format to refuse, and no value object would validate it.

## Verification

`NoDomainOperation_TakesAPrimitive` reads the parameters of every public and internal method the
aggregates, entities and domain services declare. It ran in CI before the conversion and failed on the
fifteen parameters listed above, naming each one. `Evaluate` had been converted by then.

The rule does not see a value object that takes the primitive behind another one. That clause is left
to review.
