using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetParticipants;

/// <summary>
/// Refuses a <see cref="GetParticipantsByTrainingSessionIdQuery"/> whose identifier is empty.
/// </summary>
public sealed class GetParticipantsByTrainingSessionIdQueryValidator : AbstractValidator<GetParticipantsByTrainingSessionIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetParticipantsByTrainingSessionIdQueryValidator()
    {
        RuleFor(query => query.TrainingSessionId).NotEmpty();
    }
}
