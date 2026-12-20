using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// A private database for the trip from the former commitment document to the new one and back.
/// </summary>
public sealed class TrainerCalendarMigrationTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string BeforeTravel = "20261220145341_RecordEnrollmentRefusals";

    /// <summary>A trainer keeps both commitments in order, even when only one has a place.</summary>
    [Fact]
    public async Task ExistingCommitments_GainTheirOwnAddress_AndSurviveRollback()
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeTravel);
        var trainer = Guid.NewGuid();
        var onsite = Guid.NewGuid();
        var draft = Guid.NewGuid();
        var delivery = """
            {"Mode":"Onsite","Location":{"Street":"Rue de la Loi 16","PostalCode":"1000","City":"Brussels","VenueName":null,"Instructions":null},"OnsiteCapacity":10,"RemoteAccess":null}
            """;
        var commitments = JsonSerializer.Serialize(new[]
        {
            Commitment(onsite, 9),
            Commitment(draft, 14)
        });
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO [scheduling].[TrainingSession]
                ([Id], [TrainingId], [TrainerId], [Status], [Delivery], [EnrollmentHasBegun],
                 [EnrollmentSettled], [KeptForItsParticipants], [OnsiteSeatsTaken], [RemoteSeatsTaken], [CreatedOn])
            VALUES ({onsite}, NEWID(), {trainer}, N'Draft', {delivery}, 0, 0, 0, 0, 0, SYSUTCDATETIME()),
                   ({draft}, NEWID(), {trainer}, N'Draft', NULL, 0, 0, 0, 0, 0, SYSUTCDATETIME());

            INSERT INTO [scheduling].[TrainerCalendar] ([TrainerId], [Commitments], [CreatedOn])
            VALUES ({trainer}, {commitments}, SYSUTCDATETIME());
            """);

        await migrator.MigrateAsync();
        var calendar = await context.TrainerCalendars.AsNoTracking().SingleAsync();
        calendar.Unavailabilities.Should().BeEmpty();
        var stored = calendar.Commitments.ToArray();
        stored.Should().HaveCount(2);
        stored[0].TrainingSessionId.Value.Should().Be(onsite);
        stored[0].Address!.Street.Should().Be("Rue de la Loi 16");
        stored[1].TrainingSessionId.Value.Should().Be(draft);
        stored[1].Address.Should().BeNull();

        await migrator.MigrateAsync(BeforeTravel);
        var previous = await context.Database
            .SqlQuery<string>($"SELECT [Commitments] AS [Value] FROM [scheduling].[TrainerCalendar]")
            .SingleAsync();
        using var expected = JsonDocument.Parse(commitments);
        using var restored = JsonDocument.Parse(previous);
        JsonElement.DeepEquals(expected.RootElement, restored.RootElement).Should().BeTrue();
    }

    private static object Commitment(Guid session, int hour)
    {
        var start = new DateTimeOffset(2030, 2, 5, hour, 0, 0, TimeSpan.Zero);
        return new
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = Guid.NewGuid(),
            Schedule = new { StartsAt = start, EndsAt = start.AddHours(1) }
        };
    }
}
