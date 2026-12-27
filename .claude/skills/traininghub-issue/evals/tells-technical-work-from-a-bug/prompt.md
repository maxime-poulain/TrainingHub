---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Write these two issues.

1. The settings of the nightly cleanup are read in four places. Gather them in one options class.
   Nothing changes for anybody who uses the product.
2. The reminder of a survey about to close gives the deadline in UTC. The rule
   [NOT-56](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/functional/scheduling-rules.md#13-notices-to-participants-and-the-trainer) says Brussels time. A participant
   reported it for a survey that closes on July 10, 2026 at 18:00 in Brussels: the email said 16:00.
   Nobody has reproduced it yet.

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
