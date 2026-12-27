using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using Xunit;
using CqrsHistory = TrainingHub.DDDWithCqrs.Scheduling.Api.Controller.ParticipantHistoryController;
using LayeredHistory = TrainingHub.DDD.Scheduling.Api.Controller.ParticipantHistoryController;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>What one trainer can learn from another trainer's sessions (ADR 0171).</summary>
public sealed class ParticipantHistoryRules
{
    /// <summary>Keep both reads on the trainer surface and expose only the agreed fields.</summary>
    [Fact]
    [ArchitectureRule("0171", "participant history is a trainer read with no contact details or attendance records")]
    public void ParticipantHistoryExposesOnlyTheAgreedFieldsToTrainers()
    {
        foreach (var controller in new[] { typeof(LayeredHistory), typeof(CqrsHistory) })
        {
            controller.BaseType.Should().Be(typeof(ApiControllerBase));
            controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Select(attribute => attribute.Policy)
                .Should().BeEquivalentTo(TrainerPolicy.Name, MemberPolicy.Name);
            (controller.GetCustomAttribute<ResponseCacheAttribute>()?.NoStore).Should().BeTrue();
        }

        typeof(EnrolledParticipantHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("ParticipantId", "Firstname", "Lastname");
        typeof(ParticipantHistoryEntryHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo(
                "ParticipantFirstname", "ParticipantLastname", "TrainerFirstname", "TrainerLastname",
                "TrainingTitle", "RecordedAt", "Score", "IsProvisional", "Comment", "Motives",
                "RefusalMotive", "RefusalExplanation", "IsExclusion");
    }

    /// <summary>The refusal is an active trainer action. Its explanation stays off the member surface.</summary>
    [Fact]
    [ArchitectureRule("0147", "only active trainers refuse and the participant notice never carries a motive")]
    public void ARefusalKeepsItsMotiveOffTheMemberSurface()
    {
        foreach (var history in new[] { typeof(LayeredHistory), typeof(CqrsHistory) })
        {
            var controller = history.Assembly.GetType($"{history.Namespace}.TrainingSessionController", throwOnError: true)!;
            var action = controller.GetMethod("RefuseEnrollmentAsync")!;
            action.GetCustomAttributes<AuthorizeAttribute>().Select(attribute => attribute.Policy)
                .Should().BeEquivalentTo(ActiveTrainerPolicy.Name, MemberPolicy.Name);
        }

        typeof(EnrollmentRefusedIntegrationEvent).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("EnrollmentId", "TrainingSessionId", "TrainingId", "TrainerId", "ParticipantId");
        typeof(EnrollmentHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("Id", "TrainingSessionId", "Seat", "SeatChanges", "AgreedPrice", "AgreedTitle", "ConfirmedPrerequisites", "PrerequisitesConfirmedAt", "FullRefundDue", "WithdrawalRefund", "PartialRefundDue", "RefundPending", "EnrolledAt",
                "ReconfirmationScheduleId", "Reconfirmed", "CanTransfer", "IncomingTransferId", "OutgoingTransferId",
                "Status", "IsActive", "AwaitsNewDates", "ParticipationBreak", "MakeUps", "MakeUpOpportunities", "CanRequestBreak", "CanReturnFromBreak", "CanLeave", "LeftAt", "WithdrawnAt", "CanceledAt", "RefusedAt", "RefusedByTrainerId",
                "ExcludedAt", "ExclusionRefundDue", "CanPayExclusionRefund", "SignatureDeadline", "Session", "Statement", "Participation", "AttendanceReviews",
                "Accommodations", "Feedback");
        typeof(FeedbackInvitationHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("ClosesAt", "Answered", "Removed", "CanComment", "SuspendedUntil");
        typeof(AttendanceReceiptHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("TrainingOccurrenceId", "StartsAt", "CurrentMark", "RequestedMark",
                "RequestedAt", "ReviewedAt", "Accepted", "Appeal", "CanRequest");
        typeof(EnrollmentParticipationSummaryHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("Present", "Late", "Absent", "MadeUp", "Unknown", "Undelivered", "OnBreak", "Pending", "Interrupted", "AttendedMinutes");
        typeof(AttendanceStatementHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("ParticipantName", "TrainingTitle", "IssuedAt", "Revision", "Occurrences");
        typeof(AttestedOccurrenceHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("StartsAt", "Mark", "AttendedMinutes");

        // ATT-32 exposes a nullable count alone. Private evidence must stay on the sheet.
        typeof(EnrollmentParticipationSummaryHttpResponse).GetProperty("AttendedMinutes")!.PropertyType
            .Should().Be(typeof(int?));
        typeof(AttestedOccurrenceHttpResponse).GetProperty("AttendedMinutes")!.PropertyType
            .Should().Be(typeof(int?));
    }
}
