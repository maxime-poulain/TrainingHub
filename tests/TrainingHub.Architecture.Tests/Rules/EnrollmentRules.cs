using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps a session's seats and its enrollments telling the same story (ADR 0127, ADR 0135).
/// </summary>
/// <remarks>
/// Two aggregates hold one fact between them: the session counts the seats taken, each enrollment
/// says who took one. Nothing in either can check the other, so the agreement is kept by who may
/// move a seat, and by the database settling the race the question before it cannot.
/// </remarks>
public sealed class EnrollmentRules
{
    /// <summary>
    /// No code takes or gives back a seat except the enrollment's domain service.
    /// </summary>
    /// <remarks>
    /// <see cref="TrainingSession.ReserveSeat"/> and <see cref="TrainingSession.ReleaseSeat"/> stay
    /// public, because the domain's own tests build sessions with seats taken. What is pinned is
    /// that no backend code calls them except <see cref="EnrollmentDomainService"/>, which moves the
    /// seat and the enrollment in the same step — read off the compiled bodies, because the
    /// question is a call rather than a dependency.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0127",
        "only the enrollment's domain service takes or gives back a seat, so a session's occupancy is always the count of its active enrollments")]
    public void NoCode_MovesASeatExceptTheEnrollmentsDomainService()
    {
        var service = typeof(EnrollmentDomainService).FullName;

        var callers = new[] { nameof(TrainingSession.ReserveSeat), nameof(TrainingSession.ReleaseSeat) }
            .SelectMany(method => CompiledCalls.To(Solution.Backend, nameof(TrainingSession), method)
                .Select(caller => (caller.Owner, caller.Name, Method: method)))
            .ToList();

        callers.Should().NotBeEmpty("the domain service itself moves seats; a rule that finds no caller checks nothing");

        callers
            .Where(caller => caller.Owner != service)
            .Select(caller =>
                $"{caller.Owner}.{caller.Name} calls {nameof(TrainingSession)}.{caller.Method}. A seat moved " +
                $"without an enrollment is a count nobody can account for; go through {nameof(EnrollmentDomainService)}")
            .ShouldHold();
    }

    /// <summary>
    /// The database refuses a second enrollment holding a seat for one member in one session.
    /// </summary>
    /// <remarks>
    /// The use case asks first, and two requests can both pass the question; the filtered unique
    /// index is what lets exactly one of them commit. Filtered on the confirmed status, so a member
    /// who withdrew can enroll again in a new enrollment while the first one is kept.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0127",
        "one enrollment per member and session holds a seat, which the use case asks and a filtered unique index settles")]
    public void TheDatabase_HoldsOneSeatPerMemberAndSession()
    {
        using var context = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

        var indexes = context.Model.FindEntityType(typeof(Enrollment))!.GetIndexes();

        indexes.Should().Contain(
            index => index.IsUnique
                     && index.Properties.Select(property => property.Name)
                         .SequenceEqual(new[] { nameof(Enrollment.TrainingSessionId), nameof(Enrollment.Participant) })
                     && index.GetFilter() == "[Status] = 'Confirmed'",
            "a seat per member and session is settled by the database, among the enrollments that hold one");
    }

    /// <summary>
    /// A canceled session, ends its enrollments in the transaction that canceled it.
    /// </summary>
    /// <remarks>
    /// The reaction is a handler of the domain event, which the unit of work dispatches before its
    /// save, so the enrollments are written by the save that canceled the session (ADR 0002). A
    /// consumer of the published fact would run after the commit, leaving a moment in which a
    /// participant holds a seat in a session that no longer takes place, and the notice could be
    /// composed in it (ADR 0135).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0135",
        "a canceled session ends the enrollments that still held a seat in it, in the transaction that canceled it")]
    public void ACanceledSession_EndsItsEnrollments_InTheTransactionThatCanceledIt()
    {
        var applicationTypes = Solution.Applications.DeclaredTypes();

        var inTheTransaction = applicationTypes
            .Where(type => typeof(IDomainEventHandler<TrainingSessionCanceledDomainEvent>).IsAssignableFrom(type))
            .Selected("handler of a canceled session's domain event")
            .Where(TakesTheEnrollments);

        var afterTheCommit = applicationTypes
            .Where(type => typeof(IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>).IsAssignableFrom(type))
            .Where(TakesTheEnrollments)
            .Select(handler => $"{handler.Name} changes enrollments after the commit, from the published fact");

        (inTheTransaction.Any()
                ? afterTheCommit
                : afterTheCommit.Append(
                    "no handler of TrainingSessionCanceledDomainEvent takes IEnrollmentRepository, so a canceled " +
                    "session leaves its enrollments holding seats in it"))
            .ShouldHold();
    }

    private static bool TakesTheEnrollments(Type handler) =>
        handler.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => parameter.ParameterType == typeof(IEnrollmentRepository));
}

