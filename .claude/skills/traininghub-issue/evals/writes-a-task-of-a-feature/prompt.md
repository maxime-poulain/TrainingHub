---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Write Task #901, “Save and list sessions”, of the Feature below, number 900. It is the API in both
stacks. The page is Task #902, for another agent. The contract is agreed: `PUT /SavedSession/{id}`
answers 204, or 400 when the list is full, and `GET /SavedSession` answers the list. One thing came up
while I read the code: nothing says whether a canceled session stays in the list.

```markdown
A member who hesitates between sessions loses them. They will keep a short list.

**Status:** Ready since December 1, 2026 · **Context:** [Scheduling](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/strategic-design/bounded-contexts.md#context--scheduling)

## User stories

- As a **member**, I want to save a session, so that I find it again.

## What happens today

Nothing keeps a session for a member.

## Business rules

### <a id="br-01"></a>BR-01

A member may save up to 5 published sessions.

### <a id="br-02"></a>BR-02

Only the member reads their list.

## Acceptance criteria

1. **Given** a member with 4 saved sessions, **when** they save another, **then** it is in the list.
   [BR-01](#user-content-br-01)
2. **Given** a member with 5 saved sessions, **when** they save another, **then** it is refused and the
   list does not change. [BR-01](#user-content-br-01)
3. **Given** a list, **when** somebody else asks for it, **then** it is not found.
   [BR-02](#user-content-br-02)
```

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
