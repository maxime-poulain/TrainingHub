---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Write the Feature issue. A participant who is ill can be withdrawn by the administration after the
first class has started.

What exists: a participant withdraws on their own until the first occurrence starts. That is
[ENR-10](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/functional/scheduling-rules.md#8-enrollment-and-withdrawal), and it does not change. After the start, nobody can withdraw them.

What I decided: only an administrator does it, and the seat is given back.
What I am only considering: accepting it up to 24 hours after the start of the first class.
What I do not know: who may read the medical certificate. We cannot start before that is settled.

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
