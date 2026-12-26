---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Update this published Feature, number 900. I changed two decisions today, December 26, 2026: a member
may save 5 sessions instead of 3, and nobody is reminded any more, so that rule goes away. I also add
one: a canceled session leaves the list by itself.

Show me the new body and tell me what else has to be reviewed. Its Tasks are #901 “Save and list
sessions” (criteria 1 to 3) and #902 “Remind a member of a saved session” (criterion 4), both open.

```markdown
A member who hesitates between sessions loses them. They will keep a short list.

## User stories

- As a **member**, I want to save a session, so that I find it again.

## What happens today

Nothing keeps a session for a member.

## Decisions of the owner

1. A member saves 3 sessions at most (December 1, 2026).

## Business rules

### <a id="br-01"></a>BR-01

A member may save up to 3 published sessions.

### <a id="br-02"></a>BR-02

Only the member reads their list.

### <a id="br-03"></a>BR-03

A member is reminded of a saved session the day before its enrollment closes.

## Acceptance criteria

1. **Given** a member with 2 saved sessions, **when** they save another, **then** it is in the list.
   [BR-01](#user-content-br-01)
2. **Given** a member with 3 saved sessions, **when** they save another, **then** it is refused and the
   list does not change. [BR-01](#user-content-br-01)
3. **Given** a list, **when** somebody else asks for it, **then** it is not found.
   [BR-02](#user-content-br-02)
4. **Given** a saved session whose enrollment closes tomorrow, **when** the reminders leave, **then**
   the member receives one email. [BR-03](#user-content-br-03)
```

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
