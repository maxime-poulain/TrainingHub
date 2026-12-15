using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.OfferedSessions.GetByTrainingId;

/// <summary>
/// Refuses a <see cref="GetOfferedSessionsByTrainingIdQuery"/> whose training is empty.
/// </summary>
public sealed class GetOfferedSessionsByTrainingIdQueryValidator : AbstractValidator<GetOfferedSessionsByTrainingIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetOfferedSessionsByTrainingIdQueryValidator()
    {
        RuleFor(query => query.TrainingId).NotEmpty();
    }
}
