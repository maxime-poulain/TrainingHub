using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>The local inputs both application styles use for preview and confirmation.</summary>
public static class OccurrenceMappings
{
    /// <summary>Reads the preview parameters after contract validation.</summary>
    public static OccurrencePreviewRequest ToApplicationRequest(this OccurrencePreviewHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new OccurrencePreviewRequest(request.Day.GetValueOrDefault(), request.StartsAt.GetValueOrDefault(),
            request.EndsAt.GetValueOrDefault(), request.Count.GetValueOrDefault(), request.Pattern);
    }

    /// <summary>Preserves the review order of the trainer's selected dates.</summary>
    public static OccurrenceSelectionRequest ToApplicationRequest(this AddTrainingOccurrencesHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new OccurrenceSelectionRequest([.. request.Occurrences.Select(item => new TrainingOccurrencePlanningRequest
        {
            Day = item.Day.GetValueOrDefault(),
            StartsAt = item.StartsAt.GetValueOrDefault(),
            EndsAt = item.EndsAt.GetValueOrDefault()
        })]);
    }

    /// <summary>Publishes the preview without naming any conflicting occurrence.</summary>
    public static OccurrencePreviewHttpResponse ToHttp(this OccurrencePreviewDto preview)
    {
        ArgumentNullException.ThrowIfNull(preview);

        return new OccurrencePreviewHttpResponse
        {
            Occurrences = [.. preview.Occurrences.Select(item => new OccurrencePreviewItemHttpResponse
            {
                Day = item.Day,
                Occupied = item.Occupied
            })]
        };
    }
}
