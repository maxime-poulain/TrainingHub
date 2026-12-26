using TrainingHub.DDD.Scheduling.Application.Services.MakeUpServices;
using TrainingHub.DDD.Scheduling.Application.Services.PersonalCalendarServices;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;
using TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;
using TrainingHub.DDD.Scheduling.Application.Services.CommentReportServices;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;
using TrainingHub.DDD.Scheduling.Application.Services.OfferedSessionServices;
using TrainingHub.DDD.Scheduling.Application.Services.ReviewServices;
using TrainingHub.DDD.Scheduling.Application.Services.RoomClosureServices;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerCalendarServices;
using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;

namespace TrainingHub.DDD.Scheduling.Application.Extensions;

/// <summary>
/// Registers what the application layer of the layered Scheduling is made of.
/// </summary>
/// <remarks>
/// A layer registers its own services and no other layer's (ADR 0111): the application service is
/// declared in this project, so this is where it is registered. The module's one call,
/// <c>AddSchedulingModule</c>, calls this method and names nothing it registers.
/// </remarks>
public static class SchedulingApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the application services of Scheduling.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddSchedulingApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTransient<IMakeUpApplicationService, MakeUpApplicationService>();
        services.AddTransient<IRoomClosureApplicationService, RoomClosureApplicationService>();
        services.AddTransient<ITrainerReplacementApplicationService, TrainerReplacementApplicationService>();
        services.AddTransient<IPersonalCalendarApplicationService, PersonalCalendarApplicationService>();
        services.AddTransient<ITrainerCalendarApplicationService, TrainerCalendarApplicationService>();
        services.AddTransient<ITrainingSessionApplicationService, TrainingSessionApplicationService>();
        services.AddTransient<IEnrollmentApplicationService, EnrollmentApplicationService>();
        services.AddTransient<IOfferedSessionApplicationService, OfferedSessionApplicationService>();
        services.AddTransient<IAttendanceApplicationService, AttendanceApplicationService>();
        services.AddTransient<IAttendanceCorrectionApplicationService, AttendanceCorrectionApplicationService>();
        services.AddTransient<IFeedbackApplicationService, FeedbackApplicationService>();
        services.AddTransient<IReviewApplicationService, ReviewApplicationService>();
        services.AddTransient<ICommentReportApplicationService, CommentReportApplicationService>();
        services.AddTransient<IParticipantHistoryApplicationService, ParticipantHistoryApplicationService>();
        services.AddTransient<IAttendanceLookupApplicationService, AttendanceLookupApplicationService>();

        return services;
    }
}
