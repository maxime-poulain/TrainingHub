# Shared domain and persistence

- Choose the context before choosing a type. `Trainer` and `Training` belong to Catalog.
  `TrainingSession`, `TrainerCalendar`, `Enrollment` and `AttendanceSheet` belong to Scheduling.
  Keep context types out of the kernel. A caller's `UserId` and a trainer's `TrainerId` differ.
- Use typed IDs for identity. Give a business concept with its own constraints, equality or
  behavior an immutable value object, a private constructor and a factory returning `Result<T>`.
  For example, a session's price owns its VAT calculation. Avoid wrappers with no business meaning.
- Let the root protect its entities and collections. State-changing root behaviors return
  `Result` or `Task<Result>` even when they cannot currently refuse. A refusing factory returns
  `Result<T>`. An infallible aggregate factory returns the aggregate. Chain fallible changes with
  `Bind`. Check the state and pending events after a refusal.
- Pass the current instant into the domain. Ask a port for a fact and let the aggregate decide.
  For decisions spanning roots, inspect the existing domain services. For example, scheduling
  a day must also reserve the trainer's time. Test concurrent writers against the actual boundary.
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
