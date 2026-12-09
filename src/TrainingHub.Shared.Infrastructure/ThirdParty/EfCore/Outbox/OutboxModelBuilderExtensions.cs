using Microsoft.EntityFrameworkCore;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

/// <summary>
/// Maps the outbox tables into the context that owns the unit of work.
/// </summary>
public static class OutboxModelBuilderExtensions
{
    /// <summary>
    /// Adds the envelope and the delivery ledger to the model being built.
    /// </summary>
    /// <remarks>
    /// The one way the outbox reaches a model. The context that commits the business change calls
    /// this from its <c>OnModelCreating</c>, so a fact is written by the same <c>SaveChanges</c> as
    /// the change that justified it (ADR 0002). Explicit on purpose: the mappings used to be found
    /// by an assembly scan, which holds only while the context and the outbox live in one assembly
    /// and fails without a word the day they do not — the two tables simply leave the model
    /// (ADR 0108).
    /// </remarks>
    /// <param name="modelBuilder">The model of the context that owns the unit of work.</param>
    /// <returns>The same builder, so the call chains.</returns>
    public static ModelBuilder ApplyOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        OutboxMessageConfiguration.Configure(modelBuilder.Entity<OutboxMessage>());
        OutboxMessageConsumerConfiguration.Configure(modelBuilder.Entity<OutboxMessageConsumer>());

        return modelBuilder;
    }
}
