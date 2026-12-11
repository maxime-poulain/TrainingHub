using FluentValidation;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Application.Features.Trainings.GetByStatus;

/// <summary>
/// Checks <see cref="GetTrainingsByStatusQuery"/> before any handler sees it.
/// </summary>
/// <remarks>
/// The status only, for the reason its sibling gives: the boundary refuses an unknown name for a
/// caller arriving over HTTP, and this rule refuses it for anything that reaches
/// <c>IQueryDispatcher</c> by another road, where <c>TrainingStatus.FromName</c> would throw
/// instead (ADR 0046).
/// <para>
/// The names come from <see cref="TrainingStatus.GetStatuses"/> rather than being listed here — the
/// third state arrived in #98, and this file would already have been wrong (ADR 0041).
/// </para>
/// </remarks>
public sealed class GetTrainingsByStatusQueryValidator : AbstractValidator<GetTrainingsByStatusQuery>
{
    /// <summary>
    /// Builds the rules.
    /// </summary>
    public GetTrainingsByStatusQueryValidator()
    {
        RuleFor(query => query.Status)
            .Must(BeAKnownStatus)
            .WithMessage("No training status answers to that name.");
    }

    private static bool BeAKnownStatus(string? status) =>
        string.IsNullOrWhiteSpace(status)
        || TrainingStatus.GetStatuses().Any(known => known.Name.Equals(status, StringComparison.Ordinal));
}
