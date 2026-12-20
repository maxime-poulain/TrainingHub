using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;

/// <summary>Requires a participant identifier.</summary>
public sealed class GetDisciplineCasesByParticipantIdQueryValidator : AbstractValidator<GetDisciplineCasesByParticipantIdQuery>
{
    /// <summary>Defines the identifier constraint.</summary>
    public GetDisciplineCasesByParticipantIdQueryValidator()
    {
        RuleFor(query => query.ParticipantId).NotEmpty();
    }
}
