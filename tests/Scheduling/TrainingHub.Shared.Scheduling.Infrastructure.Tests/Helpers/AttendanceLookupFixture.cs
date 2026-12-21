using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>Namesakes in Identity, two marked sessions in Scheduling and a clock past the trainer's deadline.</summary>
public sealed class AttendanceLookupFixture : TimeProvider, IAsyncLifetime, ITrainingTitleQuery
{
    private readonly TrainingIdentityDbContext _identity = new(new DbContextOptionsBuilder<TrainingIdentityDbContext>()
        .UseSqlite("DataSource=:memory:").Options);

    /// <summary>The participant with marks on both days.</summary>
    public UserId Participant { get; } = UserId.Create(Guid.Parse("00000000-0000-0000-0000-000000000003"));

    /// <summary>The database the handlers and services read through fresh sessions.</summary>
    public SchedulingStore Store { get; private set; } = null!;

    /// <summary>The account lookup through the actual Identity model.</summary>
    public AccountSearch Accounts => new(_identity);

    private readonly Dictionary<Guid, Guid> _authors = [];

    /// <summary>Account names as stored in Identity, independent of trainer profiles.</summary>
    public AccountNameStore Names => new(_identity);

    /// <summary>Resolve the authors of these sessions to their accounts.</summary>
    public ITrainerAccountQuery Authors
    {
        get
        {
            var trainers = new Mock<ITrainerAccountQuery>(MockBehavior.Strict);
            trainers.Setup(query => query.FindAccountIdsAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(_authors);
            return trainers.Object;
        }
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Moments.Now.AddDays(60);

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        Store = await SchedulingStore.CreateAsync();
        await _identity.Database.OpenConnectionAsync();
        await _identity.Database.EnsureCreatedAsync();

        // Trainer searches order by account ID, independently of the administrator's email order.
        AddAccount(UserId.Create(Guid.Parse("00000000-0000-0000-0000-000000000001")), "a-unenrolled");
        var unmarked = UserId.Create(Guid.Parse("00000000-0000-0000-0000-000000000002"));
        AddAccount(unmarked, "b-unmarked");
        AddAccount(Participant, "c-participant");
        var namesake = UserId.Create(Guid.Parse("00000000-0000-0000-0000-000000000004"));
        AddAccount(namesake, "d-namesake");
        await _identity.SaveChangesAsync();

        await AddDayAsync(30, unmarked, namesake, AttendanceMark.Late);
        await AddDayAsync(31, unmarked, namesake, AttendanceMark.Absent);
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        await _identity.DisposeAsync();
        await Store.DisposeAsync();
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, TrainingVisibility>> FindVisibilityAsync(
        IReadOnlyCollection<Guid> trainingIds, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("Attendance reads only current titles.");

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, string>> FindTitlesAsync(
        IReadOnlyCollection<Guid> trainingIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingIds);
        return Task.FromResult<IReadOnlyDictionary<Guid, string>>(trainingIds.ToDictionary(id => id, _ => "Design"));
    }

    private void AddAccount(UserId participant, string name)
    {
        _identity.Users.Add(new IdentityUser<Guid>
        {
            Id = participant.Value,
            UserName = name,
            Email = $"{name}@example.org"
        });
        _identity.Add(new AccountName(participant.Value, "Ada", "Lovelace"));
    }

    private async Task AddDayAsync(int days, UserId unmarked, UserId namesake, AttendanceMark mark)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days);
        var enrollment = PublishedSessions.Enroll(session, Participant);
        var other = PublishedSessions.Enroll(session, namesake);
        var pending = PublishedSessions.Enroll(session, unmarked);
        var day = session.Occurrences.Single();
        var now = day.Schedule.EndsAt;
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment, other, pending], now).ShouldBeSuccess();
        var trainer = UserId.Generate();
        _authors.Add(sheet.TrainerId.Value, trainer.Value);
        var username = $"author{days}";
        _identity.Users.Add(new IdentityUser<Guid>
        {
            Id = trainer.Value,
            UserName = username,
            Email = $"{username}@example.org"
        });
        _identity.Add(new AccountName(trainer.Value, "Grace", "Hopper"));
        await _identity.SaveChangesAsync();

        sheet.RecordMark(other.Id, AttendanceMark.Present, trainer, now).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, trainer, now).ShouldBeSuccess();
        sheet.Evaluate(other.Id, 9, null, [], session.Status, now).ShouldBeSuccess();
        sheet.Evaluate(enrollment.Id, 8, null, [], session.Status, now).ShouldBeSuccess();
        sheet.Evaluate(enrollment.Id, 2, "Review", ["NotActive"], session.Status, now.AddSeconds(30)).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, mark, trainer, now.AddMinutes(1)).ShouldBeSuccess();
        sheet.RecordObservation(enrollment.Id, "Confidential", now.AddMinutes(2)).ShouldBeSuccess();

        await using var context = Store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        context.Enrollments.AddRange(enrollment, other, pending);
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>A presumed day with no recorded marks, absent from participant mark searches.</summary>
    public async Task<DateOnly> AddPresumedDayAsync()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 45);
        var enrollment = PublishedSessions.Enroll(session, Participant);
        var occurrence = session.Occurrences.Single();
        var end = occurrence.Schedule.EndsAt;
        var sheet = AttendanceSheet.Open(session, occurrence.Id, [enrollment], end).ShouldBeSuccess();
        sheet.PresumeGiven(end.AddDays(7)).ShouldBeSuccess();

        await using var context = Store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return DateOnly.FromDateTime(occurrence.Schedule.StartsAt.UtcDateTime);
    }
}
