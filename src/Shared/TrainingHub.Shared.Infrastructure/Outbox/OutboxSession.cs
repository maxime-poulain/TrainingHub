using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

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
/// to name without knowing the context (ADR 0109).
/// </remarks>
/// <param name="context">The session that maps the outbox tables.</param>
public sealed class OutboxSession(DbContext context)
{
    /// <summary>
    /// The session that maps the outbox tables.
    /// </summary>
    public DbContext Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>
    /// The envelope table of this session's outbox, schema-qualified and delimited for the one
    /// statement written in SQL rather than LINQ: the claim.
    /// </summary>
    /// <remarks>
    /// Read from the model rather than written down: each bounded context maps the outbox under its
    /// own schema (ADR 0132), so the Catalog's table is <c>[OutboxMessage]</c> in the default schema
    /// and Scheduling's <c>[scheduling].[OutboxMessage]</c>. The name comes from the context's own
    /// mapping and the provider delimits it; nothing a caller sends ever reaches it.
    /// </remarks>
    public string MessageTable
    {
        get
        {
            var envelope = Context.Model.FindEntityType(typeof(OutboxMessage))
                ?? throw new InvalidOperationException(
                    $"The context '{Context.GetType().Name}' does not map the outbox; its model must call ApplyOutbox().");

            return Context.GetService<ISqlGenerationHelper>()
                .DelimitIdentifier(envelope.GetTableName()!, envelope.GetSchema());
        }
    }
}
