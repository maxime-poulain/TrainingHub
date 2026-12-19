# DDD with CQRS

Use the [classic Application Service](../DDD/AGENTS.md) to check the business outcome.
Keep command and query paths distinct.

- Build messages in `HttpToApplicationMappings`. Place a validator beside **every command**,
  even an empty one. `ValidationPipelineBehavior` refuses a command without a validator.
  Add validators to queries with rejectable input. Check every ID for emptiness. Use `Current` when the caller supplies the
  scope through identity and the message carries no identifier.
- Commands answer a bare `Result`. When creation returns 201, the command carries the ID
  and the controller keeps it for the response. For example, `PlanTrainingOccurrenceCommand` carries the occurrence ID.
  Opening an attendance sheet is idempotent by occurrence and returns 204. The domain
  generates the sheet ID when needed.
  Command handlers in Application use repositories and save only after domain success.
- In Application, every `IQuery<T>` declares a DTO, a list of DTOs or a page of DTOs.
  Allow a nullable answer when absence has meaning. Never return an aggregate or domain
  entity, even inside a DTO or collection. For example, `GetTrainingSessionByIdQuery`
  declares `IQuery<TrainingSessionDto?>`. Preserve the same answer in its handler.
  Check `EveryQueryHandler_AnswersWithADto` and inspect the DTO members for domain objects.
- Query handlers in Infrastructure read the owning context, scope the query to the caller
  where required and project only the requested data. Keep reads free of mutations. Page over
  the same total order as the service. For example, `GetOfferedSessionsByTrainingIdQueryHandler`
  supplies one instant to `OfferedFor` (ADR 0128). Use a query to read back the current representation.
- Use the existing dispatcher and pipeline for validation and telemetry. Verify both handlers
  and run the same HTTP scenarios as the classic host.
