using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Prices as the tests ask for them.
/// </summary>
public static class Prices
{
    /// <summary>Four hundred and fifty euros excluding VAT, at the standard Belgian rate.</summary>
    public static readonly Price Standard = Price.Create(450m, 21).ShouldBeSuccess();
}
