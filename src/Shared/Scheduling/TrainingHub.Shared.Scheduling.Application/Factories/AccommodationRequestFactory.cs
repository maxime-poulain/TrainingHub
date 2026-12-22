using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// Builds an <see cref="AccommodationRequest"/> from what a participant sent, once for both stacks.
/// </summary>
public static class AccommodationRequestFactory
{
    /// <summary>
    /// Builds the request, or gathers what refuses it.
    /// </summary>
    /// <param name="needs">The names of the needs chosen.</param>
    /// <param name="consent">Whether the participant agreed to share them.</param>
    /// <param name="now">The present instant, when the consent is given.</param>
    /// <returns>The request, or every refusal once.</returns>
    public static Result<AccommodationRequest> Create(IReadOnlyCollection<string> needs, bool consent, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(needs);

        var errors = new ErrorCollection();
        var chosen = new List<AccommodationNeed>();
        AccommodationConsent? given = null;

        // Each name once: a list that repeats an unknown one is refused in one sentence.
        foreach (var name in needs.Distinct())
        {
            AccommodationNeed.Create(name).Switch(chosen.Add, refused =>
            {
                if (!errors.Any())
                {
                    errors.AddErrors(refused);
                }
            });
        }

        AccommodationConsent.Create(consent, now).Switch(value => given = value, errors.AddErrors);

        return errors.Any()
            ? Result<AccommodationRequest>.Failure(errors)
            : AccommodationRequest.Create(chosen, given!);
    }
}
