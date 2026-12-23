using TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Translates make-ups between the HTTP contracts and the application layer, for both hosts (ADR 0200).</summary>
public static class MakeUpMappings
{
    /// <summary>Maps what a participant asks for.</summary>
    public static MakeUpRequest ToApplicationRequest(this RequestMakeUpHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new MakeUpRequest(request.EnrollmentId, request.TrainingOccurrenceId, request.WishedClass?.ToApplicationRequest());
    }

    /// <summary>Maps one class.</summary>
    public static MakeUpClassRequest ToApplicationRequest(this MakeUpClassHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new MakeUpClassRequest(request.TrainingSessionId, request.TrainingOccurrenceId);
    }

    /// <summary>Maps what a participant confirms.</summary>
    public static MakeUpConfirmationRequest ToApplicationRequest(this ConfirmMakeUpHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new MakeUpConfirmationRequest(request.ExpectedStart, request.Seat, request.TravelAcknowledgment);
    }

    /// <summary>Maps one page of classes.</summary>
    public static List<MakeUpClassHttpResponse> ToHttp(this IEnumerable<MakeUpClassDto> classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return [.. classes.Select(ToHttp)];
    }

    /// <summary>Maps one page of what a trainer has to answer.</summary>
    public static List<MakeUpRequestHttpResponse> ToHttp(this IEnumerable<MakeUpRequestDto> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        return [.. requests.Select(request => new MakeUpRequestHttpResponse
        {
            Id = request.Id,
            TrainingId = request.TrainingId,
            TrainingTitle = request.TrainingTitle,
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            Status = request.Status,
            MissedStart = request.MissedStart,
            MissedNumber = request.MissedNumber,
            RequestedAt = request.RequestedAt,
            ClosesAt = request.ClosesAt,
            ConfirmBy = request.ConfirmBy,
            Class = request.Class is null ? null : ToHttp(request.Class),
            Reopened = request.Reopened,
            Seat = request.Seat,
            ProposalsLeft = request.ProposalsLeft
        })];
    }

    /// <summary>Maps the make-ups of an enrollment.</summary>
    public static List<MakeUpHttpResponse> ToHttp(this IEnumerable<MakeUpDto> makeUps)
    {
        ArgumentNullException.ThrowIfNull(makeUps);
        return [.. makeUps.Select(makeUp => new MakeUpHttpResponse
        {
            Id = makeUp.Id,
            MissedOccurrenceId = makeUp.MissedOccurrenceId,
            Status = makeUp.Status,
            RequestedAt = makeUp.RequestedAt,
            ClosesAt = makeUp.ClosesAt,
            ConfirmBy = makeUp.ConfirmBy,
            Class = makeUp.Class is null ? null : ToHttp(makeUp.Class),
            Reopened = makeUp.Reopened,
            Seat = makeUp.Seat,
            ProposalsLeft = makeUp.ProposalsLeft,
            Access = makeUp.Access?.ToHttp(),
            Attended = makeUp.Attended,
            CanCancel = makeUp.CanCancel
        })];
    }

    private static MakeUpClassHttpResponse ToHttp(MakeUpClassDto day) => new()
    {
        TrainingSessionId = day.TrainingSessionId,
        TrainingOccurrenceId = day.TrainingOccurrenceId,
        StartsAt = day.StartsAt,
        EndsAt = day.EndsAt,
        Mode = day.Mode,
        City = day.City,
        AwaitsNewDate = day.AwaitsNewDate
    };
}
