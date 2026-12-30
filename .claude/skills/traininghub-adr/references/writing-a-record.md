# Writing a record

The format the architecture suite parses, the sections every record has, and the voice the existing
records share. `docs/adr/0113-hand-the-domain-the-present-instant-never-a-clock.md` is a short,
complete model; read it before writing.

## Contents

1. The file and its heading
2. The header fields
3. The sections
4. The voice
5. A skeleton

## 1. The file and its heading

- **File:** `docs/adr/NNNN-a-sentence-in-the-imperative.md`. Four digits, the next number after the
  highest one present. Numbers are never reused.
- **The name is the decision, as an order:** `0003-apply-migrations-on-startup-in-development-only`,
  `0030-bring-the-fact-to-the-aggregate-not-the-decision-to-a-service`. Not a topic ("migrations"),
  not a question.
- **Heading:** `# NNNN — Title`, with an em dash between spaces. `AdrCatalog` reads it with a
  pattern, and a record without that line fails every rule that reads the catalog.
- The title says what the file name says, written as prose.

## 2. The header fields

Directly under the heading, as a list, in this order:

```markdown
- **Status:** Accepted
- **Amends:** [0003](0003-apply-migrations-on-startup-in-development-only.md)
- **Date:** 2026-12-16
```

- **Status** is one of `Proposed`, `Accepted`, `Superseded by NNNN` and `Deprecated`, which is
  followed by ` — ` and its reason. `docs/adr/README.md` defines them under Conventions: reread that
  section before choosing one. `EveryRecordsStatus_IsOneOfTheFour` refuses any other, `Implemented`
  and `Rejected` included, because a status says where the decision stands and the authoritative
  rule page says what is built. It may be followed by ` — ` and what later records did to the decision, or,
  after a supersession, by `:` and the reason in a clause. A new record is `Accepted` when it lands
  with its code and its rule, `Proposed` when it is put up for discussion first.
- **Amends** is present only when the record changes what an earlier one decided. It links each
  amended record by its file name, separated by commas.
- **Supersedes** is the same field for a record that replaces another whole.
- **Date** is the day of the decision, `YYYY-MM-DD`.
- A status never contains a `|`: the index repeats it in a table cell.

## 3. The sections

Every record has `## Context`, `## Decision` and `## Consequences`. Nearly all have
`## Alternatives considered`, and most have `## Verification`. Keep these names exactly.

**Context.** The situation that forces a choice, in facts a reader can check: what the code does
today, with the types named; what went wrong or what is about to. No decision yet. If the record
exists because something failed, the failure is quoted.

**Decision.** One sentence in bold that states the whole decision, then the points that make it
precise, each opening with its own bold sentence. Written in the present tense, as a rule: "A
domain behavior receives the instant as a parameter." Name the types and the members it binds.

**Consequences.** What becomes true, the costs included. A cost accepted on purpose is stated as
one, not softened. If something is deferred, say what and what would reopen it.

**Alternatives considered.** One paragraph per option that had a case: the option in bold, its
honest merit, then `Rejected:` and the reason. The option the code had before is always one of
them. An option nobody would have chosen is not an alternative.

**Verification.** The rule that defends the decision, by name, what it reads, and how it was made
to fail: "It was made to fail by comparing an occurrence's start with `DateTimeOffset.UtcNow` inside
`TrainingSession`." Write that sentence only after doing it. Where a test rather than a rule
carries the proof, name the test.

## 4. The voice

- Plain declarative sentences. No "we", no "should", no "it was felt that".
- Code is named, in backticks: types, members, rules, files. A reader should be able to search for
  every noun that matters.
- Numbers stated about the code are true on the day of the decision and are allowed to age: the
  counted-claim ledger deliberately leaves records out.
- A record explains the decision, not the work. No history of attempts unless an attempt is the
  reason an alternative lost.
- Refer to another record as `ADR 0030`, and link it where a reader would want to follow.
- American spelling. The suite reads every record.
- Length follows the decision. Most records fit on a screen or two.

## 5. A skeleton

```markdown
# NNNN — Say the decision as an order

- **Status:** Accepted
- **Date:** YYYY-MM-DD

## Context

What the code does today, and what forces a choice.

## Decision

**The whole decision in one sentence.**

- **The first point that makes it precise.** Where it applies, naming the types.
- **What it does not cover.** The boundary, and why it sits there.

## Consequences

- **What becomes true.**
- **What it costs.**

## Alternatives considered

**The option the code had before.** Its merit. Rejected: the reason.

**Another option with a case.** Its merit. Rejected: the reason.

## Verification

`TheRuleThatDefendsIt` reads what it reads. It was made to fail by breaking the thing it defends.
```
