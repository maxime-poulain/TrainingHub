using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;

/// <summary>Requires a participant identifier.</summary>
public sealed class GetAttendanceMarksByParticipantIdQueryValidator : AbstractValidator<GetAttendanceMarksByParticipantIdQuery>
{
    /// <summary>Defines the identifier constraint.</summary>
    public GetAttendanceMarksByParticipantIdQueryValidator()
    {
        RuleFor(query => query.ParticipantId).NotEmpty();
    }
}
