using Microsoft.EntityFrameworkCore;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <summary>
/// The EF Core session the outbox reads and writes through.
/// </summary>
/// <remarks>
/// The outbox is shared machinery, and the table it keeps lives in the database of whichever module
/// owns the unit of work — so nothing here may name that module's <see cref="DbContext"/> type. This
/// handle is the seam: the module that owns the context registers it with
/// <c>AddOutbox&lt;TContext&gt;</c>, and it resolves the very instance the request's unit of work
/// saves through, which is what keeps a fact and the change that justified it one atomic commit
/// (ADR 0002). A class rather than a generic parameter on every outbox type, because the health
/// probe that counts poison messages is activated by the framework from a type it has to be able
/// to name without knowing the context (ADR 0108).
/// </remarks>
/// <param name="context">The session that maps the outbox tables.</param>
public sealed class OutboxSession(DbContext context)
{
    /// <summary>
    /// The session that maps the outbox tables.
    /// </summary>
    public DbContext Context { get; } = context ?? throw new ArgumentNullException(nameof(context));
}
