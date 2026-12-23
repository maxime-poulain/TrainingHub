using System.Collections;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// ENR-108. What a withdrawal accepts after losing a race: the invitation of the worker, and nothing else the
/// row of an enrollment holds, now or later (ADR 0209).
/// </summary>
public sealed class ConcurrentInvitationTests : IAsyncLifetime
{
    // What the save of an invitation writes, and the key, which tells which enrollment is read.
    private static readonly string[] NotCompared =
    [
        nameof(Enrollment.Id), nameof(Enrollment.InvitedScheduleId), nameof(Enrollment.ModifiedOn), nameof(Enrollment.RowVersion),
    ];

    private SchedulingStore _store = null!;
    private EnrollmentId _id = null!;

    /// <summary>One stored enrollment with every history a participant can give it, and the invitation of the worker.</summary>
    public async Task InitializeAsync()
    {
        _store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedWeekly();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        _id = enrollment.Id;
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        EnrollmentDomainService.ChangeSeat(session, enrollment, days[0].Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, days[1].Id, Moments.ScheduleIn(38),
            RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddHours(1)).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(
            session, enrollment, days[1].Id, days[1].Schedule.StartsAt, Moments.Now.AddHours(1)).ShouldBeSuccess();
        Breaks.Take(session, enrollment, missed: 2, back: 3).ShouldBeSuccess();
        Accommodations.Ask(session, enrollment).ShouldBeSuccess();
        enrollment.InviteToReconfirm(session.FirstScheduleId).ShouldBeSuccess();

        await using var context = _store.OpenSession();
        context.Enrollments.Add(enrollment);
        await context.SaveChangesAsync();
    }

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>The invitation alone is accepted, and stays on the enrollment that is saved.</summary>
    [Fact]
    public async Task TheInvitationAlone_IsAccepted()
    {
        await using var context = _store.OpenSession();
        var entry = await ReadBeforeTheInvitationAsync(context);

        (await new EnrollmentRepository(context).AcceptConcurrentInvitationAsync(entry.Entity)).Should().BeTrue();

        entry.State = EntityState.Modified;
        await context.SaveChangesAsync();
        await using var after = _store.OpenSession();
        (await after.Enrollments.SingleAsync(item => item.Id == _id)).InvitedScheduleId.Should().NotBeNull();
    }

    /// <summary>Without an invitation there is nothing to accept, even when no other value changed.</summary>
    [Fact]
    public async Task NothingRecordedMeanwhile_IsRefused()
    {
        await using var context = _store.OpenSession();
        var enrollment = await context.Enrollments.SingleAsync(item => item.Id == _id);

        (await new EnrollmentRepository(context).AcceptConcurrentInvitationAsync(enrollment)).Should().BeFalse();
    }

    /// <summary>An enrollment deleted meanwhile has no version to accept.</summary>
    [Fact]
    public async Task AnEnrollmentThatIsGone_IsRefused()
    {
        await using var context = _store.OpenSession();
        var entry = await ReadBeforeTheInvitationAsync(context);
        await using (var rival = _store.OpenSession())
        {
            await rival.Enrollments.Where(item => item.Id == _id).ExecuteDeleteAsync();
        }

        (await new EnrollmentRepository(context).AcceptConcurrentInvitationAsync(entry.Entity)).Should().BeFalse();
    }

    /// <summary>
    /// Every value the model maps on the row is compared. The list is the model's own, so a column
    /// added later is checked here without a line written for it.
    /// </summary>
    [Fact]
    public async Task AnyOtherStoredValue_IsRefused()
    {
        await using var model = _store.OpenSession();
        var stored = Members(model.Model.FindEntityType(typeof(Enrollment))!).ToArray();
        stored.OfType<IProperty>().Should().HaveCountGreaterThan(25);
        stored.OfType<IComplexProperty>().Should().NotBeEmpty();

        var accepted = new List<string>();
        foreach (var member in stored.Where(member => member.DeclaringType is not IEntityType || !NotCompared.Contains(member.Name)))
        {
            await using var context = _store.OpenSession();
            var entry = await ReadBeforeTheInvitationAsync(context);
            ReadAsSomethingElse(entry.OriginalValues, member);

            if (await new EnrollmentRepository(context).AcceptConcurrentInvitationAsync(entry.Entity))
            {
                accepted.Add($"{member.DeclaringType.DisplayName()}.{member.Name}");
            }
        }

        string.Join(", ", accepted).Should().BeEmpty("a value that changed beside the invitation has to answer the conflict");
    }

    // The enrollment as the withdrawal read it a moment before the worker wrote its invitation.
    private async Task<EntityEntry<Enrollment>> ReadBeforeTheInvitationAsync(SchedulingDbContext context)
    {
        var entry = context.Entry(await context.Enrollments.SingleAsync(item => item.Id == _id));
        var invitation = entry.Property(enrollment => enrollment.InvitedScheduleId);
        invitation.OriginalValue = null;
        invitation.CurrentValue = null;
        return entry;
    }

    // The columns of the row, those of a value inside a value included. A history is one of them.
    private static IEnumerable<IPropertyBase> Members(ITypeBase type)
        => type.GetProperties().Concat(type.GetComplexProperties().SelectMany(value =>
            value.IsCollection ? [value] : Members(value.ComplexType)));

    private static void ReadAsSomethingElse(PropertyValues read, IPropertyBase member)
    {
        if (member is IComplexProperty history)
        {
            (read[history]?.Count ?? 0).Should().BePositive($"the stored enrollment needs a line in {history.Name} for one to be missing");
            read[history] = (IList)Activator.CreateInstance(history.ClrType)!;
            return;
        }

        var property = (IProperty)member;
        var value = read[property];
        var other = value is not null && property.IsNullable ? null : Other(property.ClrType, value);
        property.GetValueComparer().Equals(value, other).Should().BeFalse($"{property.Name} has to be read as something else");
        read[property] = other;
    }

    private static object Other(Type type, object? value)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return value + "!";
        }

        if (type == typeof(bool))
        {
            return value is not true;
        }

        if (value is DateTimeOffset instant)
        {
            return instant.AddDays(1);
        }

        if (value is IList { Count: 0 })
        {
            var list = (IList)Activator.CreateInstance(type)!;
            list.Add(RuntimeHelpers.GetUninitializedObject(type.GetGenericArguments()[0]));
            return list;
        }

        return type.GetConstructor(Type.EmptyTypes) is not null || type.IsValueType
            ? Activator.CreateInstance(type)!
            : RuntimeHelpers.GetUninitializedObject(type);
    }
}
