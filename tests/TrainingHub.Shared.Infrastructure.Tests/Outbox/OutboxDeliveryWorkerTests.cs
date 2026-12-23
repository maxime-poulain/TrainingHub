using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Infrastructure.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// The worker's loop, held to its one promise: it survives everything except the host's shutdown.
/// </summary>
/// <remarks>
/// No database, because the loop is judged on what a poll throws at it. The scope each poll opens
/// first is where the tests throw; what a delivery records is proven against SQL Server.
/// </remarks>
public sealed class OutboxDeliveryWorkerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A canceled poll, while the host runs, is logged and retried.
    /// </summary>
    [Fact]
    public async Task ACanceledPoll_WhileTheHostRuns_IsLoggedAndRetried()
    {
        var polledAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var polls = 0;
        var errors = new ErrorLog();
        using var worker = CreateSut(errors, () =>
        {
            if (Interlocked.Increment(ref polls) == 2)
            {
                polledAgain.SetResult();
            }

            throw new TaskCanceledException("the dependency did not answer in time");
        });

        await worker.StartAsync(CancellationToken.None);
        var pollAgain = () => polledAgain.Task.WaitAsync(Patience);

        await pollAgain.Should().NotThrowAsync("a timeout is not a shutdown, so the next tick polls again");
        errors.Exceptions.Should().NotBeEmpty().And.AllBeOfType<TaskCanceledException>();

        await worker.StopAsync(CancellationToken.None);
    }

    /// <summary>
    /// Stopping the host during a poll, ends the worker, without an error.
    /// </summary>
    [Fact]
    public async Task StoppingTheHost_EndsTheWorker_WithoutAnError()
    {
        var polling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stopRequested = new ManualResetEventSlim();
        var errors = new ErrorLog();
        using var worker = CreateSut(errors, () =>
        {
            polling.SetResult();
            stopRequested.Wait(Patience);
            throw new OperationCanceledException();
        });

        await worker.StartAsync(CancellationToken.None);
        await polling.Task.WaitAsync(Patience);
        var stopped = worker.StopAsync(CancellationToken.None);
        stopRequested.Set();
        await stopped.WaitAsync(Patience);

        worker.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        errors.Exceptions.Should().BeEmpty("a shutdown is the one cancellation nobody has to hear about");
    }

    private static OutboxDeliveryWorker<OutboxOnlyContext> CreateSut(ErrorLog errors, Func<IServiceScope> poll) =>
        new(
            new ScopeFactory(poll),
            Options.Create(new OutboxOptions { PollInterval = TimeSpan.FromMilliseconds(10) }),
            TimeProvider.System,
            errors);

    private sealed class ScopeFactory(Func<IServiceScope> open) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => open();
    }

    private sealed class ErrorLog : ILogger<OutboxDeliveryWorker<OutboxOnlyContext>>
    {
        private readonly ConcurrentQueue<Exception?> _exceptions = new();

        public IReadOnlyCollection<Exception?> Exceptions => _exceptions;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                _exceptions.Enqueue(exception);
            }
        }
    }
}
