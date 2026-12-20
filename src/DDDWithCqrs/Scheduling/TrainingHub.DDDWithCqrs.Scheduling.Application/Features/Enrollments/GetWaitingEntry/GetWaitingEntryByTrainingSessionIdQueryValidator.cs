using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingEntry;

/// <summary>Requires nonempty route identifiers.</summary>
public sealed class GetWaitingEntryByTrainingSessionIdQueryValidator : AbstractValidator<GetWaitingEntryByTrainingSessionIdQuery>
{
    /// <summary>Declares identifier rules.</summary>
    public GetWaitingEntryByTrainingSessionIdQueryValidator()
    {
        RuleFor(request => request.TrainingSessionId).NotEmpty();
    }
}
