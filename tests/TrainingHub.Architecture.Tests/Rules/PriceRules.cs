using System.Reflection;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetById;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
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
    /// <remarks>
    /// Both member reads carry the decision in three members: an established full amount, an
    /// established partial amount and whether evidence is still missing. A partial refund that rounds
    /// to the whole price stays partial, zero stays a free session, and a pending decision has no
    /// amount. Folding them into one amount, or letting the pending flag be unknown, would let one
    /// read say what the other cannot.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0182",
        "Scheduling computes one refund on the agreed price for the total share of teaching not delivered. Round the final amount up to the cent")]
    public void PartialRefundsKeepTheAmountAndPendingStateSeparate()
    {
        (string Name, Type Type, string Spelled)[] decision =
        [
            ("FullRefundDue", typeof(decimal?), "decimal?"),
            ("PartialRefundDue", typeof(decimal?), "decimal?"),
            ("RefundPending", typeof(bool), "bool")
        ];

        new[] { typeof(EnrollmentDto), typeof(EnrollmentHttpResponse) }
            .Selected("member read of an enrollment")
            .SelectMany(contract => decision
                .Where(member => contract.GetProperty(member.Name)?.PropertyType != member.Type)
                .Select(member =>
                    $"{contract.FullName}.{member.Name} is missing or not a {member.Spelled}. Each member " +
                    "read keeps the full amount, the partial amount and the pending state apart, so a partial refund is never read as a full one and a pending decision never as an amount"))
            .ShouldHold();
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

}
