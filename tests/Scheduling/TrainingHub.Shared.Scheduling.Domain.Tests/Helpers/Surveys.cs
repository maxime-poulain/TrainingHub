using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>The answers and the attendance a survey is judged on.</summary>
public static class Surveys
{
    /// <summary>What a participant says of one subject.</summary>
    public static SubjectReview Review(int stars, string? comment = null) => SubjectReview.Create(stars, comment).ShouldBeSuccess();

    /// <summary>An answer the survey admits, with one rating for the trainer and one for the training.</summary>
    public static FeedbackAnswer Answered(FeedbackSurvey survey, Enrollment enrollment, IReadOnlyCollection<AttendanceSheet> sheets,
        DateTimeOffset now, int trainerStars = 5, int trainingStars = 3, string? comment = null, string? trainingComment = null)
        => FeedbackAnswer.Give(survey, enrollment, sheets, Review(trainerStars, comment), Review(trainingStars, trainingComment), [], now).ShouldBeSuccess();

    /// <summary>
    /// The answer an administrator removed because somebody reported its comment on the trainer, after the ones already removed.
    /// </summary>
    public static RemovedAnswer Removed(FeedbackAnswer answer, DateTimeOffset now, params RemovedAnswer[] earlier)
    {
        answer.ReportComment(answer.TrainerCommentId, ReportGround.Insulting, now).ShouldBeSuccess();
        return RemovedAnswer.Replace(answer, answer.Reports.Single().Id, earlier, UserId.Generate(), now).ShouldBeSuccess();
    }

    /// <summary>The sheet of one class, attested as given, where every enrollment expected there has the same mark.</summary>
    public static AttendanceSheet GivenClass(TrainingSession session, int day, AttendanceMark mark, params Enrollment[] enrollments)
    {
        var occurrence = session.Occurrences.OrderBy(planned => planned.FirstStart).ElementAt(day);
        var sheet = AttendanceSheet.Open(session, occurrence.Id, enrollments, occurrence.Schedule.StartsAt).ShouldBeSuccess();
        foreach (var enrollmentId in sheet.Entries.Select(entry => entry.EnrollmentId).ToArray())
        {
            sheet.RecordMark(enrollmentId, mark, UserId.Generate(), occurrence.Schedule.StartsAt).ShouldBeSuccess();
        }

        sheet.Close(occurrence.Schedule.EndsAt).ShouldBeSuccess();
        return sheet;
    }

    /// <summary>Every class of the session was given, so it can become completed.</summary>
    public static void Complete(TrainingSession session)
        => session.Complete([.. session.Occurrences.Select(occurrence => occurrence.Id)]).ShouldBeSuccess();

    /// <summary>An approved break over some classes in a row, back at the one after them (ADR 0199).</summary>
    public static void TakeBreak(TrainingSession session, Enrollment enrollment, params int[] missed)
    {
        var shown = session.Occurrences.OrderBy(planned => planned.FirstStart)
            .Select(planned => BreakOccurrence.Create(planned.Id, planned.Schedule.StartsAt).ShouldBeSuccess())
            .ToArray();
        EnrollmentDomainService.RequestBreak(
            session, enrollment, [.. missed.Select(day => shown[day])], shown[missed.Max() + 1], Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.DecideBreak(
            session, enrollment, session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();
    }

    /// <summary>An on-site seat taken by a verified member.</summary>
    public static Enrollment Enroll(TrainingSession session, UserId? participant = null)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), participant ?? UserId.Generate(), null,
                Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects.DeliveryChoice.Onsite,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();
}
