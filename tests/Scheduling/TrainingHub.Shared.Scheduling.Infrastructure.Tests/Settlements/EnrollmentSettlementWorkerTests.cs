using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Settlements;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Settlements;

/// <summary>
/// The loop of the worker that settles closed enrollments: it survives everything except the host's
/// shutdown (MIN-10, ADR 0121).
/// </summary>
/// <remarks>
/// The first question a batch asks is where these tests time out or wait. What a batch settles is
/// proven in <see cref="EnrollmentSettlementTests"/>.
/// </remarks>
public sealed class EnrollmentSettlementWorkerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly CapturedLog<EnrollmentSettlementWorker> _log = new();

    /// <summary>
    /// A poll that times out, while the host runs, is logged and retried.
    /// </summary>
    [Fact]
    public async Task APollThatTimesOut_WhileTheHostRuns_IsLoggedAndRetried()
    {
        var polledAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var polls = 0;
        await using var services = Services(_ =>
        {
            if (Interlocked.Increment(ref polls) == 2)
            {
                polledAgain.SetResult();
            }

            throw new TaskCanceledException("the database did not answer in time");
        });
        using var worker = Worker(services);

        await worker.StartAsync(CancellationToken.None);
        var pollAgain = () => polledAgain.Task.WaitAsync(Patience);

        await pollAgain.Should().NotThrowAsync("a timeout is not a shutdown, so the next tick polls again");
        await worker.StopAsync(CancellationToken.None);
        var errors = _log.Lines.Where(line => line.Level == LogLevel.Error).ToList();
        errors.Should().NotBeEmpty().And.OnlyContain(line => line.Message == "Settling the closed enrollments failed; the next poll retries.");
        errors.Select(line => line.Exception).Should().AllBeOfType<TaskCanceledException>();
    }

    /// <summary>
    /// Stopping the host during a poll, ends the worker, without an error.
    /// </summary>
    [Fact]
    public async Task StoppingTheHost_DuringAPoll_EndsTheWorker_WithoutAnError()
    {
        var polling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var services = Services(async stopping =>
        {
            polling.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, stopping);
        });
        using var worker = Worker(services);

        await worker.StartAsync(CancellationToken.None);
        await polling.Task.WaitAsync(Patience);
        await worker.StopAsync(CancellationToken.None).WaitAsync(Patience);

        worker.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        _log.Lines.Should().BeEmpty("a shutdown is the one cancellation nobody has to hear about");
    }

    private EnrollmentSettlementWorker Worker(ServiceProvider services)
        => new(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new EnrollmentSettlementOptions { PollInterval = TimeSpan.FromMilliseconds(10) }),
            TimeProvider.System,
            _log);

    private static ServiceProvider Services(Func<CancellationToken, Task> poll)
    {
        var sessions = new Mock<ITrainingSessionRepository>();
        sessions
            .Setup(repository => repository.GetWithExpiredOffersAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(async (DateTimeOffset _, int _, CancellationToken stopping) =>
            {
                await poll(stopping);
                return [];
            });

        sessions
            .Setup(repository => repository.GetOpeningToWaitingMembersAsync(It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var makeUps = new Mock<IMakeUpRepository>();
        makeUps
            .Setup(repository => repository.GetHostsOfLapsedProposalsAsync(It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        return new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddScoped(_ => sessions.Object)
            .AddScoped(_ => Mock.Of<ITrainerCalendarRepository>())
            .AddScoped(_ => Mock.Of<ISchedulingUnitOfWork>())
            .AddScoped(_ => makeUps.Object)
            .AddScoped<MakeUpSettlement>()
            .AddScoped<EnrollmentSettlement>()
            .AddScoped(_ => Mock.Of<IEnrollmentRepository>())
            .AddScoped(_ => Mock.Of<IParticipantVerification>())
            .AddScoped(_ => Mock.Of<ITrainerIdentityQuery>())
            .AddScoped<WaitingPrioritySettlement>()
            .BuildServiceProvider(validateScopes: true);
    }
}
