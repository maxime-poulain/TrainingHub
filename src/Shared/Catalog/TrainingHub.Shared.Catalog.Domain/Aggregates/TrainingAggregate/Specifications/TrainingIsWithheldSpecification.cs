using TrainingHub.Shared.Common.Specifications;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

namespace TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.Specifications;

/// <summary>
/// A training is under an administrative withholding that only the administration can lift.
/// </summary>
/// <remarks>
/// Withholding refuses publication, withdrawal, deletion and transfer by the owner (ADR 0052,
/// ADR 0151). The same rule identifies withheld trainings for participants, without their reasons
/// (ADR 0187). Editing and erasure with the trainer remain permitted.
/// </remarks>
public sealed class TrainingIsWithheldSpecification : Specification<Training>
{
    /// <summary>
    /// The shared, immutable rule; its in-memory predicate is compiled only once.
    /// </summary>
    public static readonly TrainingIsWithheldSpecification Instance = new();

    private TrainingIsWithheldSpecification()
        : base(training => training.Status == TrainingStatus.Withheld)
    {
    }
}
