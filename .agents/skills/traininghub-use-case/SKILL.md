---
name: traininghub-use-case
description: Add or review the same TrainingHub operation in classic DDD Application Services and CQRS commands and queries, including HTTP parity.
---

Trace both entry points. Every CQRS query returns DTOs only. Reject aggregates even
inside a DTO, page or list. Follow each `Result` or `Result<T>` through `Bind`, `Match`,
`MatchAsync` or `Switch`. Compare responses and verify that a refusal prevents a save.

Read and follow the [shared instructions](../../../.claude/skills/traininghub-use-case/SKILL.md) in this checkout.
Resolve their relative references from the shared file's directory.
