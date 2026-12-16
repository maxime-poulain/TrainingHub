using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

namespace TrainingHub.Shared.Api.Health;

/// <summary>
/// Counts the outbox rows whose retry budget is spent, and answers Degraded while any exist.
/// </summary>
/// <remarks>
/// The pollable half of ADR 0033's log line: poison is operator evidence that halts nothing, so
/// this check never answers Unhealthy — the host still serves, and failing readiness over it would
/// take traffic away from a process that is fine. Degraded is what makes the evidence reachable by
/// a poll instead of a log search. It stays a gauge: <em>how much</em> is a number an orchestrator
/// polls, and <em>which</em> is a listing an administrator reads — the surface ADR 0037 said this
/// was not, and which ADR 0061 built at <c>/Administration/Outbox/poison</c>. The count travels in
/// the result's description for a debugger attached to the report, and nowhere else: the response
/// writer emits names and statuses only.
/// <para>
/// One gauge over every outbox the host maps, since each bounded context stages its facts in an
/// outbox of its own (ADR 0132): poison in either is the same evidence, read on the same screen.
/// </para>
/// </remarks>
internal sealed class OutboxPoisonHealthCheck(
    IEnumerable<OutboxSession> outboxes,
    IOptions<OutboxOptions> options) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var configured = options.Value;

        var poisoned = 0;

        foreach (var outbox in outboxes)
        {
            poisoned += await outbox.Context.Set<OutboxMessage>()
                .CountAsync(
                    message => message.ProcessedOnUtc == null && message.Attempts >= configured.MaxAttempts,
                    cancellationToken);
        }

        return poisoned == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded($"{poisoned} poison message(s) sit in the outbox awaiting an operator.");
    }
}
