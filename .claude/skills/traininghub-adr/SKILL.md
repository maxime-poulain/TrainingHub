---
name: traininghub-adr
description: Decides whether a TrainingHub design choice deserves an architecture decision record and, when it does, writes it in the house format with its alternatives, its index row, the reciprocal status of every record it amends or supersedes, the architecture rule that defends it or its UnguardedRecords entry, and the counted sentences it moves. Use when a change alters an accepted decision or introduces a new architectural choice, when amending or superseding an ADR, when adding an ArchitectureRule, and whenever someone asks for an ADR, including requests that do not need one, such as a rename or a bug fix.
---

# TrainingHub decision records

Use the [ADR conventions](../../../docs/conventions/architecture-decision-records.md)
to choose the register. Keep business conditions and exceptions in the owning rule and
cite its ID. Link historical ADRs without moving or rewriting their bodies. Local records
use their context index and numbering. The global numbering and registry steps below
apply to repository decisions in `docs/adr/`. When the code contradicts an accepted record,
the code is wrong unless a later record says otherwise. The architecture suite reads the records
themselves, so a wrong heading, a missing index row or an undeclared amendment fails the build.
Writing a record therefore changes several places at once, and this skill is the list.

## Is it a decision?

`docs/adr/README.md` gives the test: one file per decision that would be expensive to reverse, or that
a reader would otherwise reasonably take for an accident.

- **Yes:** an architectural constraint the code must now keep, a choice between options that each had a case, a deliberate
  departure from what a framework or a general guide recommends, a cost accepted on purpose.
- **No:** a rename, a refactoring that changes no rule, a bug fix, or a convention an existing record
  already holds. A convention or a workflow goes in the README, and the reason for one line goes in a
  comment.

When asked for a record that fails the test, say so in one sentence, put the note where it belongs and
still do the requested change. A record nobody could reverse dilutes the ones that matter.

## Workflow

Copy this checklist and tick it as you go:

```
Decision record:
- [ ] 1. Existing decisions on the subject read
- [ ] 2. Next free number taken, file named as an imperative sentence
- [ ] 3. Context, Decision, Consequences, Alternatives and Verification written
- [ ] 4. Code changed to follow the decision
- [ ] 5. Defending rule written and seen failing, or ledger entry justified
- [ ] 6. Amended records, index rows and counted sentences updated
- [ ] 7. Architecture suite green
```

1. **Read what already decides it.** Search the index, the records and the architecture rules for the
   subject. A decision that changes an existing one is an amendment or a supersession, never an edit
   of the old body (ADR 0039). A decision that stops applying with nothing in its place is
   deprecated on its status line, without a new record.
2. **Take the next number** after the highest one on the target branch, and coordinate with any open
   pull request that also adds a record. Name the file
   `docs/adr/NNNN-a-sentence-in-the-imperative.md`. Follow `references/writing-a-record.md` for the
   format the suite parses and the house voice, and open
   `docs/adr/0113-hand-the-domain-the-present-instant-never-a-clock.md` as a model.
3. **Write the alternatives and why each lost.** The option the code had before is always one of them.
   A record without alternatives documents an outcome, not a decision.
4. **Make the code follow the decision.**
5. **Write or change the rule that defends it**, carrying `[ArchitectureRule("NNNN", "...")]` with the
   bold first sentence of the Decision. Break what it defends with a change that compiles, watch the
   rule fail, read its message, then undo the break. If no rule can see the decision, add an
   `UnguardedRecord` entry that says which test proves it instead.
6. **Update everything the record moves**: the new index row, the status line and index row of each
   amended or superseded record, and the counted sentences. Work through
   `references/what-a-record-moves.md` in order.
7. **Run the verification loop.**

## Verification loop

```bash
dotnet test tests/TrainingHub.Architecture.Tests -c Release
```

When something fails, fix it and rerun until the suite passes. If the suite cannot run, say so
plainly and name the five rules that would have checked the record: `EveryRecord_IsListedInTheIndex`,
`EveryRecordsStatus_IsOneOfTheFour`, `EveryRecordsStatus_IsRepeatedByTheIndex`,
`EveryAmendment_IsDeclaredByBothRecords` and
`EveryRecordInForce_IsDefendedByARule_OrSaysWhyItCannotBe`.

## Done when

- [ ] The file is `docs/adr/NNNN-a-sentence-in-the-imperative.md`, opens with `# NNNN — Title` and
      carries `- **Status:**` and `- **Date:**`.
- [ ] Every status written or changed is one of the four that the Conventions of `docs/adr/README.md`
      define, chosen for where the decision stands and not for how much of it is built.
- [ ] No merged record's body changed. Only status lines did.
- [ ] The index has the record's row, and every status in the index matches its record.
- [ ] Every record named in an `- **Amends:**` field names the new record back in its own status.
- [ ] An accepted record is defended by a rule carrying its number, or excused in `UnguardedRecords`.
- [ ] The Verification section names the rule and says truthfully how it was made to fail.
- [ ] A README sentence that counts the rules of one class states the new number, and the affected
      skill, `AGENTS.md` or `CLAUDE.md` guidance points to the new decision.
- [ ] American spelling throughout and a green architecture suite.

## References

Read a file in full before the work its row names, for a question or a review as much as for a
change. A request that needs no record reads neither.

| File | Applies to |
|---|---|
| `references/writing-a-record.md` | Writing the record: file name, heading, header fields, sections, voice and a skeleton |
| `references/what-a-record-moves.md` | Finishing the change: the index, amended records, the defending rule, the ledger, counted sentences and the order to work in |
