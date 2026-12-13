namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>
/// The unit of work of a Scheduling use case: the one point where what its repositories staged is
/// written.
/// </summary>
/// <remarks>
/// The contract is the kernel's <see cref="IUnitOfWork"/>, and the type is Scheduling's own. Each
/// bounded context writes through a session of its own, so a host that serves two of them holds
/// two units of work, and the bare <see cref="IUnitOfWork"/> could not say which one a use case
/// means. Asking for this type is how a Scheduling use case says it commits sessions and
/// calendars, and nothing of another context (ADR 0114).
/// </remarks>
public interface ISchedulingUnitOfWork : IUnitOfWork;
