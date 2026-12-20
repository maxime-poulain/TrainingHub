using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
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
        typeof(LayeredHistory).BaseType.Should().Be(typeof(ApiControllerBase));
        typeof(CqrsHistory).BaseType.Should().Be(typeof(ApiControllerBase));

        typeof(EnrolledParticipantHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("ParticipantId", "Firstname", "Lastname");
        typeof(ParticipantHistoryEntryHttpResponse).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo(
                "ParticipantFirstname", "ParticipantLastname", "TrainerFirstname", "TrainerLastname",
                "TrainingTitle", "RecordedAt", "Score", "IsProvisional", "Comment", "Motives",
                "RefusalMotive", "RefusalExplanation");
    }
}
