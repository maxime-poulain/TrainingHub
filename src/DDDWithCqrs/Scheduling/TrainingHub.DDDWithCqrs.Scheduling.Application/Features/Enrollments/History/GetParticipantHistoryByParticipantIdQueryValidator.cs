using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;

/// <summary>Requires a participant identifier.</summary>
public sealed class GetParticipantHistoryByParticipantIdQueryValidator : AbstractValidator<GetParticipantHistoryByParticipantIdQuery>
{
    /// <summary>Defines the identifier constraint.</summary>
    public GetParticipantHistoryByParticipantIdQueryValidator()
    {
        RuleFor(query => query.ParticipantId).NotEmpty();
    }
}
