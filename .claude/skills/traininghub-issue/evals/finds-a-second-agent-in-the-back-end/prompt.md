---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Write the Feature issue. I want as many agents as possible on it, as long as they do not step on each
other.

A participant can ask their trainer one question about a session, of 500 characters at most, from the
session page. The trainer answers it once, from the same page. The participant receives one email when
the answer is there. Today participants write from their own mailbox.

The contract is agreed: `PUT /TrainingSession/{id}/question` takes `{ "text": "..." }` and answers 204
or 400, `PUT /TrainingSession/{id}/question/{questionId}/answer` does the same, and `GET` on the first
address answers the questions the caller may read. The fact `QuestionAnswered` carries the session, the
question and the participant. Questions and answers share one new table.

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
