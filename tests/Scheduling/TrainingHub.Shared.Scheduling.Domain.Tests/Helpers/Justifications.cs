using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Written reasons for a disciplinary decision, as the tests ask for them.
/// </summary>
public static class Justifications
{
    /// <summary>A justification the domain accepts.</summary>
    public static DisciplinaryJustification Of(string text) => DisciplinaryJustification.Create(text).ShouldBeSuccess();
}
