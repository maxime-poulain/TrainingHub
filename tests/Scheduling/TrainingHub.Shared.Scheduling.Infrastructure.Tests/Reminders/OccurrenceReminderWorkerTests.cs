using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Reminders;

/// <summary>
/// The loop of the worker that stages reminders: it survives everything except the host's shutdown,
/// whichever of the four steps of a poll is under way (NOT-26, ADR 0140, ADR 0197, ADR 0221).
/// </summary>
/// <remarks>
/// The question each step asks first is where these tests time out or wait. What a step stages is
/// proven beside its batch.
/// </remarks>
public sealed class OccurrenceReminderWorkerTests
{
    private const string Reminders = "reminders";
    private const string Invitations = "invitations";
    private const string PostponedClasses = "postponed classes";
    private const string ClosingSurveys = "closing surveys";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly CapturedLog<OccurrenceReminderWorker> _log = new();
    private readonly ConcurrentQueue<string> _asked = new();

    /// <summary>
    /// A step that times out, while the host runs, is logged, and the other steps and the next poll
    /// still run.
    /// </summary>
    /// <param name="timedOut">The step that times out at every poll.</param>
    /// <param name="message">What the log says of it.</param>
    [Theory]
    [InlineData(Reminders, "Staging the occurrence reminders failed; the next poll retries.")]
    [InlineData(Invitations, "Staging reconfirmation invitations failed. The next poll retries.")]
    [InlineData(PostponedClasses, "Following up on the classes without a new date failed. The next poll retries.")]
    [InlineData(ClosingSurveys, "Staging the survey reminders failed. The next poll retries.")]
    public async Task AStepThatTimesOut_WhileTheHostRuns_IsLogged_AndTheRestStillRuns(string timedOut, string message)
    {
        var askedAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeouts = 0;
        await using var services = Services((step, _) =>
        {
            if (step != timedOut)
            {
                return Task.CompletedTask;
            }

            if (Interlocked.Increment(ref timeouts) == 2)
            {
                askedAgain.SetResult();
            }

            throw new TaskCanceledException("the database did not answer in time");
        });
        using var worker = Worker(services);

        await worker.StartAsync(CancellationToken.None);
        var askAgain = () => askedAgain.Task.WaitAsync(Patience);

        await askAgain.Should().NotThrowAsync("a timeout is not a shutdown, so the next tick polls again");
        await worker.StopAsync(CancellationToken.None);
        _asked.Take(4).Should().Equal(Reminders, Invitations, PostponedClasses, ClosingSurveys);
        var errors = _log.Lines.Where(line => line.Level == LogLevel.Error).ToList();
        errors.Should().NotBeEmpty().And.OnlyContain(line => line.Message == message);
        errors.Select(line => line.Exception).Should().AllBeOfType<TaskCanceledException>();
    }

    /// <summary>
    /// Stopping the host during a step, ends the worker, without an error.
    /// </summary>
    /// <param name="underWay">The step the stop interrupts.</param>
    [Theory]
    [InlineData(Reminders)]
    [InlineData(Invitations)]
    [InlineData(PostponedClasses)]
    [InlineData(ClosingSurveys)]
    public async Task StoppingTheHost_DuringAStep_EndsTheWorker_WithoutAnError(string underWay)
    {
        var polling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var services = Services(async (step, stopping) =>
        {
            if (step == underWay)
            {
                polling.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, stopping);
            }
        });
        using var worker = Worker(services);

        await worker.StartAsync(CancellationToken.None);
        await polling.Task.WaitAsync(Patience);
        await worker.StopAsync(CancellationToken.None).WaitAsync(Patience);

        worker.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        _log.Lines.Should().BeEmpty("a shutdown is the one cancellation nobody has to hear about");
    }

    private OccurrenceReminderWorker Worker(ServiceProvider services)
        => new(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new OccurrenceReminderOptions { PollInterval = TimeSpan.FromMilliseconds(10) }),
            TimeProvider.System,
            _log);

    // The four real batches, each asking a port that owes nothing once the step was let through.
    private ServiceProvider Services(Func<string, CancellationToken, Task> ask)
    {
        var reminders = new Mock<IOccurrenceReminderLedger>();
        reminders
            .Setup(ledger => ledger.GetDueAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(async (DateTimeOffset _, DateTimeOffset _, int _, CancellationToken stopping) =>
            {
                await AskAsync(Reminders, stopping);
                return [];
            });
        var invitations = new Mock<IReconfirmationInvitations>();
        invitations
            .Setup(query => query.GetDueAsync(It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(async (DateTimeOffset _, int _, CancellationToken stopping) =>
            {
                await AskAsync(Invitations, stopping);
                return [];
            });
        var postponedClasses = new Mock<IPendingDateLedger>();
        postponedClasses
            .Setup(ledger => ledger.GetDueAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(async (DateTimeOffset _, DateTimeOffset _, int _, CancellationToken stopping) =>
            {
                await AskAsync(PostponedClasses, stopping);
                return [];
            });
        var closingSurveys = new Mock<IFeedbackReminderLedger>();
        closingSurveys
            .Setup(ledger => ledger.GetDueAsync(
                It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(async (DateTimeOffset _, DateTimeOffset _, int _, CancellationToken stopping) =>
            {
                await AskAsync(ClosingSurveys, stopping);
                return [];
            });

        return new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddScoped(_ => reminders.Object)
            .AddScoped(_ => invitations.Object)
            .AddScoped(_ => postponedClasses.Object)
            .AddScoped(_ => closingSurveys.Object)
            .AddScoped(_ => Mock.Of<IFeedbackInvitationQuery>())
            .AddScoped(_ => Mock.Of<IIntegrationEventPublisher<ISchedulingUnitOfWork>>())
            .AddScoped(_ => Mock.Of<ISchedulingUnitOfWork>())
            .AddScoped<OccurrenceReminders>()
            .AddScoped<ReconfirmationInvitations>()
            .AddScoped<PendingDates>()
            .AddScoped<FeedbackReminders>()
            .BuildServiceProvider(validateScopes: true);

        Task AskAsync(string step, CancellationToken stopping)
        {
            _asked.Enqueue(step);
            return ask(step, stopping);
        }
    }
}
