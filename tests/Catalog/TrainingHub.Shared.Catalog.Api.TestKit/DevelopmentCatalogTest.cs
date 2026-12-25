using System.Net;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// <c>POST /DevelopmentCatalog</c>, on a host running in Development (ADR 0219).
/// </summary>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class DevelopmentCatalogTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    /// <summary>
    /// An anonymous request, adds that many trainers with one to four trainings, each time.
    /// </summary>
    [Fact]
    public async Task Generating_AsAnybody_AddsThatManyTrainersEachTime()
    {
        var client = Factory.CreateClient();

        var first = await client.PostAsJsonAsync("/DevelopmentCatalog", new { trainers = 3 });
        var second = await client.PostAsJsonAsync("/DevelopmentCatalog", new { trainers = 2 });

        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var scope = Factory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TrainingContext>();
        var trainers = await context.Trainers.AsNoTracking().ToListAsync();
        var trainings = await context.Trainings.AsNoTracking().ToListAsync();

        trainers.Should().HaveCount(5);
        trainings.Should().OnlyContain(training => training.Status == TrainingStatus.Published);
        var offers = trainers.Select(trainer => trainings.Count(training => training.TrainerId == trainer.Id));
        offers.Should().OnlyContain(count => count >= 1 && count <= 4);
    }

    /// <summary>
    /// A count outside the contract's bounds, is refused and adds nobody.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task Generating_ACountOutOfBounds_IsRefused(int count)
    {
        var client = Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/DevelopmentCatalog", new { trainers = count });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var scope = Factory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TrainingContext>();
        (await context.Trainers.CountAsync()).Should().Be(0);
    }
}
