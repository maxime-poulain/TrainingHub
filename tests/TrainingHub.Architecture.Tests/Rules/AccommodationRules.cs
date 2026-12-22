using System.Reflection;
using System.Runtime.CompilerServices;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Where a participant's practical needs may travel, and nowhere else (ADR 0202).
/// </summary>
/// <remarks>
/// A need can reveal somebody's health. One more field on a roster, a fact or an email would share
/// it with people nobody chose, and every test of that screen would still pass.
/// </remarks>
public sealed class AccommodationRules
{
    /// <summary>
    /// Every type through which a need passes: from the participant to their enrollment, back to
    /// them, and to the organizers through one read. Nothing else has a member that holds one.
    /// </summary>
    private static readonly string[] AllowedCarriers =
    [
        // The enrollment that owns the request, and the column it is stored in.
        "AccommodationRequest", "Enrollment", "StoredRequest",

        // The participant's own request, in and out.
        "AccommodationsRequest", "RequestAccommodationsCommand", "RequestAccommodationsHttpRequest",
        "OwnAccommodationsDto", "OwnAccommodationsHttpResponse", "EnrollmentDto", "EnrollmentHttpResponse",

        // The organizers' one read (ENR-87).
        "AccommodationRequestDto", "AccommodationRequestHttpResponse"
    ];

    /// <summary>
    /// The types whose own readers are already the participant alone, or the aggregate itself:
    /// holding one of them is not one more way out for a need.
    /// </summary>
    private static readonly string[] ReadByTheParticipantAlone =
        [nameof(Enrollment), "EnrollmentDto", "EnrollmentHttpResponse"];

    /// <summary>
    /// Only the participant's own request and the organizers' one read carry a need.
    /// </summary>
    /// <remarks>
    /// A member carries a need when its type leads to <see cref="AccommodationNeed"/>, or when it is
    /// named for one and holds more than a number or a flag, which is how a copy in plain text would
    /// look. Events, facts, notices, rosters, attendance sheets and histories are all in the
    /// population, and none of them is on the list. The list is exact in both directions, so a
    /// carrier that is gone leaves it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0202",
        "a participant's practical needs live on their enrollment alone, and leave it through one read made for whoever must act on them")]
    public void OnlyTheRequestAndItsReaders_CarryANeed()
    {
        var population = Solution.Backend.DeclaredTypes()
            .Where(type => !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .Selected("backend type");
        var carriers = new HashSet<Type> { typeof(AccommodationNeed) };
        var ways = new Dictionary<Type, string>();
        bool grew;
        do
        {
            grew = false;
            foreach (var type in population.Where(type => !carriers.Contains(type)))
            {
                if (MembersOf(type).FirstOrDefault(member => Carries(member, carriers)) is { Name: not null } way)
                {
                    ways[type] = way.Name;
                    grew |= carriers.Add(type);
                }
            }
        }
        while (grew);

        var found = ways.Keys.Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        ways.Where(way => !AllowedCarriers.Contains(way.Key.Name))
            .Select(way => $"{way.Key.FullName} holds a participant's need in '{way.Value}'. A need can reveal somebody's " +
                "health: say that something needs attention, and let the reader open the organizers' own list")
            .Concat(AllowedCarriers.Where(name => !found.Contains(name))
                .Select(name => $"{name} is on the list of what may carry a need and no longer does. Take it off"))
            .ShouldHold();
    }

    /// <summary>
    /// No notice is composed from a need.
    /// </summary>
    /// <remarks>An email is kept, forwarded and shown on a locked phone. What it may say is a flag.</remarks>
    [Fact]
    [ArchitectureRule("0202",
        "a notice may say that a request needs attention, and never which need nor whose")]
    public void NoNotice_IsComposedFromANeed()
        => typeof(INotificationComposer).GetMethods().Selected("notice")
            .SelectMany(notice => notice.GetParameters(), (notice, parameter) => (Notice: notice.Name, Parameter: parameter))
            .Where(item => NamesANeed(item.Parameter.Name!) && item.Parameter.ParameterType != typeof(bool))
            .Select(item => $"{item.Notice} takes '{item.Parameter.Name}' as a {item.Parameter.ParameterType.Name}. " +
                "It may take a flag that says there is something to check, and nothing else")
            .ShouldHold();

    private static IEnumerable<(string Name, Type Type)> MembersOf(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        return type.GetProperties(all).Select(property => (property.Name, property.PropertyType));
    }

    private static bool Carries((string Name, Type Type) member, HashSet<Type> carriers)
        => Unwrapped(member.Type).Any(type => carriers.Contains(type) && !ReadByTheParticipantAlone.Contains(type.Name))
            || (NamesANeed(member.Name) && !IsANumberOrAFlag(member.Type));

    private static bool NamesANeed(string name)
        => name.Equals("Needs", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Accommodation", StringComparison.OrdinalIgnoreCase);

    private static bool IsANumberOrAFlag(Type type) => type == typeof(int) || type == typeof(bool);

    private static IEnumerable<Type> Unwrapped(Type type)
        => type.HasElementType
            ? Unwrapped(type.GetElementType()!)
            : type.IsGenericType ? type.GetGenericArguments().SelectMany(Unwrapped).Prepend(type) : [type];
}
