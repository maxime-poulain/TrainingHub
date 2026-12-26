using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Reminders;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// A hosted service that stages, on a timer, the reminders owed for the occurrences about to start
/// (ADR 0140).
/// </summary>
/// <remarks>
/// <para>
/// One instance runs in each API host, as the settlement's worker does (ADR 0121), and decides
/// nothing: each batch runs <see cref="OccurrenceReminders"/> in a service scope of its own. It
/// keeps no state between two polls. What is owed is asked of the database each time, so a host
/// that restarts, or was down when a reminder fell due, finds it at its next poll.
/// </para>
/// <para>
/// Two hosts may read the same batch. The ledger's key lets one save through and refuses the
/// other's, which is noted and not reported: the winner staged what both had read.
/// </para>
/// <para>
/// Only the host's own stop ends the loop. A step that fails or runs out of time is logged, the
/// steps after it still run, and the next poll retries it.
/// </para>
/// </remarks>
/// <param name="scopeFactory">Opens the scope each batch runs in.</param>
/// <param name="options">The cadence, the batch size and the lead time.</param>
/// <param name="timeProvider">The clock the timer runs on.</param>
/// <param name="logger">Where a failed poll is written.</param>
public sealed class OccurrenceReminderWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<OccurrenceReminderOptions> options,
    TimeProvider timeProvider,
    ILogger<OccurrenceReminderWorker> logger) : BackgroundService
{
    /// <summary>
    /// Polls until the host shuts down: stage what is owed, sleep one interval, repeat.
    /// </summary>
    /// <param name="stoppingToken">Signaled when the host is shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(settings.PollInterval, timeProvider);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await StageOneBatchAsync(settings, stoppingToken) == settings.BatchSize)
                {
                    // A full batch: more may be owed, so ask again before sleeping.
                }

                await InviteAsync(settings.BatchSize, stoppingToken);
                await FollowUpAsync(settings.BatchSize, stoppingToken);
                await RemindOfSurveysAsync(settings.BatchSize, stoppingToken);
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutdown. A batch caught before its save staged nothing, and is owed again at
                // the next start.
            }
        }
    }

    private async Task<int> StageOneBatchAsync(OccurrenceReminderOptions settings, CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();

            return await scope.ServiceProvider.GetRequiredService<OccurrenceReminders>()
                .StageDueAsync(settings.LeadTime, settings.BatchSize, stoppingToken);
        }
        catch (UniqueConstraintViolationException exception)
        {
            logger.LogInformation(
                exception,
                "Another host recorded a reminder of this batch first; the next poll stages what is still owed.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Staging the occurrence reminders failed; the next poll retries.");
        }

        return 0;
    }

    // The classes postponed without a new date, on the same timer (ADR 0197).
    private async Task FollowUpAsync(int count, CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                if (await scope.ServiceProvider.GetRequiredService<PendingDates>().StageDueAsync(count, stoppingToken) < count)
                {
                    return;
                }
            }
        }
        catch (UniqueConstraintViolationException exception)
        {
            logger.LogInformation(exception, "Another host followed up on these postponements first. The next poll rechecks them.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Following up on the classes without a new date failed. The next poll retries.");
        }
    }

    // The surveys about to close, on the same timer (ADR 0221).
    private async Task RemindOfSurveysAsync(int count, CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                if (await scope.ServiceProvider.GetRequiredService<FeedbackReminders>().StageDueAsync(count, stoppingToken) < count)
                {
                    return;
                }
            }
        }
        catch (UniqueConstraintViolationException exception)
        {
            logger.LogInformation(exception, "Another host reminded of these surveys first. The next poll rechecks them.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Staging the survey reminders failed. The next poll retries.");
        }
    }

    private async Task InviteAsync(int count, CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                var invitations = scope.ServiceProvider.GetRequiredService<ReconfirmationInvitations>();
                if (await invitations.StageDueAsync(count, stoppingToken) < count)
                {
                    return;
                }
            }
        }
        catch (ConcurrencyConflictException exception)
        {
            logger.LogInformation(exception, "An enrollment changed during invitation staging. The next poll rechecks it.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Staging reconfirmation invitations failed. The next poll retries.");
        }
    }
}
