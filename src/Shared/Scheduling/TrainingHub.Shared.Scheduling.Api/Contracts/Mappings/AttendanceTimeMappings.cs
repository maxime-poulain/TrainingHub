using TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Keep the distinction between an unknown break list and a confirmed empty list.</summary>
public static class AttendanceTimeMappings
{
    /// <summary>Pass the observations and their expected revision to Scheduling.</summary>
    public static AttendanceTimeRequest ToTimeRequest(this AttendanceTimeHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AttendanceTimeRequest
        {
            ExpectedRevision = request.ExpectedRevision,
            Visits = request.Visits.ConvertAll(Map),
            Breaks = request.Breaks?.ConvertAll(Map),
            ActualEnd = request.ActualEnd
        };
    }

    /// <summary>Keep the justification on the administrative path.</summary>
    public static CorrectAttendanceTimeRequest ToTimeRequest(this CorrectAttendanceTimeHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CorrectAttendanceTimeRequest { Time = request.Time.ToTimeRequest(), Reason = request.Reason };
    }

    private static AttendanceIntervalRequest Map(AttendanceIntervalHttpRequest interval)
        => new() { From = interval?.From, Until = interval?.Until };
}
