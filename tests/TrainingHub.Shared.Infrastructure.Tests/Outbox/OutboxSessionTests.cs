using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// The table a session's claim is written against, read from the context's own model.
/// </summary>
/// <remarks>
/// Against the SQL Server provider, which is the one the claim is written for, and which builds a
/// model and delimits a name without ever opening the connection it was given. Each bounded context
/// maps the outbox under its own schema (ADR 0132), so the name the claim reads is the property
/// worth holding: a claim against the default schema from Scheduling's worker would drain the
/// Catalog's table twice and Scheduling's never.
/// </remarks>
public sealed class OutboxSessionTests
{
    private const string NeverOpened = "Server=unused;Database=unused;Integrated Security=true";

    /// <summary>A context mapping the outbox under the schema it is given, as Scheduling's does.</summary>
    private sealed class SchemaContext(string? schema)
        : DbContext(new DbContextOptionsBuilder().UseSqlServer(NeverOpened).Options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (schema is not null)
            {
                modelBuilder.HasDefaultSchema(schema);
            }

            modelBuilder.ApplyOutbox();
        }

        // One model per schema, not one per type: the cache would otherwise answer the first
        // schema it saw to every instance.
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.ReplaceService<IModelCacheKeyFactory, SchemaKeyFactory>();

        public string? Schema => schema;
    }

    private sealed class SchemaKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) =>
            (context.GetType(), (context as SchemaContext)?.Schema, designTime);
    }

    /// <summary>A context that maps no outbox at all.</summary>
    private sealed class NoOutboxContext()
        : DbContext(new DbContextOptionsBuilder().UseSqlServer(NeverOpened).Options);

    /// <summary>
    /// The message table, in the default schema, is the bare delimited name.
    /// </summary>
    [Fact]
    public void TheMessageTable_InTheDefaultSchema_IsTheBareDelimitedName()
    {
        using var context = new SchemaContext(schema: null);

        new OutboxSession(context).MessageTable.Should().Be("[OutboxMessage]");
    }

    /// <summary>
    /// The message table, in a context's own schema, is qualified by that schema.
    /// </summary>
    [Fact]
    public void TheMessageTable_InAContextsOwnSchema_IsQualifiedByIt()
    {
        using var context = new SchemaContext("scheduling");

        new OutboxSession(context).MessageTable.Should().Be(
            "[scheduling].[OutboxMessage]",
            "the worker of a context's outbox claims that context's rows and no other's");
    }

    /// <summary>
    /// The message table, of a context that maps no outbox, is refused with the remedy.
    /// </summary>
    [Fact]
    public void TheMessageTable_OfAContextThatMapsNoOutbox_IsRefusedWithTheRemedy()
    {
        using var context = new NoOutboxContext();

        var read = () => new OutboxSession(context).MessageTable;

        read.Should().Throw<InvalidOperationException>().WithMessage("*ApplyOutbox()*");
    }
}
