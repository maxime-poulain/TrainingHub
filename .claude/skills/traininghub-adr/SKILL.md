---
name: traininghub-adr
description: How TrainingHub records an architecture decision — one numbered file under docs/adr/ in the house format, its row in the index, the rule that defends it or the ledger entry that says why none can, an amendment declared on both records, and the counted sentences of the README a new rule moves. Use it whenever you write, amend, supersede or review an architecture decision record, whenever a change makes, reverses or bends a decision an existing record holds, whenever you add or change an architecture rule, and whenever someone asks to "document", "record" or "justify" a design choice, even when they do not say ADR. Also use it to decide whether a change needs a record at all.
---

# TrainingHub decision records

The records under `docs/adr/` are the source of truth: if the code contradicts an accepted record,
the code is wrong unless a later record says otherwise. Each record answers to a test (ADR 0013),
and the architecture suite reads the records themselves, so a record with the wrong heading, a
missing row or an undeclared amendment fails the build. Writing one is therefore a change to four
places at once, and this skill is the list.

## Is it a decision?

`docs/adr/README.md` gives the test: one file per decision that would be expensive to reverse, or
that a reader would otherwise reasonably assume was an accident.

- **Yes:** a rule the code now has to keep, a choice between options that each had a case, a
  deliberate departure from what a framework or a general guide recommends, a cost accepted on
  purpose.
- **No:** a rename, a refactoring that changes no rule, a bug fix, a convention already held by an
  existing record. A convention or a workflow goes in the README; a reason for one line goes in a
  comment.

When asked for a record that fails the test, say so in a sentence and put the note where it
belongs. A record nobody could reverse dilutes the ones that matter.

## The method

1. **Read what already decides it.** Search the index and the records for the subject, and the
   architecture suite for the rule. A decision that changes an existing one is an amendment or a
   supersession, never an edit of the old body.
2. **Take the next number and name the file as a sentence in the imperative.** Read
   `references/writing-a-record.md` for the format the suite parses and the house voice.
3. **Write the alternatives and why each lost.** A record without them documents an outcome, not a
   decision, and cannot be revisited.
4. **Write or change the rule that defends it**, and watch it fail once by breaking what it
   defends. If no rule can see the decision, say why in the ledger.
5. **Update everything the record moves**: the index row, the status of each record it amends, and
   the counted sentences. Read `references/what-a-record-moves.md`; it is a checklist.

## Before calling it done

- The file is `docs/adr/NNNN-a-sentence-in-the-imperative.md`, opens with `# NNNN — Title` and
  carries `- **Status:**` and `- **Date:**`.
- No merged record's body changed. Only status lines did.
- The index has the record's row, and each status in the index matches its record.
- Every record named in an `- **Amends:**` field names the new record back in its own status.
- An accepted record is defended by a rule carrying its number, or excused in `UnguardedRecords`.
- A README sentence that counts the rules of one class states the new number if the rule joined
  that class, and `CLAUDE.md` names the rule if agents must follow the decision while coding.
- The Verification section names the rule and says how it was made to fail, and that is true.
- American spelling throughout; the architecture suite green.
- If the suite could not be run, say so plainly, and name the four rules that would have checked
  the record: `EveryRecord_IsListedInTheIndex`, `EveryRecordsStatus_IsRepeatedByTheIndex`,
  `EveryAmendment_IsDeclaredByBothRecords` and
  `EveryRecordInForce_IsDefendedByARule_OrSaysWhyItCannotBe`.
