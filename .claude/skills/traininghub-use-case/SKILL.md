---
name: traininghub-use-case
description: Implements or reviews one TrainingHub business operation in both application stacks, meaning a classic DDD Application Service method and a CQRS command or query with its handler and validator, and the two HTTP endpoints that expose them. Use when adding or changing an endpoint, a service method, a command, a query, a validator, a controller action or an HttpToApplicationMappings entry; when checking that both hosts answer the same statuses, Location, ETag and problem codes; when deciding what a creation or a read returns; or when reviewing whether a refusal prevents a save.
---

# Deliver the same business operation twice

TrainingHub teaches DDD by implementing every use case in two stacks over one shared domain. The
business decision lives in the domain. The two stacks differ only in how they orchestrate it, and
both must expose the same HTTP behavior.

## The two contracts

| | Classic DDD (`src/DDD`) | DDD with CQRS (`src/DDDWithCqrs`) |
|---|---|---|
| Write | Controller calls an Application Service method | `HttpToApplicationMappings` builds a command; its handler lives in Application |
| Creation (`Create`, `Enroll`, `Plan`) | Answers `Result<Guid>`, the ID the domain minted | The command carries the new ID and answers a bare `Result` |
| Other writes | Answer a bare `Result` | Answer a bare `Result` |
| Read | A retrieval method asks a repository a named question and maps to a DTO or page | A query handler in Infrastructure projects to a DTO, a list or a page of DTOs |
| Validation | Application request types and the domain | A validator beside every command, even an empty one, and beside queries with input to refuse |

Both stacks apply Railway Oriented Programming. Each `Result` is returned or handled with `Bind`,
`Match`, `MatchAsync` or `Switch`, and nothing is saved unless the whole chain succeeds (ADR 0129,
ADR 0130). The domain side of that rule belongs to the `traininghub-domain` skill.

## Workflow

Copy this checklist and tick it as you go:

```
Use case:
- [ ] 1. Rule, actor, context, ownership and both neighbors found
- [ ] 2. Observable outcomes written down before editing
- [ ] 3. Classic DDD path written
- [ ] 4. CQRS path written
- [ ] 5. HTTP parity checked on both hosts
- [ ] 6. Tests on both paths, clients regenerated if the API changed
- [ ] 7. Verification loop green
```

1. **Locate the rule.** Follow the [documentation conventions](../../../docs/conventions/README.md)
   from chapter 06 to the official rule and chapter 13 scenarios where available. For both
   stacks, identify the actor, the context, the
   ownership rule and the closest existing operation in each stack. Read ADRs 0048, 0129 and 0130
   and `references/http-parity.md` in full, with the "Use cases, in both stacks" and "HTTP boundary"
   sections of `.claude/references/engineering.md`, for a question or a review as much as for a
   change.
   A new business rule goes to the shared domain first, through `traininghub-domain`.
2. **Write the outcomes down** before editing: success, each refusal, a missing or foreign resource,
   a stale version and a competing write, with the status, body and effects of each. Keep only the
   outcomes that actually apply.
3. **Classic DDD.** Follow the verb on the Application Service. The identifier of a creation comes from
   the domain, as `TrainingOccurrenceId.Generate` does for a planned occurrence whose root is the
   session. Pass an application request where needed, and let the controller read back through a
   retrieval method when the response needs the updated representation.
4. **CQRS.** Put the new ID on the command for a 201. Refuse every empty identifier in the validator
   (ADR 0046). Say `Current` in the name of a message scoped by its caller that carries no identifier
   (ADR 0086). Name a query for what it retrieves and its criterion, such as
   `GetTrainingsByStatusQuery` (ADR 0081). Compare the answer declared by `IQuery<T>` in Application
   with the handler in Infrastructure. Neither may expose an aggregate or a domain entity, even as a
   member of a DTO, a list or a page.
5. **Check parity.** Decide ownership before loading the change, and answer somebody else's resource as
   not found (ADR 0122, ADR 0152). Reuse Scheduling's shared workflows `OwnTrainingSessionChange`,
   `EnrollmentChange` and `AttendanceChange` before repeating load, ownership and save logic. Both
   hosts must expose the same route, statuses, problem codes, version semantics and response shape.
   Check each point of `references/http-parity.md`.
6. **Test both paths.** Test the Application Service and the CQRS handler separately, and put the HTTP
   scenario in `tests/Catalog/TrainingHub.Shared.Catalog.Api.TestKit` so both hosts run it. Assert
   Scheduling payloads there as JSON to preserve context boundaries. After an API change, run
   `./scripts/generate-clients.sh` and never edit the generated clients by hand.

## Verification loop

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental
dotnet test TrainingHub.slnx -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
# With Docker, the HTTP scenarios on both hosts:
dotnet test tests/Catalog/TrainingHub.DDD.Catalog.Api.IntegrationTests -c Release --no-build
dotnet test tests/Catalog/TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests -c Release --no-build
```

When something fails, fix it and rerun only what failed. `BothHosts_PublishTheSameOperations`,
`EveryCommand_AnswersWithABareResult`, `EveryQueryHandler_AnswersWithADto` and
`EveryLayeredUseCase_AnswersWhatItsVerbSays` run in the architecture suite. Report evidence with the
`traininghub-verification` skill.

## Done when

- [ ] The business decision lives in the shared domain, and neither stack duplicates it.
- [ ] Classic creations answer `Result<Guid>` and other writes a bare `Result`.
- [ ] Every CQRS command answers a bare `Result` and has a validator that refuses empty identifiers.
- [ ] Every query answers DTOs only. The DTO members were inspected, because
      `EveryQueryHandler_AnswersWithADto` checks the declared type, not what the DTO holds.
- [ ] A refusal never reaches a save, in either stack.
- [ ] Ownership is decided before the change, and a foreign resource answers 404.
- [ ] Both hosts answer the same statuses, Location, ETag and problem codes, proven by one TestKit
      scenario that both integration suites ran.
- [ ] Clients regenerated after an API change.

## Review mode

Trace both paths without editing. Send the same request to both controllers in your head and compare
the status, body, Location or ETag, and the absence of a commit on refusal. For a read, compare
visibility, ordering and pagination. Separate differences shown by code or a failing test from
evidence that is only missing.

## Worked example: planning an occurrence and reading its session

| Step | Classic DDD | DDD with CQRS |
|---|---|---|
| Plan | `TrainingSessionApplicationService.PlanOccurrenceAsync` generates the occurrence ID and returns it on success. | `PlanTrainingOccurrenceCommand` carries the ID. The controller keeps it before dispatch. |
| Read | The controller calls `GetByIdAsync` on the same Application Service. | The controller dispatches `GetTrainingSessionByIdQuery`. Its handler projects the session without tracking. |

The read contract is `IQuery<TrainingSessionDto?>`. Its handler scopes the read to the trainer and
projects with `TrainingSessionProjections.ToDtoExpression` before materialization. Returning
`TrainingSession` and mapping it later in the controller breaks the query contract, and so does
wrapping the aggregate in a new DTO.

Both writes call `TrainingSessionPlanningDomainService.PlanOccurrence` to coordinate the session and
the trainer's calendar, so a calendar conflict refuses the change before anything is saved. On success
both controllers return 201 with the occurrence ID in the body and the session URL in the Location
header. Test a calendar conflict on both paths.
