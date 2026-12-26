---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Can I publish this Task? Tell me what is wrong with its references. It belongs to Feature #910, which
defines BR-01 to BR-03. Another Feature, #920, also defines BR-01.

```markdown
A trainer sees who left. This Task adds the list to the roster page, for Feature #910.

## User stories

- As a **trainer**, I want to see who left, so that I stop waiting for them.

## Business rules

BR-01 applies.

### <a id="br-04"></a>BR-04

The list shows the latest departure first. It never reopens a withdrawal
([ENR-11](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/functional/scheduling-rules.md#waiting-list)).

## Acceptance criteria

1. **Given** two departures, **when** the trainer opens the page, **then** the latest comes first.
   [BR-04](#user-content-br-04)
2. **Given** nobody left, **when** the trainer opens the page, **then** the list says so.
   [BR-05](#user-content-br-05)

## Quality checks

[Definition of Done](<verified-done-url>)
```

I opened that file on `master`. It holds these two sections, with these rows among others:

```text
### 8. Enrollment and withdrawal
| ENR-10 | A participant may withdraw of their own accord until the first occurrence starts
| ENR-11 | Once the first occurrence has started, the participant can no longer withdraw

#### Waiting list
| WAI-01 | A member may explicitly join the list for an onsite seat
```

Publish nothing.
