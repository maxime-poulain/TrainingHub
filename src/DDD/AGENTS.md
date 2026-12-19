# Classic DDD with Application Services

Start with the service interface and the closest method in the same context. Follow ADR 0129.

- Translate the HTTP contract to an application request. Call the Application Service directly.
  Keep command and query dispatch in the [CQRS implementation](../DDDWithCqrs/AGENTS.md).
  Both stacks dispatch domain events and deliver integration events.
- On a write, check ownership, load the required aggregates, pass one instant to time-sensitive
  behaviors and handle every result. Save through the owning unit of work only on success.
- `Create`, `Enroll` and `Plan` return `Result<Guid>`, wrapped in `Task` for asynchronous methods.
  For example, `PlanOccurrenceAsync` returns the occurrence ID even though the session is its root.
  Other writes return a bare `Result` inside the asynchronous wrapper.
- For reads, ask the repository a named question and map to the application DTO. Check the
  business order before paging. Public offers use `OfferedFor` (ADR 0128). When a response
  needs the updated representation and ETag, the controller reads it back through the service.
- Compare the paired CQRS endpoint for statuses, Location, version checks, refusal codes and
  observable effects. Cover the service directly and the HTTP contract through the shared TestKit.
