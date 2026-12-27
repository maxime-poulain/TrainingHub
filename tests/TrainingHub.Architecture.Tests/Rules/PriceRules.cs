using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetById;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Where the price a participant pays is held.
/// </summary>
/// <remarks>
/// A seat is sold by the session, on given days in a given place, so its price is the session's and
/// varies with them (ADR 0124). The Catalog describes a training; it may one day suggest a price,
/// but nothing a participant pays is read from it.
/// </remarks>
public sealed class PriceRules
{
    /// <summary>
    /// The seat price, lives on the session and nowhere in the Catalog.
    /// </summary>
    [Fact]
    [ArchitectureRule("0124", "the price a participant pays belongs to the session, not to the training")]
    public void TheSeatPrice_LivesOnTheSession_AndNowhereInTheCatalog()
    {
        var onTheSession = typeof(TrainingSession).GetProperty(nameof(TrainingSession.Price))?.PropertyType == typeof(Price)
            ? []
            : new[] { "TrainingSession declares no Price of its own: the session is what sells a seat (ADR 0124)" };

        var inTheCatalog = Solution.Domain
            .DeclaredTypes()
            .SelectMany(type => type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(property => property.Name == nameof(TrainingSession.Price) || property.PropertyType.Name == nameof(Price))
                .Select(property =>
                    $"{type.FullName}.{property.Name} puts the price a participant pays in the Catalog. A seat is " +
                    "priced by its session; a training may only suggest a price, under a name of its own (ADR 0124)"));

        onTheSession.Concat(inTheCatalog).ShouldHold();
    }

    /// <summary>The participant must never see a partial amount presented as a full refund or a free session.</summary>
    [Fact]
    [ArchitectureRule("0182", "full, partial and pending refund decisions stay distinct on both member reads")]
    public void PartialRefundsKeepTheAmountAndPendingStateSeparate()
    {
        foreach (var contract in new[] { typeof(EnrollmentDto), typeof(EnrollmentHttpResponse) })
        {
            (contract.GetProperty("FullRefundDue")?.PropertyType).Should().Be(typeof(decimal?));
            (contract.GetProperty("PartialRefundDue")?.PropertyType).Should().Be(typeof(decimal?));
            (contract.GetProperty("RefundPending")?.PropertyType).Should().Be(typeof(bool));
        }
    }

    /// <summary>Both member reads and cancellation delivery must use the same Scheduling decision.</summary>
    [Fact]
    [ArchitectureRule("0173", "cancellation notices and enrollment reads share the Scheduling refund query")]
    public void CancellationRefundsShareOneDecisionAcrossBothHostsAndNotices()
    {
        Type[] readers =
        [
            typeof(EnrollmentApplicationService),
            typeof(GetEnrollmentByIdQueryHandler),
            typeof(GetEnrollmentsByCurrentParticipantQueryHandler),
            typeof(NotifyParticipantsWhenTrainingSessionCanceledIntegrationEventHandler)
        ];

        foreach (var reader in readers)
        {
            reader.GetConstructors().SelectMany(constructor => constructor.GetParameters())
                .Should().Contain(parameter => parameter.ParameterType == typeof(IEnrollmentRefundQuery),
                    "{0} needs the same refund decision as the other readers", reader.Name);
        }
    }

    /// <summary>Whatever answers on the refund of a withdrawal asks the enrollment's own deadline.</summary>
    /// <remarks>
    /// The withdrawal settles the refund and the member reads promise it. Two ways of counting seven
    /// days would promise money the withdrawal then refuses. The email reads what was settled.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0227", "A participant who withdraws at least seven days before the first class is owed the full agreed price, and that is settled when they withdraw")]
    public void EveryAnswerOnAWithdrawalRefund_ComesFromTheEnrollmentsOwnDeadline()
    {
        var askers = Callers(nameof(Enrollment.IsBeforeRefundDeadline));

        Type[] answering = [typeof(EnrollmentDomainService), typeof(EnrollmentSessionProjections)];
        var counting = answering
            .Where(type => !askers.Any(caller => caller.Owner == type.FullName))
            .Select(type =>
                $"{type.FullName} answers on the refund of a withdrawal without calling {nameof(Enrollment)}." +
                $"{nameof(Enrollment.IsBeforeRefundDeadline)}: the read and the withdrawal could disagree on the deadline (ADR 0227)");

        var confirmation = typeof(NotifyParticipantWhenParticipantWithdrewIntegrationEventHandler);
        var notReading = confirmation.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => parameter.ParameterType == typeof(IEnrollmentRefundQuery))
            ? []
            : new[]
            {
                $"{confirmation.FullName} takes no {nameof(IEnrollmentRefundQuery)}: the email would not state what the " +
                "withdrawal settled (ADR 0227)"
            };

        counting.Concat(notReading).ShouldHold();
    }

    /// <summary>What a withdrawal gives back is written once, by the withdrawal.</summary>
    /// <remarks>
    /// The session goes on after somebody left it: its classes move and it may be canceled. None of
    /// that is about a person who is gone, so nothing else may write the two answers kept for them.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0227", "what is owed is settled when the participant withdraws, and nothing changes it afterward")]
    public void TheRefundOfAWithdrawal_IsSettledByTheWithdrawalAlone()
        => new[]
            {
                (Kept: nameof(Enrollment.WithdrawnWithRefund), Writer: "Withdraw"),
                (Kept: nameof(Enrollment.RefundLostByTransfer), Writer: "LinkTransferTo")
            }
            .SelectMany(answer => Callers($"set_{answer.Kept}")
                .Selected($"writer of {nameof(Enrollment)}.{answer.Kept}")
                .Where(caller => caller.Owner != typeof(Enrollment).FullName || caller.Name != answer.Writer)
                .Select(caller =>
                    $"{caller.Owner}.{caller.Name} writes {nameof(Enrollment)}.{answer.Kept}, which {answer.Writer} alone " +
                    "settles: what a participant who left is owed would change behind them (ADR 0227)"))
            .ShouldHold();

    private static IReadOnlyList<(string Owner, string Name)> Callers(string member)
        => CompiledCalls.To(Solution.Backend, nameof(Enrollment), member);
}
