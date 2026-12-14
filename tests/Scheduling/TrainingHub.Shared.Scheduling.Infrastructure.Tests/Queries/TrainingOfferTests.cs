using AwesomeAssertions;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// The adapter through which a session asks the Catalog whether its training is on offer
/// (ADR 0119).
/// </summary>
public sealed class TrainingOfferTests
{
    /// <summary>The session's identifier is the one the Catalog is asked about, and its answer is the answer.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsOnOfferAsync_AsksTheCatalogAboutTheSameTraining_AndAnswersWhatItSays(bool onOffer)
    {
        var trainingId = TrainingId.Generate();
        var catalog = new Catalog(onOffer);

        var answer = await new TrainingOffer(catalog).IsOnOfferAsync(trainingId);

        answer.Should().Be(onOffer);
        catalog.Asked.Should().Equal(trainingId.Value);
    }

    private sealed class Catalog(bool onOffer) : ITrainingOfferQuery
    {
        public List<Guid> Asked { get; } = [];

        public Task<bool> IsOnOfferAsync(Guid trainingId, CancellationToken cancellationToken = default)
        {
            Asked.Add(trainingId);

            return Task.FromResult(onOffer);
        }
    }
}
