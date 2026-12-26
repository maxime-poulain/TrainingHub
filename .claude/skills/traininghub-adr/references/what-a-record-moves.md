# What a record moves

Everything outside the record that has to change with it, and the rule that fails when it does not.
Work down the page; each section is one place.

## Contents

1. The index
2. The records it amends, supersedes or deprecates
3. The rule that defends it
4. The ledger of records no rule can defend
5. The counted sentences
6. The README and CLAUDE.md
7. The order to work in

## 1. The index

`docs/adr/README.md` ends with a table. Add one row, in number order:

```markdown
| [0129](0129-the-file-name.md) | The title, as prose | Accepted |
```

- Every record has a row (`EveryRecord_IsListedInTheIndex`).
- The third cell repeats the record's status line. The record is the source; the index is a copy
  (`EveryRecordsStatus_IsRepeatedByTheIndex`). The two are compared with links reduced to their
  number, so one side may link a record the other only numbers, and nothing else may differ.
- When a status changes in a record, its row changes in the same commit.

## 2. The records it amends, supersedes or deprecates

A merged record's body is never rewritten: the reasoning that was true at the time is what makes
the change legible. The status line is the one exception, because it carries the record's standing
and not its argument (ADR 0039).

**Amending.** The new record changes part of what an old one decided.

- The new record declares `- **Amends:** [NNNN](file.md)`.
- The old record's status names it back, after ` — `, saying what changed in a clause:
  `Accepted — amended by [0045](0045-fail-readiness-while-a-migration-is-pending.md): the readiness
  probe this record said to revisit it for now exists, and a pending migration fails it`.
- An old status that already carries an amendment gains another, usually joined with `;`.
- The old record's row in the index is updated to match.
- `EveryAmendment_IsDeclaredByBothRecords` fails when the old status does not contain the new
  number.

**Superseding.** The new record replaces the old one whole.

- The old record's status becomes `Superseded by [NNNN](file.md)`, optionally followed by `:` and
  the reason in a clause. The new record declares `- **Supersedes:**`.
- A superseded record is no longer in force, so the coverage rule stops asking for a rule that
  defends it. The rule that did defend it is removed or re-pointed at the new record.

**Deprecating.** The decision stops applying and nothing replaces it, because what it was about is
gone. If a new decision takes its place, supersede it instead.

- The old record's status becomes `Deprecated`, then ` — ` and the reason in a clause. No new record is
  written for it, so that clause is the only place a reader learns why.
- The amendments its status already named stay after the reason, joined with `;`, because
  `EveryAmendment_IsDeclaredByBothRecords` still asks for them.
- Its row in the index is updated to match.
- The rule that defended it, or its `UnguardedRecords` entry, is removed with the code it was about.

**None of these.** A record that only builds on another links it in its Context and declares nothing.

## 3. The rule that defends it

ADR 0013 makes it mandatory: a record in force is defended by a rule, or says why it cannot be
(`EveryRecordInForce_IsDefendedByARule_OrSaysWhyItCannotBe`). `Proposed`, `Superseded` and
`Deprecated` records are not in force and need neither.

- The rule lives in `tests/TrainingHub.Architecture.Tests/Rules/`, in the `*Rules` class of its
  subject, and carries the record's number and the decision in the record's own words:

```csharp
[Fact]
[ArchitectureRule("0113",
    "a domain behavior whose rule depends on the present instant receives it as a parameter, and no domain type reads a clock")]
public void NoDomainType_ReadsAClock() => ...
```

- The sentence is the record's own: here it is the bold sentence that opens the Decision of ADR
  0113, word for word. Write the Decision so that its first sentence can be quoted this way.

- It ends up in the failure message, so it says what broke. A sentence under twenty characters
  fails `EveryRule_QuotesTheDecisionItDefends`.
- A rule that defends a section of the README instead names its anchor: `"README#domain-model"`.
- A rule that answers to two records carries the attribute twice.
- **Guard against vacuity.** A rule that selects nothing passes forever. A hand-rolled rule names
  its population with `.Selected("aggregate root")` before filtering, and ends on `.ShouldHold()`.
- **Watch it fail.** Break the thing it defends, run the rule, read the message, undo the break.
  A rule that has never failed has never been shown to check anything. The Verification section
  says what was broken.
- When a record amends another, the rule that defended the old decision usually changes too: update
  what it checks, and its attribute if the new record now owns the sentence.

## 4. The ledger of records no rule can defend

`tests/TrainingHub.Architecture.Tests/Traceability/UnguardedRecords.cs` holds one assembly
attribute per record the suite cannot defend, with the reason:

```csharp
[assembly: UnguardedRecord("NNNN", "Why no rule can see the decision, and which test proves it instead.")]
```

- Use it only when every claim of the record is outside what the suite can read, and say which test
  proves the claims instead. "It would be hard" is not a reason.
- An entry for a record that a rule defends fails (`NoRecord_IsBothDefendedAndExcused`), and so does
  an entry naming a record that does not exist (`NoExcuse_NamesARecordThatDoesNotExist`).

## 5. The counted sentences

`DocumentationRules` derives the numbers the living documents state from the code
(`EveryCountedClaim_AgreesWithTheCode`). No document counts the records or the whole suite: those
numbers moved with every record and every rule, and two pull requests open at once collided on them
for nothing a reader needed.

- Some sentences of the README count the rules of one class, such as "N architecture rules keep
  those documents" for `StrategicDesignRules`. A rule added to a counted class moves its sentence.
- The numbers are written the way the sentence already writes them, in digits or in words.
- **Never reword a guarded sentence.** Each ledger row anchors on the words around the number, and
  a sentence quietly rephrased fails the build. Change the number and nothing else.
- Numbers inside a record are left alone: a merged record is allowed to age.

## 6. The README and CLAUDE.md

- The README is updated when a convention, a workflow or the project graph changes. If the record
  changes what the README's domain model or conventions describe, the README changes with the code.
- When a decision changes how agents write code, update the shared skill first. Check
  `CLAUDE.md` and the relevant `AGENTS.md` guides for stale advice. Keep the decision in the
  record and point to it from the affected guidance.
- A sentence that counts, enumerates or denies belongs to one of the three ledgers in
  `DocumentationRules` (ADR 0038, ADR 0041, ADR 0092). Adding such a sentence means adding its row.

## 7. The order to work in

1. The record, as `Accepted`, with its alternatives.
2. The code the decision changes.
3. The rule; watch it fail; write the Verification sentence.
4. The amended records' status lines.
5. The index rows.
6. The counted sentences of the README and any affected agent guidance.
7. The architecture suite, whole.

A decision too large to land in one change is recorded as `Proposed` first: it needs its row, and
needs no rule until it becomes `Accepted` with its code.
