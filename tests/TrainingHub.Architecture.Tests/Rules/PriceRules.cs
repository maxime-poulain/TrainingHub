using System.Reflection;
using TrainingHub.Architecture.Tests.Framework;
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
}
