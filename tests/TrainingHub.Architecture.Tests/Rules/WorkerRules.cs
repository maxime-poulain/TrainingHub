using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// A worker the hosts run on a timer keeps the time and leaves the deciding to what it scopes.
/// </summary>
/// <remarks>
/// Three of them so far: the outbox's delivery worker (ADR 0025), the settlement of closed
/// enrollments (ADR 0121) and the reminders of the occurrences about to start (ADR 0140). All run
/// in each API host, all sleep on a <c>PeriodicTimer</c> driven by <see cref="TimeProvider"/>, all
/// take their cadence from validated options, and all open a scope per run in which something
/// else — the outbox processor, the enrollment settlement and the domain behind it, the reminder
/// batch and its ledger — does the work. That shape is what lets the suites shrink a cadence without
/// touching a default, and what keeps a rule from being written in a loop nobody reads as domain.
/// </remarks>
public sealed class WorkerRules
{
    /// <summary>
    /// Every periodic worker, schedules and decides nothing.
    /// </summary>
    [Fact]
    [ArchitectureRule("0121",
        "a worker in each host settles, on a timer, the enrollments that have closed; the domain decides")]
    public void EveryPeriodicWorker_SchedulesAndDecidesNothing() =>
        Solution.Backend
            .DeclaredTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(BackgroundService).IsAssignableFrom(type))
            .Selected("periodic worker")
            .SelectMany(worker =>
            {
                var dependencies = worker.GetConstructors()
                    .SelectMany(constructor => constructor.GetParameters())
                    .Select(parameter => parameter.ParameterType)
                    .ToArray();

                var missing = new (bool Present, string Reason)[]
                {
                    (dependencies.Contains(typeof(TimeProvider)),
                        "keeps no time through TimeProvider, so no suite can shrink its cadence"),
                    (dependencies.Any(dependency => dependency.IsGenericType
                                                    && dependency.GetGenericTypeDefinition() == typeof(IOptions<>)),
                        "takes its cadence from no options, so the interval is a constant nobody configures"),
                    (dependencies.Contains(typeof(IServiceScopeFactory)),
                        "opens no scope, so whatever it runs shares one session for the host's lifetime"),
                }
                    .Where(requirement => !requirement.Present)
                    .Select(requirement => $"{worker.FullName} {requirement.Reason}");

                var deciding = dependencies
                    .Where(dependency => dependency.Name.EndsWith("Repository", StringComparison.Ordinal)
                                         || dependency.Name.EndsWith("UnitOfWork", StringComparison.Ordinal))
                    .Select(dependency =>
                        $"{worker.FullName} holds {dependency.Name}. A worker schedules; what it scopes " +
                        "reads, decides and commits (ADR 0121)");

                return missing.Concat(deciding);
            })
            .ShouldHold();

    /// <summary>
    /// No domain type, holds a reminder.
    /// </summary>
    /// <remarks>
    /// Whether a reminder was sent changes nothing a session or an enrollment may do. It is
    /// recorded in a ledger beside the aggregates, by the batch a worker runs, so the model gains
    /// no flag, no behavior and no event for it (ADR 0140). Read by name: a type or a member of
    /// Scheduling's domain called for a reminder is the flag coming back.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0140", "a reminder is bookkeeping about a delivery, and no aggregate holds it")]
    public void NoDomainType_HoldsAReminder() =>
        typeof(TrainingSession).Assembly
            .DeclaredTypes()
            .Selected("type of Scheduling's domain")
            .SelectMany(type => type
                .GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Select(member => $"{type.Name}.{member.Name}")
                .Append(type.Name))
            .Where(name => name.Contains("Remind", StringComparison.OrdinalIgnoreCase))
            .Select(name =>
                $"{name} puts a reminder in the domain. A reminder is bookkeeping about a delivery: " +
                "record it in the ledger, and leave the aggregates as they are (ADR 0140)")
            .ShouldHold();
}
