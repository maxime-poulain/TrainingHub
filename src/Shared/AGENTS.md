# Shared domain and persistence

- Choose the context before choosing a type. `Trainer` and `Training` belong to Catalog.
  `TrainingSession`, `TrainerCalendar`, `Enrollment` and `AttendanceSheet` belong to Scheduling.
  Keep context types out of the kernel. A caller's `UserId` and a trainer's `TrainerId` differ.
- Use typed IDs for identity. Give a business concept with its own constraints, equality or
  behavior an immutable value object, a private constructor and a factory returning `Result<T>`.
  For example, a session's price owns its VAT calculation. Avoid wrappers with no business meaning.
- Every public business method returns `Result` for an action or `Result<T>` for a value or
  errors. Wrap asynchronous answers in `Task`. Even a public method that only raises an
  event returns `Result.Success()`, as in `Trainer.MarkForDeletion`.
- `private` and `protected` helpers may return `void`, including the protected `AddDomainEvent`.
  Preserve the additional ADR 0130 check on `internal` mutations of aggregate roots.
  Keep entity changes behind their root.
- Propagate or handle each result. Use `Bind` for the next change, `Match` or `MatchAsync`
  for a returned answer and `Switch` for effects. Check state and pending events after a refusal.
- An aggregate or entity factory receives value objects that the application layer has already
  built, and returns the object directly when it has no rule of its own, as `Trainer.Create` does.
  It returns `Result<T>` only for a rule valid arguments can still break, as `Training.CreateAsync`
  does for a full catalog (ADR 0130). `OccurrenceOutcome.Given`, `SessionCancellation.ByTheSystem`
  and `AttendanceEntry.Begin` also return values directly.
- Pass the current instant into the domain. Ask a port for a fact and let the aggregate decide.
  For decisions spanning roots, inspect the existing domain services. For example, scheduling
  a day must also reserve the trainer's time. Test concurrent writers against the actual boundary.
  For time-based rules, distinguish the business deadline from the instant a worker observes it.
  Check a withdrawal, erasure or reschedule between those instants.
- Keep local domain reactions inside the transaction. Only the use case commits. Stage integration
  facts in the owning context's outbox. Keep confidential notes out of messages. Cross-context
  questions go through neutral ports. Keep queries and foreign keys inside their own schemas.

## EF Core

Use `TrainingContext` and `IUnitOfWork` for Catalog, `SchedulingDbContext` and
`ISchedulingUnitOfWork` for Scheduling. Generate migrations for the changed context alone.
Convert scalars, flatten flat values with `ComplexProperty` and map flat value collections with
`ComplexCollection` in JSON. Rebuild nested documents from private storage shapes through
domain factories. Avoid `OwnsOne`, `OwnsMany` and constructors added for EF Core.
Prove a round trip through separate contexts, including absent optional values.
