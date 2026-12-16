using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// The days of a session and the ways to change them, in Brussels time both ways.
/// </summary>
public sealed class SessionPlanningTests : ComponentTest
{
    private readonly Mock<ITrainingSessionClient> _sessions = new();

    /// <summary>Registers the session client.</summary>
    public SessionPlanningTests() => Services.AddSingleton(_sessions.Object);

    /// <summary>
    /// Moving a day opens on its own day and hours as Brussels reads them, and sends them back as
    /// such, on the version the page read.
    /// </summary>
    [Fact]
    public async Task MovingADay_StartsFromItsBrusselsHours_AndSendsThemOnTheVersionRead()
    {
        var session = TrainingSessionSamples.Draft(Guid.CreateVersion7());
        var occurrence = session.Occurrences.Single();
        var dialogs = Render<MudDialogProvider>();
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v3\"")
            .Add(view => view.Editable, true));

        await planning.InvokeAsync(() => planning.Find(".th-planning-move").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-occurrence-confirm").Should().ContainSingle());
        dialogs.Find(".th-occurrence-confirm").Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingOccurrenceScheduleAsync(
            session.Id,
            occurrence.Id,
            "\"v3\"",
            It.Is<ChangeTrainingOccurrenceScheduleHttpRequest>(request =>
                request.Day == new DateTimeOffset(2027, 3, 15, 0, 0, 0, TimeSpan.Zero)
                && request.StartsAt == new TimeSpan(9, 0, 0)
                && request.EndsAt == new TimeSpan(12, 0, 0)))));
    }

    /// <summary>
    /// Adding a day sends the day and hours the trainer chose, and asks the page to read again.
    /// </summary>
    [Fact]
    public void AddingADay_SendsWhatWasChosen_AndAsksThePageToReadAgain()
    {
        var session = TrainingSessionSamples.Draft(Guid.CreateVersion7());
        var dialogs = new Mock<IDialogService>();
        var reference = new Mock<IDialogReference>();
        reference
            .Setup(dialog => dialog.Result)
            .Returns(Task.FromResult<DialogResult?>(DialogResult.Ok(
                new OccurrenceChoice(new DateTime(2027, 3, 16), new TimeSpan(13, 30, 0), new TimeSpan(17, 0, 0)))));
        dialogs
            .Setup(service => service.ShowAsync<OccurrenceDialog>(It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(reference.Object);
        Services.AddSingleton(dialogs.Object);
        var changed = 0;
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Editable, true)
            .Add(view => view.Changed, () => changed++));

        planning.Find(".th-planning-add").Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.PlanTrainingOccurrenceAsync(
            session.Id,
            It.Is<PlanTrainingOccurrenceHttpRequest>(request =>
                request.Day == new DateTimeOffset(2027, 3, 16, 0, 0, 0, TimeSpan.Zero)
                && request.StartsAt == new TimeSpan(13, 30, 0)
                && request.EndsAt == new TimeSpan(17, 0, 0)))));
        changed.Should().Be(1);
        Shown().Should().Contain(snackbar => snackbar.Message == "Day added.");
    }

    /// <summary>Removing a day asks first, then removes it on the version read.</summary>
    [Fact]
    public async Task RemovingADay_AsksFirst_ThenRemovesItOnTheVersionRead()
    {
        var session = TrainingSessionSamples.Draft(Guid.CreateVersion7());
        var dialogs = Render<MudDialogProvider>();
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v2\"")
            .Add(view => view.Editable, true));

        await planning.InvokeAsync(() => planning.Find(".th-planning-remove").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Remove this day?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Remove").Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.RemoveTrainingOccurrenceAsync(
            session.Id, session.Occurrences.Single().Id, "\"v2\"")));
    }

    /// <summary>
    /// A day somebody enrolled for is rescheduled rather than moved: the dialog starts from its
    /// Brussels hours, and the reason and note chosen are sent with the new day.
    /// </summary>
    [Fact]
    public void ADaySomebodyEnrolledFor_IsRescheduledWithItsReasonAndNote()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        var occurrence = session.Occurrences[0];
        var dialogs = new Mock<IDialogService>();
        var reference = new Mock<IDialogReference>();
        reference
            .Setup(dialog => dialog.Result)
            .Returns(Task.FromResult<DialogResult?>(DialogResult.Ok(
                new RescheduleChoice(new DateTime(2027, 3, 22), new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0), "Planned", "Moved for the venue."))));
        dialogs
            .Setup(service => service.ShowAsync<RescheduleDialog>(It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(reference.Object);
        Services.AddSingleton(dialogs.Object);
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Reschedulable, true));
        planning.FindAll(".th-planning-move, .th-planning-remove, .th-planning-add").Should().BeEmpty();

        planning.FindAll(".th-planning-reschedule")[0].Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.RescheduleTrainingOccurrenceAsync(
            session.Id,
            occurrence.Id,
            It.Is<RescheduleTrainingOccurrenceHttpRequest>(request =>
                request.Day == new DateTimeOffset(2027, 3, 22, 0, 0, 0, TimeSpan.Zero)
                && request.StartsAt == new TimeSpan(9, 0, 0)
                && request.EndsAt == new TimeSpan(12, 0, 0)
                && request.Reason == "Planned"
                && request.Note == "Moved for the venue."))));
        Shown().Should().Contain(snackbar => snackbar.Message == "Day rescheduled.");
        dialogs.Verify(service => service.ShowAsync<RescheduleDialog>(
            "Reschedule this day",
            It.Is<DialogParameters>(parameters => parameters.Get<OccurrenceChoice>(nameof(RescheduleDialog.Current))
                == new OccurrenceChoice(new DateTime(2027, 3, 15), new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0))),
            It.IsAny<DialogOptions>()));
    }

    /// <summary>A day that is over is not rescheduled, so it offers no way to.</summary>
    [Fact]
    public void ADayThatIsOver_OffersNoReschedule()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Occurrences[0].StartsAt = DateTimeOffset.UtcNow.AddDays(-2);
        session.Occurrences[0].EndsAt = DateTimeOffset.UtcNow.AddDays(-2).AddHours(3);

        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Reschedulable, true));

        planning.FindAll(".th-planning-reschedule").Should().ContainSingle();
    }

    /// <summary>
    /// A day keeps its corrections beside it: what it was before, struck through, then why it moved
    /// and when that was recorded, and the trainer's own note.
    /// </summary>
    [Fact]
    public void ARescheduledDay_KeepsItsCorrectionsBesideIt()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Occurrences[0].Reschedules =
        [
            new OccurrenceRescheduleHttpResponse
            {
                PreviousStartsAt = new DateTimeOffset(2027, 3, 8, 8, 0, 0, TimeSpan.Zero),
                PreviousEndsAt = new DateTimeOffset(2027, 3, 8, 11, 0, 0, TimeSpan.Zero),
                StartsAt = TrainingSessionSamples.StartsAt,
                EndsAt = TrainingSessionSamples.StartsAt.AddHours(3),
                Reason = "Unforeseen",
                RescheduledAt = new DateTimeOffset(2027, 3, 7, 18, 0, 0, TimeSpan.Zero),
                Note = "Burst pipe."
            },
            new OccurrenceRescheduleHttpResponse
            {
                PreviousStartsAt = new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero),
                PreviousEndsAt = new DateTimeOffset(2027, 3, 1, 11, 0, 0, TimeSpan.Zero),
                StartsAt = new DateTimeOffset(2027, 3, 8, 8, 0, 0, TimeSpan.Zero),
                EndsAt = new DateTimeOffset(2027, 3, 8, 11, 0, 0, TimeSpan.Zero),
                Reason = "Planned",
                RescheduledAt = new DateTimeOffset(2027, 2, 20, 9, 0, 0, TimeSpan.Zero)
            }
        ];

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-reschedule").Should().HaveCount(2);
        planning.FindAll(".th-reschedule-previous")[0].TextContent.Trim().Should().StartWith("Was ").And.EndWith("09:00 – 12:00");
        planning.FindAll(".th-reschedule-reason-text").Select(line => line.TextContent.Trim())
            .Should().SatisfyRespectively(
                first => first.Should().StartWith("Unforeseen move, recorded on "),
                second => second.Should().StartWith("Planned move, recorded on "));
        planning.Find(".th-reschedule-note-text").TextContent.Trim().Should().Be("Your note: Burst pipe.");
    }

    /// <summary>A session read only shows its days and offers no way to change them.</summary>
    [Fact]
    public void AFrozenSession_ShowsItsDaysOnly()
    {
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1))
            .Add(view => view.Editable, false));

        planning.FindAll(".th-planning-day").Should().HaveCount(2);
        planning.FindAll(".th-planning-move, .th-planning-remove, .th-planning-add").Should().BeEmpty();
    }
}
