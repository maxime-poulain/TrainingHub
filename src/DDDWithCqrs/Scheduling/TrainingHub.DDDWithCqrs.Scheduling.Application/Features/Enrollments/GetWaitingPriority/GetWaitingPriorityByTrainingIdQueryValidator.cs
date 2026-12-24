using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingPriority;

/// <summary>Requires a nonempty training.</summary>
public sealed class GetWaitingPriorityByTrainingIdQueryValidator : AbstractValidator<GetWaitingPriorityByTrainingIdQuery>
{
    /// <summary>Declares the identifier rule.</summary>
    public GetWaitingPriorityByTrainingIdQueryValidator()
    {
        RuleFor(request => request.TrainingId).NotEmpty();
    }
}
