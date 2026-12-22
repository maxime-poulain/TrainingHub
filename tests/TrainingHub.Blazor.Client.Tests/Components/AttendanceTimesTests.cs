using AwesomeAssertions;
using Bunit;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>One editor serves the assigned trainer and the reviewing administrator.</summary>
public sealed class AttendanceTimesTests : ComponentTest
{
    private static readonly DateTimeOffset Start = new(2027, 3, 15, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A trainer can record an arrival without supplying missing evidence.</summary>
    [Fact]
    public async Task Edit_SendsAnArrivalAloneInBrusselsTime()
    {
        CorrectAttendanceTimeHttpRequest? saved = null;
        var editor = Render<AttendanceTimes>(parameters => parameters
            .Add(view => view.StartsAt, Start)
            .Add(view => view.CanEdit, true)
            .Add(view => view.OnSave, request => { saved = request; }));

        editor.Find(".th-time-edit").Click();
        var arrival = editor.FindComponents<MudTimePicker>()[0];
        await editor.InvokeAsync(() => arrival.Instance.TimeChanged.InvokeAsync(new TimeSpan(9, 20, 0)));
        editor.Find(".th-time-add").Click();
        editor.FindAll(".th-time-remove").Should().HaveCount(2);
        editor.FindAll(".th-time-remove")[1].Click();
        editor.Find(".th-time-save").Click();

        saved!.Time.Visits.Single().From.Should().Be(Start.AddMinutes(20));
        saved.Time.Visits.Single().Until.Should().BeNull();
        saved.Time.ActualEnd.Should().BeNull();
        saved.Time.Breaks.Should().BeNull();
        saved.Time.ExpectedRevision.Should().Be(0);
        editor.Find(".th-time-cancel").Click();
        editor.FindAll(".th-time-save").Should().BeEmpty();
    }

    /// <summary>Only the administrator can revise a locked time, with a reason.</summary>
    [Fact]
    public void Edit_RequiresAReasonForAnAdministrativeCorrection()
    {
        var time = new AttendanceTimeHttpResponse
        {
            Visits = [new() { From = Start, Until = Start.AddHours(1) }],
            Breaks = [],
            ActualEnd = Start.AddHours(1),
            RecordedAt = Start.AddHours(2),
            ScheduledStart = Start,
            IsAdministrative = true
        };
        CorrectAttendanceTimeHttpRequest? saved = null;
        var trainer = Render<AttendanceTimes>(parameters => parameters
            .Add(view => view.Times, [time])
            .Add(view => view.Minutes, 60)
            .Add(view => view.CanEdit, true));
        trainer.Find(".th-time-total").TextContent.Should().Contain("60");
        trainer.FindAll(".th-time-edit").Should().BeEmpty();

        var editor = Render<AttendanceTimes>(parameters => parameters
            .Add(view => view.Times, [time])
            .Add(view => view.StartsAt, Start)
            .Add(view => view.Administrative, true)
            .Add(view => view.CanEdit, true)
            .Add(view => view.OnSave, request => { saved = request; }));
        editor.Find(".th-time-edit").Click();
        editor.Find(".th-time-save").HasAttribute("disabled").Should().BeTrue();
        editor.Find(".th-time-reason input").Input("Signed register");
        editor.Find(".th-time-save").Click();

        saved!.Reason.Should().Be("Signed register");
        saved.Time.ExpectedRevision.Should().Be(1);
        saved.Time.Breaks.Should().BeEmpty();
        saved.Time.ActualEnd.Should().Be(time.ActualEnd);
        saved.Time.Visits.Single().Until.Should().Be(time.ActualEnd);
    }
}
