---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Write the Feature issue. Two agents will build it and I want to save time.

A trainer can write a private note on a session. Only they read it, it holds 1,000 characters at
most, and saving again replaces it. Today a session has no note.

The contract is agreed: `PUT /TrainingSession/{id}/note` takes `{ "text": "..." }`, answers 204, 400
above 1,000 characters and 404 for somebody else's session. `GET` on the same address answers the
text or 204. The screen is a new panel on the session page. No screen or API code exists yet.

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
