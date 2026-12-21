---
name: traininghub-use-case
description: Implement or review a TrainingHub use case in both classic DDD with Application Services and DDD with CQRS. Use for service methods, commands, queries, HTTP operations and behavior parity.
---

# Deliver the same business operation twice

A use case is one decision in the shared domain and two ways of organizing the work around it.
The contract of each stack, with the architecture rule that holds it, is in the "Use cases, in
both stacks" and "HTTP boundary" sections of `.claude/references/engineering.md`. This skill is
the order of work across both stacks and the comparison that closes it.

## The method

1. **Locate the operation.** Find its functional ID, context, actor, ownership rule and closest
   sibling in each stack. Read ADRs 0048, 0129 and 0130 and those two sections. A new or changed
   rule is written in the shared domain first, with traininghub-domain.
2. **Write down the observable outcomes before editing**: success, refusal, missing resource,
   competing write and the effects of each. Keep the ones that actually apply.
3. **Look for a shared workflow before writing load, ownership and save logic.** Scheduling's
   `OwnTrainingSessionChange`, `EnrollmentChange` and `AttendanceChange` serve both stacks.
4. **Classic DDD (`src/DDD`).** Add the method to the Application Service beside its closest
   neighbor, with that neighbor's asynchronous signature. Build its request in
   `HttpToApplicationMappings` and call it from the controller, which reads back what it changed
   when the response carries it.
5. **DDD with CQRS (`src/DDDWithCqrs`).** Add the message, its validator and its handler in the
   folder of the use case. Build the message in `HttpToApplicationMappings` and dispatch it from
   the controller. For a query, compare the answer `IQuery<T>` declares in Application with what
   its handler returns in Infrastructure.
6. **Compare the two hosts.** Send both the same request, somebody else's resource included, and
   verify the same route, statuses, problem codes, version semantics and response shape. Keep
   the shared TestKit's Scheduling assertions in JSON to preserve context boundaries.
7. **Prove both paths** with traininghub-verification, and regenerate the clients if the API
   changed.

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
So does a DTO that holds the session. `EveryQueryHandler_AnswersWithADto` reads the name of the
answer and not its members, so only a review catches that one.

Both writes call `TrainingSessionPlanningDomainService.PlanOccurrence` to coordinate the
session and the trainer's calendar. On success both controllers return 201 with the occurrence
ID in the body and the session URL in the Location header. Test a calendar conflict on both paths.
