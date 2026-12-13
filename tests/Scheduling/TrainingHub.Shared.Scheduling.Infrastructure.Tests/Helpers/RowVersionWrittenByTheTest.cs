using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>
/// Lets the real model be created on SQLite, which has no <c>rowversion</c> to generate.
/// </summary>
/// <remarks>
/// SQL Server fills the column on every write. SQLite would refuse the insert of a required column
/// nobody writes, so here the row version stops being generated and keeps the empty value the
/// aggregate is born with. Nothing in this suite asserts on it: what a row version is for is
/// proven against SQL Server, by the integration suites.
/// </remarks>
internal sealed class RowVersionWrittenByTheTest(ModelCustomizerDependencies dependencies)
    : ModelCustomizer(dependencies)
{
    /// <inheritdoc />
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);

        ArgumentNullException.ThrowIfNull(modelBuilder);

        var rowVersions = modelBuilder.Model.GetEntityTypes()
            .Select(entity => entity.FindProperty("RowVersion"))
            .OfType<IMutableProperty>();

        foreach (var rowVersion in rowVersions)
        {
            rowVersion.ValueGenerated = ValueGenerated.Never;
        }
    }
}
