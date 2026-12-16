# 0130 — Answer every change to an aggregate with a Result

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

The five aggregates declare thirty-five behaviors that change them. Twenty-seven answer `Result` or
`Task<Result>`. Eight answer nothing:

| Aggregate | Behavior |
|---|---|
| `Trainer` | `Edit`, `AttachPhoto`, `RemovePhoto`, `MarkForDeletion` |
| `Training` | `MarkForDeletion`, `TransferTo` |
| `TrainerCalendar` | `Release`, `ReleaseSession` |

The eight were not an oversight. The README's domain model says that `Trainer.Edit` returns nothing
because every argument is an already-valid value object and the aggregate carries no rule across
them, so there is nothing to refuse. `TrainerCalendar.Release` says in its own remarks that it
cannot refuse. `NoAggregate_ReturnsData` accepts `void` beside `Result` for that reason: both answer
only whether the change worked.

So a signature carries a second meaning today: `void` says "no rule lives here". That meaning has a
cost on the other side of the call.

**The callers come in two shapes.** A use case that calls a behavior answering `Result` matches on
it and saves on success. A use case that calls one of the eight calls it, then saves, with no
branch. `TrainingSessionPlanningDomainService` chains the calendar's `Release` and `ReleaseSession`
with `Tap`, which takes an action, while the calendar's `Reserve` and `Move` are bound into the
session's own chain. Three behaviors of `TrainingSession` take the release as an `Action` for the
same reason.

**The day one of the eight gains a rule, nothing tells its callers.** Changing `void` to `Result`
compiles in every caller as it stands, and each one goes on saving whatever the aggregate answered.
The build does not catch a dropped answer: IDE0058 is declared as a suggestion, with 861
occurrences. `Trainer.Edit` has callers in both stacks; `Training.MarkForDeletion` has them in both
stacks and in a domain event handler. A refusal added to either would be ignored by all of them
until somebody read each call site.

**"Cannot refuse" is true of a body, not of a behavior.** It describes the rules written so far.
The Catalog has already seen a behavior gain a refusal after the fact: when withholding became a
state of its own, `Training.Unpublish` had to start refusing a withheld training, or the
interdiction was lifted in two moves (ADR 0052).

## Decision

**A behavior that changes an aggregate answers `Result`, or `Task<Result>` when it asks a port,
whether or not anything can refuse it today.**

- **It holds for public and internal behaviors alike.** `Training.TransferTo` and
  `TrainerCalendar.Release` are reached only through a domain service, and the service chains on
  their answer like on any other.
- **A behavior with no rule answers `Result.Success()`**, and its remarks say that nothing refuses
  it today.
- **The eight behaviors above are converted**, with every caller. Each caller matches on the answer
  and saves on success, as the callers of the other twenty-seven do. The planning service chains
  the calendar's behaviors with `Bind`, and the three behaviors of `TrainingSession` that take
  `Action freeTheTrainer` take a `Func<Result>`.
- **A factory is not a behavior.** It answers `Result<T>` when it can refuse and the aggregate
  itself when it cannot: `Trainer.Create`, `TrainingSession.CreateDraft` and
  `TrainerCalendar.OpenFor` stay as they are. An aggregate that does not exist yet has no caller
  that could go on saving it.
- **An entity inside an aggregate is not covered.** `TrainingOccurrence` is changed only by its
  root, inside the assembly, and it is the root's behavior that answers.
- **Nothing else about the answer changes.** A behavior still hands no data back, and the one
  boolean question an aggregate may answer is still the pinned one (ADR 0028).

The README's domain model is updated with the code: the four signatures of `Trainer`, and the
sentence that explains why `Edit` returns nothing.

## Consequences

- **Every caller has one shape.** Call, match, save on success, pass the failure on. A reviewer no
  longer has to know which of two shapes a call site should have.
- **A rule added later changes a body, not a signature.** Its callers already handle the refusal.
- **A signature no longer says which behaviors can refuse.** That was real information, and it is
  given up. It moves to the remarks of the behavior, which nothing checks.
- **Eight call paths gain a failure branch that cannot run today.** It cannot be reached by a test
  until a rule exists, so it is covered by none. This is the cost of the decision.
- **The conversion is not mechanical.** Because the build accepts a dropped answer, each call site
  of the eight is rewritten and reviewed by hand: the two application services of the layered
  stack, the command handlers of the CQRS stack, `TrainingTransferDomainService`,
  `TrainingSessionPlanningDomainService`, `DeleteTrainingWhenTrainerDeletedDomainEventHandler` and
  the development seed.
- **`NoAggregate_ReturnsData` keeps its meaning** and stops being the only rule on what a behavior
  answers.

## Alternatives considered

**Keep `void` for a behavior that cannot refuse.** It is the code as it stands, and it keeps the
signature honest about where the rules are. Rejected: the honesty is paid for by the callers, which
take a shape that silently ignores the first rule the behavior gains.

**Keep `void`, and promote IDE0058 to an error.** A dropped answer would then fail the build, which
removes the silent case. Rejected for now: 861 occurrences stand in the way, most of them fluent
calls whose value is rightly unused, and the two shapes of caller would remain.

**Convert a behavior the day it gains its first rule.** Nothing changes until then. Rejected: that
is the change this record describes as unsafe, made at the moment somebody is busy with the rule
itself.

**Answer `Result` from the factories too.** One answer everywhere. Rejected: `Result<Trainer>` from
a factory that cannot refuse would make every test and every seed unwrap a value that is always
there, and a factory has no caller that saves regardless.

## Verification

`NoBehaviorOfAnAggregate_AnswersNothing` reads every public and internal instance method an
aggregate declares, and fails on one that returns `void` or a bare `Task`. It carries
`[ArchitectureRule("0130", "a behavior that changes an aggregate answers Result, whether or not
anything can refuse it today")]`. Private methods, static factories and the members the kernel's
`AggregateRoot` declares are out of its reach by construction. It was made to fail by turning
`TrainerCalendar.Release` back to `void`: it named that behavior alone, as answering `Void`, and
passed again once the `Result` was restored.
