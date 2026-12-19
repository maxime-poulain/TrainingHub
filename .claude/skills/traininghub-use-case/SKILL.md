---
name: traininghub-use-case
description: Implement or review a TrainingHub use case in both classic DDD with Application Services and DDD with CQRS. Use for service methods, commands, queries, HTTP operations and behavior parity.
---
# Deliver the same business operation twice

Apply Railway Oriented Programming in both stacks. A public business action that would
return `void` or a bare `Task` returns `Result` or `Task<Result>` even if it always succeeds.
Private and protected helpers may return `void`.
Use `Result<T>` for a business value or a collection of errors. Propagate the result or
consume it with `Match`, `MatchAsync` or `Switch`. Use `Bind` for a subsequent change.
An event-only operation is still a change. Save only after the whole chain succeeds.

1. Locate its functional ID, context, actor, ownership rule and closest sibling in each stack.
   Read ADRs 0048, 0129 and 0130 and the relevant sections of `.claude/references/engineering.md`.
   For a new rule, use traininghub-domain. Keep the decision in the shared domain.
2. Write down the observable outcomes before editing. Include success, refusal, missing resource,
   competing write and the expected effects. Check which outcomes actually apply.
   Both stacks share Scheduling's `OwnTrainingSessionChange`, `EnrollmentChange` and
   `AttendanceChange` workflows. Check these before repeating load, ownership and save logic.
   Opening an attendance sheet by occurrence returns 204 even on a repeat. Only the domain needs
   to generate the sheet ID.
3. **Classic DDD (`src/DDD`).** Follow the verb on the Application Service. Create, Enroll
   and Plan return `Result<Guid>`.
   The identifier comes from the domain. A planned occurrence has its own ID even though the session is its root.
   Other mutations return `Result`. Pass a request to the service and read back with a retrieval
   method if needed. Keep asynchronous signatures consistent with the neighboring service.
4. **DDD with CQRS (`src/DDDWithCqrs`).** For a 201 response, put the new ID on the command.
   Commands return `Result`.
   Include a validator for every command, even an empty one, and for queries with rejectable input.
   Reject empty identifiers and use `Current` for caller-scoped
   messages without an ID. Build messages in `HttpToApplicationMappings`. Every query returns
   a DTO or a list or page of DTOs. Reject aggregates and domain entities even inside a DTO.
   Compare the answer declared by `IQuery<T>` in Application with the handler in Infrastructure.
5. Check ownership before mutation. Translate failures at the boundary. Verify both operations
   expose the same route, statuses, problem codes, version semantics and response shape.
   Keep the shared TestKit's Scheduling assertions in JSON to preserve context boundaries.
6. Cover both paths using traininghub-verification. Regenerate clients if the API changed.

For a review, trace both paths without editing. Check the same request against the two
controllers, including the status, body, Location or ETag, and the absence of a commit on
refusal. For a read, compare visibility, ordering and pagination. Report missing evidence
separately from differences demonstrated in the code or by a failing test.

## Worked example: planning an occurrence and reading its session

| Step | Classic DDD | DDD with CQRS |
|---|---|---|
| Plan | `TrainingSessionApplicationService.PlanOccurrenceAsync` generates the occurrence ID and returns it on success. | `PlanTrainingOccurrenceCommand` carries the ID. The controller keeps it before dispatch. |
| Read | The controller calls `GetByIdAsync` on the same Application Service. | The controller dispatches `GetTrainingSessionByIdQuery`. Its handler projects the session without tracking. |

The read contract is `IQuery<TrainingSessionDto?>`. Its handler scopes the read to the
trainer and projects with `TrainingSessionProjections.ToDtoExpression` before materialization.
Returning `TrainingSession` and mapping it later in the controller breaks the query contract.

Both writes call `TrainingSessionPlanningDomainService.ScheduleOccurrence` to coordinate the
session and the trainer's calendar. On success both controllers return 201 with the occurrence
ID in the body and the session URL in the Location header. Test a calendar conflict on both paths.
