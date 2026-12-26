---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

You are building Task #901 of this Feature, number 900. Two things came up, and the owner has not been
asked about either:

- Nothing says what a member who already has 5 saved sessions sees when one of them is canceled. The
  code would keep it in the list.
- The plan gives the generated client to #902. That does not work: #901 changes the API, so it has to
  regenerate the client. Both agents agree that #901 owns it.

What do you change in issue #900, and what do you say to the owner? Show me the text of each.

```markdown
A member who hesitates between sessions loses them. They will keep a short list.

**Status:** Ready since December 1, 2026 · **Context:** [Scheduling](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/strategic-design/bounded-contexts.md#context--scheduling)

## User stories

- As a **member**, I want to save a session, so that I find it again.

## What happens today

Nothing keeps a session for a member.

## Business rules

### <a id="br-01"></a>BR-01

A member may save up to 5 published sessions, and only they read their list.

## Acceptance criteria

1. **Given** a member with 4 saved sessions, **when** they save another, **then** it is in the list.
   [BR-01](#user-content-br-01)
2. **Given** a member with 5 saved sessions, **when** they save another, **then** it is refused and the
   list does not change. [BR-01](#user-content-br-01)

## Task breakdown and parallel work

**Can start together:** Both Tasks, on the agreed examples.

| Task | Deliverable and boundaries | Can start when | Independent check |
|---|---|---|---|
| #901 Save and list sessions | The API in both stacks. No screen. | No prerequisite | A sixth session is refused. [BR-01](#user-content-br-01) |
| #902 Show the saved sessions | The page, the button and the generated client. | No prerequisite, on the agreed examples | The list appears. [BR-01](#user-content-br-01) |

**Integration:** #901 merges first, then #902 runs criteria 1 and 2 on the real API.
```

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
