---
name: traininghub-architecture-rule
description: Write, change or diagnose a rule in the TrainingHub architecture suite (tests/TrainingHub.Architecture.Tests). Use when a decision needs an executable rule, a guarded sentence in a document changes, a record cannot be guarded, or a rule fails and its message must be understood.
---

# TrainingHub architecture rules

Every accepted record answers to a test (ADR 0013). The suite under
`tests/TrainingHub.Architecture.Tests` reads the compiled assemblies, the source files, the project
graph and the documents, and its failures quote the decision they defend. A rule is worth what its
failure tells a reader, and it is worth nothing if it can pass while checking nothing.

## Rules that hold for every rule

- **Check the register.** Follow the [ADR conventions](../../../docs/conventions/architecture-decision-records.md).
  The global registry expects global numbers. Keep context IDs distinct. When migrating
  documentation, check guarded paths and both tests and record citations. Demonstrate a
  broken reference fails before trusting a new check, including one for a legacy alias.

- **A `[Fact]` that names its decision.** Put `[ArchitectureRule("NNNN", "the decision in the
  record's own words")]` on it, or `"README#anchor"` for a README section. The attribute repeats
  for a rule that answers to an amendment too. `EveryRule_NamesWhatItDefends` and
  `EveryRule_QuotesTheDecisionItDefends` fail a rule without it or with a sentence under 20 characters.
- **Never vacuous.** Guard the population with `.Selected("source file of a domain project")`, naming
  what it holds, before filtering.
  A NetArchTest result goes through `.ShouldHold()`, which also refuses an empty selection.
  A rename that leaves a rule matching nothing must fail, never pass.
- **Never a boolean.** A hand-written rule turns each violation into a sentence (what, where through
  `SourceTree.Relative`, and why it matters), then calls `.ShouldHold()` on the sequence.
- **Named for what must be true:** `Every<Thing>_<Does>`, `No<Thing>_<Does>`, `Only<Thing>_<Does>`,
  in a sealed `<Subject>Rules` class under `Rules/`, with a summary and remarks that explain why.
- **Fix the code, not the rule.** A failing rule changes only through a new record that changes the decision.

## Choose the source the decision leaves a trace in

| The decision shows in | Read it through | Example |
|---|---|---|
| Types, dependencies, attributes | `Solution` assemblies (`Domains`, `CqrsApplications`, `Hosts`…) with NetArchTest or reflection | `NoDomainEventHandler_Commits` |
| Text of a method body or a file | `SourceTree.SourceFiles`, `ReadText`, `IsGenerated` | `DomainClockRules` |
| Local variables and their types | `BoundSources.Locals` (Roslyn) | `ResultNamingRules` |
| Project references | `ProjectGraph.Projects`, `Edges`, `Closure` | `NoBoundedContext_ReferencesAnother` |
| Calls between members | `CompiledCalls.To` | Who may call `Training.EraseWithItsTrainer` |
| A sentence in a document | A row in `DocumentationRules`: `CountedClaims`, `NamedLists` or `ClaimsOfAbsence` | The context map in `CLAUDE.md` |

Prefer compiled metadata when it carries the decision. Read source text only for what compiles away.

For split guides, check [topic pages](../../../docs/conventions/documentation-structure.md#topic-pages) under both chapter indexes. When changing discovery, prove both test and record citations fail in each directory with temporary invalid references.

## The method

1. **Find the record and its exact sentence** in `docs/adr/`. Search `Rules/` for a rule that already
   defends it or a neighbor that reads the same source.
2. **Write the population first**, assert it is not empty, then the filter, then the sentences.
3. **Make it fail.** Break what it defends with a change that compiles, run that one class, and read
   the message: it must name the offender, its file and the decision. Restore the change, run again.
4. **A decision no rule can see** goes in `Traceability/UnguardedRecords.cs` as an
   `[assembly: UnguardedRecord("NNNN", "why no rule can see it")]`. The suite fails an excuse for a
   record that a rule now defends. Superseded, Deprecated and Proposed records need nothing.
5. **A guarded sentence** in a living document anchors on the words around its number or list.
   Change the number or the list and nothing else, or add a ledger row for a new claim
   (ADR 0038, ADR 0041, ADR 0092).

## Commands

```bash
dotnet test tests/TrainingHub.Architecture.Tests -c Release --filter "FullyQualifiedName~<Class>Rules"
dotnet test tests/TrainingHub.Architecture.Tests -c Release
```

## Done when

- The rule carries its record and a sentence a reader understands inside a failure message.
- It selects a non-empty population and names every offender at once, with its file.
- You watched it fail on a compiling violation and pass after the restore, and the pull request's
  Verification section says how.
- The ADR index, the record's status and `UnguardedRecords` agree, and the whole suite is green.
