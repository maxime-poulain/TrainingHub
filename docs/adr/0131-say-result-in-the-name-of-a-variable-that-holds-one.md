# 0131 — Say Result in the name of a variable that holds one

- **Status:** Proposed
- **Date:** 2026-12-16

## Context

`Result` exposes no `IsSuccess` and no `Value`, so a use case keeps what a behavior answered in a
local variable and matches on it a line later. Nearly all of those variables are declared with
`var`, which leaves the name as the only place a reader learns what the variable holds.

Until this record the names followed three habits:

- **`result`, or a name ending in `Result`.** `UnpublishTrainingCommandHandler` wrote
  `var result = training.Unpublish();`, `EditCurrentTrainerCommandHandler` wrote `profileResult`,
  and `Training.CreateAsync` wrote `applyResult`.
- **A noun for what was asked.** The callers ADR 0130 converted wrote `erasure`, `removal`,
  `attachment`, `deletion` and `edition`.
- **A past participle.** `ChangeTrainingSessionPriceCommandHandler` wrote
  `var changed = await OwnTrainingSessionChange.EditAsync(...)`, and its neighbors wrote
  `unpublished`, `enrolled`, `decided` and `acted`.

The third habit said the opposite of what the variable held. `changed` reads as a fact, and the
next line was `changed.Match(_ => Result.Success(), Result.Failure)`: the variable may be a refusal.
The second habit read as the thing itself, an erasure or a removal, where the variable held whether
one was allowed. Since ADR 0130 every change to an aggregate answers a `Result`, so these variables
are in every use case of both stacks, and a reader moving from one file to the next met a different
habit each time.

## Decision

**A local variable whose type is `Result` or `Result<T>` is named `result`, or a name that ends in
`Result`.**

- **The word comes last.** `erasureResult`, `removalResult`, `profileResult`. A name that only
  contains it, such as `resultOfRemoval`, is refused.
- **What comes before it is what was asked, as a noun**: `changeResult`, `enrollmentResult`,
  `unpublishingResult`. Not a participle, which would bring the old reading back.
- **`result` alone is enough** where one result is in play. It already says what the variable
  holds.
- **It holds for every local variable, however it is declared**, in every project under `src/` and
  `tests/`.
- **A parameter, a field and a property are not covered.** A `Func<Result> freeTheTrainer` is a
  function to call, not an answer already given, and a lambda's parameter is named by the lambda.
- **A task is not a result.** A variable holding a `Task<Result>` that has not been awaited is not
  covered.
- **The rule runs one way.** A name ending in `Result` may hold something else: a
  `PagedResult<T>`, a framework's own result type.

## Consequences

- **Fifty local variables are renamed with this record**, in thirty-three files of both stacks,
  the shared application layer and the tests. They were found from the signatures that answer a
  `Result` and from how each variable is used, not from the compiler, so one may have been missed.
- **The name repeats the type.** That is the point where the declaration is `var`, and a cost where
  it is not.
- **Holding the convention takes the C# compiler as a package of the architecture suite**,
  `Microsoft.CodeAnalysis.CSharp`, referenced by `TrainingHub.Architecture.Tests` alone and declared
  in `Directory.Packages.props`. Its version is the one that reads the language the solution is
  written in, `closed` types included.
- **A violation is reported when the architecture suite runs, not while typing.** Nothing marks it
  in the editor.
- **The suite takes longer**, by the time it takes to bind the sources of every project once.

## Alternatives considered

**A naming rule in `.editorconfig`.** It is where the other naming rules live, and it would mark a
violation in the editor. Rejected: those rules select a symbol by its kind, its accessibility and
its modifiers. None can select a local by its type.

**An analyzer of this repository's own.** It knows every type exactly and fails the build as well
as the editor. Rejected for now: an analyzer is expected to target `netstandard2.0` so that every
host of the compiler can load it, and `EveryProject_TargetsTheSameFramework` holds every project to
one framework (ADR 0076). It would also be a new project for one rule. A second rule of this kind
would be the reason to reopen it.

**Read the names from the debugging symbols of the compiled assemblies.** No new package.
Rejected: an optimized build keeps no slot for a local it can leave on the stack, and moves others
into a state machine, so the rule would see only part of them.

**Recognize a result by how the text uses it**, a `.Match(` or a `.Bind(` after the name. No new
package either. Rejected: `ErrorCollection` has a `Match` too, a result that is only returned is
missed, and a `var` does not say its type. A rule that guesses passes for the wrong reasons.

**Require a qualified name everywhere, and refuse `result` alone.** Every name would then say what
was asked. Rejected: `result` already says what the variable holds, which is all this record is
about, and most use cases hold one.

**State the convention in `CLAUDE.md` and keep no rule.** Rejected: a decision nothing keeps true
has already been half reversed (ADR 0013).

## Verification

The record is accepted with the rule that holds it, and not before: `Proposed` is the status of a
convention the code follows and nothing checks. That rule asks the compiler for the type of every
local variable, in every project under `src/` and `tests/`, and fails on one whose type is `Result`
or `Result<T>` and whose name is neither `result` nor ends in `Result`, naming the file, the line
and the variable. It asserts first that it found such variables at all, so that a compilation that
binds nothing does not pass, and it is watched failing on one variable renamed back.
