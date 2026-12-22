using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>
/// Lets the real model be created and queried on SQLite, which has neither a <c>rowversion</c> to
/// generate nor a way to compare two <see cref="DateTimeOffset"/> values.
/// </summary>
/// <remarks>
/// <para>
/// SQL Server fills the row version on every write. SQLite would refuse the insert of a required
/// column nobody writes, so here the row version stops being generated and keeps the empty value
/// the aggregate is born with. Nothing in this suite asserts on it: what a row version is for is
/// proven against SQL Server, by the integration suites.
/// </para>
/// <para>
/// SQLite stores a <see cref="DateTimeOffset"/> as text and cannot order or compare it, so a
/// question such as which enrollments have closed would not translate at all. Every instant the
/// model maps, complex properties included, is stored here as a sortable number instead, the
/// conversion EF Core documents for SQLite. SQL Server keeps its own type; this changes what the
/// test database holds, never what the production one does.
/// </para>
/// </remarks>
internal sealed class SchedulingModelOnSqlite(ModelCustomizerDependencies dependencies)
    : ModelCustomizer(dependencies)
{
    /// <inheritdoc />
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);

        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (entity.FindProperty("RowVersion") is { } rowVersion)
            {
                rowVersion.ValueGenerated = ValueGenerated.Never;
            }

            ConvertInstants(entity.GetProperties(), entity.GetComplexProperties());
        }
    }

    private static void ConvertInstants(
        IEnumerable<IMutableProperty> properties,
        IEnumerable<IMutableComplexProperty> complexProperties)
    {
        var instants = properties.Where(property =>
            (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(DateTimeOffset)
            && property.GetValueConverter() is null);

        foreach (var instant in instants)
        {
            instant.SetValueConverter(new DateTimeOffsetToBinaryConverter());
        }

        foreach (var complexProperty in complexProperties)
        {
            if (complexProperty.IsCollection)
            {
                continue;
            }

            ConvertInstants(complexProperty.ComplexType.GetProperties(), complexProperty.ComplexType.GetComplexProperties());
        }
    }
}
