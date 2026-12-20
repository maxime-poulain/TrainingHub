using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Retention;

/// <summary>Run at one UTC hour each day. A failed batch gets a fresh scope on the next pass.</summary>
public sealed class ParticipantRetentionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ParticipantRetentionOptions> options,
    TimeProvider timeProvider,
    ILogger<ParticipantRetentionWorker> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            var next = new DateTimeOffset(now.Year, now.Month, now.Day, settings.HourUtc, 0, 0, TimeSpan.Zero);
            await Task.Delay((next > now ? next : next.AddDays(1)) - now, timeProvider, stoppingToken);

            var cutoff = timeProvider.GetUtcNow();
            var offset = 0;
            var refusalOffset = 0;
            var motives = 0;
            var due = 0;
            var reminders = 0;
            try
            {
                while (true)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var batch = scope.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>();
                    var counts = await batch.ProcessAsync(cutoff, settings, offset, stoppingToken);
                    due += counts.Due;
                    reminders += counts.Reminders;
                    offset += counts.Scanned;
                    if (counts.Scanned < settings.BatchSize)
                    {
                        break;
                    }
                }

                while (true)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var batch = scope.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>();
                    var (scanned, expired) = await batch.ProcessRefusalsAsync(cutoff, settings, refusalOffset, stoppingToken);
                    motives += expired;
                    refusalOffset += scanned;
                    if (scanned < settings.BatchSize)
                    {
                        break;
                    }
                }

                await using var reviewScope = scopeFactory.CreateAsyncScope();
                var review = reviewScope.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>();
                var retained = await review.CountRetainedEnrollmentsAsync(cutoff, stoppingToken);
                logger.LogInformation(
                    "Participant retention reviewed {Scanned} sheets. Due sheets {Due}, reminders {Reminders}, " +
                    "refusal motives {Motives}, report only {ReportOnly}. Retained enrollments past operational expiry {RetainedEnrollments}.",
                    offset, due, reminders, motives, settings.ReportOnly, retained);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Storage exceptions can include the document being read. Never log the payload.
                logger.LogError("Participant retention stopped after {Scanned} sheets with {FailureType}.",
                    offset, exception.GetType().Name);
            }
        }
    }
}
