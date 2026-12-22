using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GetAccommodations;

/// <summary>Reject an empty session before reading any request.</summary>
public sealed class GetAccommodationRequestsBySessionQueryValidator : AbstractValidator<GetAccommodationRequestsBySessionQuery>
{
    /// <summary>Validate the route identifier.</summary>
    public GetAccommodationRequestsBySessionQueryValidator()
    {
        RuleFor(item => item.TrainingSessionId).NotEmpty();
    }
}
