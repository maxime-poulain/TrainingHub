using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// A context that hosts the outbox and nothing else.
/// </summary>
/// <remarks>
/// The outbox is shared machinery: it works over whichever context calls
/// <see cref="OutboxModelBuilderExtensions.ApplyOutbox"/>, and no outbox class may name the module
/// whose context that is in production. Testing it over this one rather than over the catalog's is
/// what holds that claim — a publisher or an operator surface that needed a trainer table to work
/// would fail here first (ADR 0108).
/// </remarks>
/// <param name="options">The options the test built.</param>
public sealed class OutboxOnlyContext(DbContextOptions<OutboxOnlyContext> options) : DbContext(options)
{
    /// <summary>
    /// Maps the outbox tables, by the one call that can.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyOutbox();
}
