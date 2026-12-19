---
name: traininghub-use-case
description: Implement or review a TrainingHub use case in both classic DDD with Application Services and DDD with CQRS. Use for service methods, commands, queries, HTTP operations and behavior parity.
---
# Deliver the same business operation twice

1. Locate its functional ID, context, actor, ownership rule and closest sibling in each stack.
   Read ADRs 0048, 0129 and 0130 and the relevant sections of .claude/references/engineering.md.
   For a new rule, use traininghub-domain. Keep the decision in the shared domain.
2. Write down the observable outcomes before editing. Include success, refusal, missing resource,
   competing write and the expected effects. Check which outcomes actually apply.
3. **Classic DDD (`src/DDD`).** Follow the verb on the Application Service. Create, Enroll
   and Plan return `Result<Guid>`.
   The identifier comes from the domain. A planned occurrence has its own ID even though the session is its root.
   Other mutations return Result. Pass a request to the service and read back with a retrieval
   method if needed. Keep asynchronous signatures consistent with the neighboring service.
4. **DDD with CQRS (`src/DDDWithCqrs`).** Put the new identifier on the creation command.
   Commands return `Result`.
   Keep the validator beside the message, reject empty identifiers and use Current for caller-scoped
   messages without an ID. Build messages in HttpToApplicationMappings. Queries project DTOs.
5. Check ownership before mutation. Translate failures at the boundary. Verify both operations
   expose the same route, statuses, problem codes, version semantics and response shape.
   Keep the shared TestKit's Scheduling assertions in JSON to preserve context boundaries.
6. Cover both paths using traininghub-verification. Regenerate clients if the API changed.

## Worked example: planning an occurrence and reading its session

| Step | Classic DDD | DDD with CQRS |
|---|---|---|
| Plan | `TrainingSessionApplicationService.PlanOccurrenceAsync` generates the occurrence ID and returns it on success. | `PlanTrainingOccurrenceCommand` carries the ID. The controller keeps it before dispatch. |
| Read | The controller calls `GetByIdAsync` on the same Application Service. | The controller dispatches `GetTrainingSessionByIdQuery`. Its handler projects the session without tracking. |

Both writes call `TrainingSessionPlanningDomainService.ScheduleOccurrence` to coordinate the
session and the trainer's calendar. On success both controllers return 201 with the occurrence
ID in the body and the session URL in the Location header. Test a calendar conflict on both paths.
