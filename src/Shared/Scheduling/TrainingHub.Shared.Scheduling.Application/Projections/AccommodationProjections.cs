using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// Who reads the accommodation requests of a session, and for which classes, once for both stacks.
/// </summary>
/// <remarks>
/// The one door out of the enrollment for a need: the responsible trainer for every class, a
/// replacement for the classes they teach, the administration for all of them, and only while a
/// class is not over (ENR-87, ADR 0202).
/// </remarks>
public static class AccommodationProjections
{
    /// <summary>
    /// Whether a caller answers for a class of a published session. Anybody else is told nothing,
    /// not even that the session has requests.
    /// </summary>
    /// <param name="session">The session, or <see langword="null"/> when there is none.</param>
    /// <param name="trainer">The calling trainer, or <see langword="null"/> for the administration.</param>
    /// <returns><see langword="true"/> for its responsible trainer, a replacement and the administration.</returns>
    public static bool MayRead(TrainingSession? session, TrainerId? trainer)
        => session is not null && session.Status == TrainingSessionStatus.Published
            && session.Occurrences.Any(day => AnswersFor(session, day, trainer));

    /// <summary>
    /// Reads one page of the requests that still have something to arrange for the caller, the
    /// oldest first, with names looked up for that page alone.
    /// </summary>
    /// <param name="session">The session, already found readable by the caller.</param>
    /// <param name="enrollments">Its confirmed enrollments that hold a request.</param>
    /// <param name="trainer">The calling trainer, or <see langword="null"/> for the administration.</param>
    /// <param name="accounts">Where names are found.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    public static async Task<PagedResult<AccommodationRequestDto>> RequestsAsync(
        TrainingSession session, IReadOnlyList<Enrollment> enrollments, TrainerId? trainer, IAccountNameStore accounts,
        DateTimeOffset now, PageRequest paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enrollments);
        ArgumentNullException.ThrowIfNull(accounts);

        var days = session.Occurrences.Where(day => AnswersFor(session, day, trainer)).OrderBy(day => day.Schedule.StartsAt)
            .ThenBy(day => day.Id.Value).ToList();
        var page = new StreamingPage<(Enrollment Enrollment, AccommodationRequest Request, List<AccommodatedOccurrenceDto> Classes)>(paging);
        foreach (var (enrollment, request) in Open(enrollments).OrderBy(item => item.Request.Consent.GivenAt)
                     .ThenBy(item => item.Enrollment.Id.Value))
        {
            var classes = days.Where(day => Concerns(enrollment, day, now)).Select(day => new AccommodatedOccurrenceDto(
                day.Id.Value, day.Schedule.StartsAt, day.Schedule.EndsAt, day.AwaitsNewDate,
                enrollment.SeatHeldOn(day.Id)!.Name, MustBeCheckedAgain(enrollment, request, day))).ToList();
            if (classes.Count > 0)
            {
                page.Include((enrollment, request, classes));
            }
        }

        var result = page.ToPagedResult();
        var names = await accounts.FindManyAsync([.. result.Items.Select(item => item.Enrollment.Participant.Value)], cancellationToken);

        return result.Map(item =>
        {
            var name = names.GetValueOrDefault(item.Enrollment.Participant.Value);

            return new AccommodationRequestDto(item.Enrollment.Id.Value, name?.Firstname, name?.Lastname,
                [.. item.Request.Needs.Select(need => need.Name)], item.Request.Consent.GivenAt, item.Classes);
        });
    }

    /// <summary>
    /// How many requests one class still has to honor, and how many of them were made before its
    /// place last changed. The numbers name no need and nobody.
    /// </summary>
    /// <param name="day">The class.</param>
    /// <param name="enrollments">Enrollments of its session, whatever they hold.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The two numbers, zero once the class is over.</returns>
    public static (int Requests, int ToCheckAgain) CountFor(
        TrainingOccurrence day, IEnumerable<Enrollment> enrollments, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(enrollments);

        var open = Open(enrollments).Where(item => Concerns(item.Enrollment, day, now)).ToList();

        return (open.Count, open.Count(item => MustBeCheckedAgain(item.Enrollment, item.Request, day)));
    }

    private static bool AnswersFor(TrainingSession session, TrainingOccurrence day, TrainerId? trainer)
        => trainer is null || session.TrainerId == trainer || day.ReplacementTrainerId == trainer;

    // Nobody arranges anything for a class the participant is not expected at: declined, or missed
    // on break. An early return shows the request again for the classes given back (ADR 0199).
    private static bool Concerns(Enrollment enrollment, TrainingOccurrence day, DateTimeOffset now)
        => AccommodationRequest.MayConcern(day, now) && enrollment.SeatExpectedOn(day.Id) is not null;

    // Somebody who follows the class remotely comes to no room.
    private static bool MustBeCheckedAgain(Enrollment enrollment, AccommodationRequest request, TrainingOccurrence day)
        => enrollment.SeatHeldOn(day.Id) == DeliveryChoice.Onsite && request.PrecedesAMoveOf(day);

    private static IEnumerable<(Enrollment Enrollment, AccommodationRequest Request)> Open(IEnumerable<Enrollment> enrollments)
        => from enrollment in enrollments
           where enrollment.Status == EnrollmentStatus.Confirmed && enrollment.AccommodationRequest is not null
           select (enrollment, enrollment.AccommodationRequest);
}
