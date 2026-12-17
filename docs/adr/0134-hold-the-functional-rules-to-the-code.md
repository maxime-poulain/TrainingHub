# 0134 — Hold the functional rules to the code

- **Status:** Accepted
- **Date:** 2026-12-17

## Context

The records under `docs/adr/` say how the system is built. None of them says what the business
asked for: that a member enrolls in a whole session and not in one of its days, that a session
started is never canceled for its minimum, which sentence a participant reads when a session is
canceled. Those rules lived in French functional documents kept outside the repository, and they
drifted from it. When the cancellation notice was first written, nobody read the text the business
had decided, because it was not where the code is. Its fix,
[maxime-poulain/TrainingHub#193](https://github.com/maxime-poulain/TrainingHub/pull/193), is what
showed the cost.

The strategic design describes the contexts and their boundaries, and the module READMEs describe
the model. Neither is a list of business rules a reader can check one by one against the code.

A list of rules that cites its evidence has the same weakness as any document that names the code:
the code moves and the document does not. A test renamed in a refactoring leaves a citation
pointing at nothing, and the reader who runs it learns nothing.

## Decision

**The business rules of a bounded context are written in English under `docs/functional/`, each
with an identifier, a status, the records that decided it and the tests that prove it.** The open
business questions sit in the same document, beside the rules they hold back.

**Every test the functional rules cite is a test this repository runs, and every record they cite
is a record it holds.**

- A rule keeps its identifier for life. A rule the business abandons keeps its row, struck through,
  with the status *Withdrawn*.
- A status says what master does, not what was hoped: *Implemented*, *Domain only*, *Decided*,
  *Observed*, *Known gap*, *Open*, *Withdrawn*. The document's legend defines each one.
- The `Tests` column of a table holds citations only, `ClassName.MethodName` in backticks, or a
  dash. A citation names a method carrying `[Fact]` or `[Theory]`, declared by that class under
  `tests/`.
- `docs/functional/scheduling-rules.md` is the first such document. The Catalog gets its own when
  its rules are written down.

## Consequences

- A change that alters a business rule changes its row in the same commit, as a module's README
  changes with its module.
- Renaming or deleting a cited test fails the build until the citation follows it, and so does
  citing a record that does not exist.
- The rules cannot check that a status is true, or that a cited test proves what the row says.
  Those stay a reviewer's job: the rules check that every citation points at something real, which
  is what makes the review possible.
- The French documents stay outside the repository as the working notes they were. This catalog
  replaces them as the reference; the tactical design notes are not carried over, because the
  module READMEs and the records already hold that design.

## Alternatives considered

- **Keep the rules outside the repository.** That is what drifted.
- **One GitHub issue per open question.** A discussion is easier there, but the question would live
  in two places, and no rule can read an issue's state. The questions stay beside the rules they
  hold back.
- **Check every name the document puts in backticks.** Types and error codes drift too, but the
  backticks also hold routes, states and quoted words. Telling them apart would need a convention
  heavier than the drift it catches. Tests and records are the evidence a reader acts on, and the
  ones checked.
- **Require a test for every implemented rule.** Some rules are held by the type system or by an
  architecture rule rather than by a test of their own, and a citation forced for them would prove
  nothing.

## Verification

- **`EveryTestTheFunctionalRulesCite_Exists`** reads every table of `docs/functional/` whose header
  has a `Tests` column, and parses `tests/` for methods carrying `[Fact]` or `[Theory]`. It was made
  to fail by citing a renamed test, and by writing a sentence into a `Tests` cell.
- **`EveryRecordTheFunctionalRulesCite_Exists`** reads every `ADR NNNN` of `docs/functional/`
  against the records under `docs/adr/`. It was made to fail by citing a record that does not
  exist.
