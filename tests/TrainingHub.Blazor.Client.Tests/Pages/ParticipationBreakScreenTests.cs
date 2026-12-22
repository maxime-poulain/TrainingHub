using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// A break from a session in My enrollments: asked for with every date in sight, followed, taken
/// back and ended early, with the seat kept throughout (ADR 0199).
/// </summary>
public sealed class ParticipationBreakScreenTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _enrollments = new();

    // Five weekly classes, the first one three days away. The last is left to come back for.
    private readonly EnrollmentOccurrenceHttpResponse[] _classes =
        [.. Enumerable.Range(0, 5).Select(week => AClass(DateTimeOffset.UtcNow.AddDays(3 + (7 * week)), canTakeBreak: week is > 0 and < 4))];

    /// <summary>Registers the enrollment client.</summary>
    public ParticipationBreakScreenTests() => Services.AddSingleton(_enrollments.Object);

    /// <summary>ENR-67. Every class between the two choices is shown and sent, each with the start displayed.</summary>
    [Theory]
    [InlineData("en", "Ask for a break", "Classes you will miss: 2", "Request sent. Nothing changes until your trainer answers.")]
    [InlineData("fr", "Demander une pause", "Séances que vous manquerez : 2", "Demande envoyée. Rien ne change tant que votre formateur n’a pas répondu.")]
    [InlineData("ru", "Попросить о перерыве", "Вы пропустите занятий: 2", "Запрос отправлен. Ничего не изменится, пока преподаватель не ответит.")]
    public Task AskingForABreak_ShowsEveryDate_ThenSendsTheStartsShown(string culture, string action, string count, string sent) => In(culture, async () =>
    {
        var missed = _classes[1..3];
        var before = AnEnrollment(canRequest: true);
        var after = AnEnrollment(ABreak("Requested", missed, _classes[3]));
        after.Id = before.Id;
        Reading(before, after);

        var (page, dialogs) = await OpenRequestAsync(action);
        dialogs.Find(".th-break-send").HasAttribute("disabled").Should().BeTrue();
        dialogs.FindAll(".th-break-hint").Should().ContainSingle();
        await ChooseAsync(dialogs, _classes[1], _classes[3]);

        dialogs.Find(".th-break-count").TextContent.Trim().Should().Be(count);
        dialogs.FindAll(".th-break-day").Select(ticket => ticket.QuerySelector(".th-visually-hidden")!.TextContent).Should().Equal(
            SessionTimes.Day(_classes[1].StartsAt), SessionTimes.Day(_classes[2].StartsAt));
        dialogs.Find(".th-break-return-day").TextContent.Should().Contain(SessionTimes.Day(_classes[3].StartsAt));
        dialogs.Find(".th-break-send").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(sent));
        page.WaitForAssertion(() => page.FindAll(".th-break-Requested").Should().ContainSingle());
        page.FindAll(".th-enrollment-break").Should().BeEmpty();
        _enrollments.Verify(client => client.RequestParticipationBreakAsync(before.Id, It.Is<RequestParticipationBreakHttpRequest>(request =>
            request.Occurrences.Select(named => named.TrainingOccurrenceId).SequenceEqual(missed.Select(day => day.Id))
            && request.Occurrences.Select(named => named.ExpectedStart).SequenceEqual(missed.Select(day => day.StartsAt))
            && request.ReturnOccurrence.TrainingOccurrenceId == _classes[3].Id
            && request.ReturnOccurrence.ExpectedStart == _classes[3].StartsAt)), Times.Once);
    });

    /// <summary>What a break is and is not is read before the choice, and an absence it would remove is named.</summary>
    [Fact]
    public async Task TheRequest_SaysWhatABreakChanges()
    {
        _classes[2].AbsenceStatus = "Reported";
        Reading(AnEnrollment(canRequest: true));

        var (_, dialogs) = await OpenRequestAsync();
        dialogs.Find(".th-break-consequences").TextContent.Should()
            .Contain("Nothing changes until your trainer approves").And.Contain("You keep your seat")
            .And.Contain("not an absence").And.Contain("no refund").And.NotContain("absence you reported");
        await ChooseAsync(dialogs, _classes[1], _classes[2]);
        dialogs.FindAll(".th-break-removes-absence").Should().BeEmpty();
        await ChooseAsync(dialogs, _classes[1], _classes[3]);

        dialogs.FindAll(".th-break-removes-absence").Should().ContainSingle();
    }

    /// <summary>
    /// The choices are the classes the API lets a break cover and the later ones. A return that no
    /// longer follows the first class missed is asked again.
    /// </summary>
    [Fact]
    public async Task TheChoices_StayInOrder()
    {
        Reading(AnEnrollment(canRequest: true));
        var (_, dialogs) = await OpenRequestAsync();

        Options(dialogs, 0).Should().Equal(_classes[1].Id, _classes[2].Id, _classes[3].Id);
        await ChooseAsync(dialogs, _classes[1], _classes[2]);
        Options(dialogs, 1).Should().Equal(_classes[2].Id, _classes[3].Id, _classes[4].Id);
        await ChooseFirstAsync(dialogs, _classes[3]);

        Options(dialogs, 1).Should().Equal(_classes[4].Id);
        dialogs.FindAll(".th-break-day, .th-break-return-day").Should().BeEmpty();
        dialogs.Find(".th-break-send").HasAttribute("disabled").Should().BeTrue();
    }

    /// <summary>Canceling the dialog sends nothing and leaves the enrollment as it was.</summary>
    [Fact]
    public async Task CancelingTheRequest_SendsNothing()
    {
        Reading(AnEnrollment(canRequest: true));
        var (page, dialogs) = await OpenRequestAsync();
        await ChooseAsync(dialogs, _classes[1], _classes[3]);

        dialogs.Find(".th-break-cancel").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-break-send").Should().BeEmpty());
        page.FindAll(".th-enrollment-break").Should().ContainSingle();
        _enrollments.Verify(client => client.RequestParticipationBreakAsync(
            It.IsAny<Guid>(), It.IsAny<RequestParticipationBreakHttpRequest>()), Times.Never);
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Once);
    }

    /// <summary>A refusal, an outage and a class already begun each explain themselves over the list read again.</summary>
    [Theory]
    [InlineData(409, "Enrollment.BreakChanged", "The date of a class changed.")]
    [InlineData(400, "TrainingSession.OccurrenceStarted", "A class of this break has started. Ask again with later classes.")]
    [InlineData(503, "", "Your request may not have reached us. Check your enrollment below before trying again.")]
    public async Task ARequestThatDidNotPass_Explains_AndReadsTheListAgain(int status, string code, string message)
    {
        var moved = AnEnrollment(canRequest: true);
        var latest = AnEnrollment(canRequest: true);
        latest.Session!.Occurrences = [.. _classes.Select(day => AClass(day.StartsAt.AddDays(1), day.CanTakeBreak))];
        Reading(moved, latest);
        _enrollments.Setup(client => client.RequestParticipationBreakAsync(moved.Id, It.IsAny<RequestParticipationBreakHttpRequest>()))
            .ThrowsAsync(status == 503 ? ApiExceptions.Unreachable() : Refusal(status, code, "The date of a class changed."));
        var (page, dialogs) = await OpenRequestAsync();
        await ChooseAsync(dialogs, _classes[1], _classes[3]);

        dialogs.Find(".th-break-send").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(message));
        page.WaitForAssertion(() => page.Find(".th-enrollment-day-time").TextContent.Should()
            .Contain(SessionTimes.Day(_classes[0].StartsAt.AddDays(1))));
        _enrollments.Verify(client => client.RequestParticipationBreakAsync(
            moved.Id, It.IsAny<RequestParticipationBreakHttpRequest>()), Times.Once);
    }

    /// <summary>The button follows the API, and disappears once every class it could begin with has started.</summary>
    [Theory]
    [InlineData(false, 1, false)]
    [InlineData(true, 1, true)]
    [InlineData(true, -1, false)]
    public void TheRequest_IsOfferedUntilTheLastClassItCouldCoverStarts(bool canRequest, int minutes, bool offered)
    {
        var enrollment = AnEnrollment(canRequest: canRequest);
        var start = DateTimeOffset.UtcNow.AddMinutes(minutes);
        enrollment.Session!.Occurrences = [AClass(start, canTakeBreak: true), AClass(start.AddDays(7), canTakeBreak: false)];
        Reading(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollments").Should().ContainSingle());
        page.FindAll(".th-enrollment-break").Should().HaveCount(offered ? 1 : 0);
    }

    /// <summary>ENR-68, ENR-71. Each state is told in the member's language, and only a pending request can be taken back.</summary>
    [Theory]
    [InlineData("en", "Requested", "Your trainer has not answered yet", true)]
    [InlineData("fr", "Requested", "Votre formateur n’a pas encore répondu", true)]
    [InlineData("ru", "Requested", "Преподаватель ещё не ответил", true)]
    [InlineData("en", "Lapsed", "not answered before the first class", true)]
    [InlineData("fr", "Lapsed", "restée sans réponse", true)]
    [InlineData("en", "Refused", "Refused by your trainer on", true)]
    [InlineData("ru", "Refused", "Преподаватель отказал", true)]
    [InlineData("en", "Approved", "Approved by your trainer on", false)]
    [InlineData("en", "Ended", "Your break is over.", false)]
    public Task EachState_SaysWhereTheBreakStands(string culture, string status, string words, bool listsClasses) => In(culture, () =>
    {
        Reading(AnEnrollment(ABreak(status, _classes[1..3], _classes[3])));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find($".th-break-{status}").TextContent.Should().Contain(words));
        page.FindAll(".th-break-classes li").Should().HaveCount(listsClasses ? 2 : 0);
        page.FindAll(".th-break-return").Should().HaveCount(listsClasses ? 1 : 0);
        page.FindAll(".th-break-retract").Should().HaveCount(status == "Requested" ? 1 : 0);
        page.FindAll(".th-break-stale, .th-break-return-early, .th-enrollment-day-break").Should().BeEmpty();
        return Task.CompletedTask;
    });

    /// <summary>A request taken back, an unknown state and an enrollment that ended leave nothing to follow.</summary>
    [Theory]
    [InlineData("Retracted", "Confirmed")]
    [InlineData("SomethingNew", "Confirmed")]
    [InlineData("Refused", "Withdrawn")]
    public void ABreakWithNothingToFollow_IsNotShown(string breakStatus, string enrollmentStatus)
    {
        var enrollment = AnEnrollment(ABreak(breakStatus, _classes[1..2], _classes[2]));
        enrollment.Status = enrollmentStatus;
        Reading(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollments").Should().ContainSingle());
        page.FindAll(".th-break").Should().BeEmpty();
    }

    /// <summary>A class that moved or lost its date since the request makes it stale, and the participant reads what to do.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClassChangedSinceTheRequest_SaysToAskAgain(bool postponed)
    {
        var asked = ABreak("Requested", _classes[1..3], _classes[3]);
        if (postponed)
        {
            _classes[2].Postponed = true;
        }
        else
        {
            _classes[3].StartsAt = _classes[3].StartsAt.AddHours(1);
        }

        Reading(AnEnrollment(asked));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-break-stale").TextContent.Should().Contain("Take it back and ask again"));
        page.FindAll(".th-break-retract").Should().ContainSingle();
    }

    /// <summary>
    /// ENR-70. A class missed is marked, keeps its seat in view, and offers neither a change, nor an
    /// absence report, nor the place to go to. The class of the return offers all of it.
    /// </summary>
    [Fact]
    public void AClassOnBreak_IsMarked_AndOffersNothingToAttendIt()
    {
        var enrollment = AnApprovedEnrollment();
        enrollment.Session!.Mode = "Hybrid";
        enrollment.Session.Occurrences = [_classes[1], _classes[3]];
        foreach (var day in enrollment.Session.Occurrences)
        {
            day.VenueChanged = true;
            day.Access = new SessionAccessHttpResponse { Street = "Rue Neuve 1", City = "Brussels", PostalCode = "1000" };
        }

        Reading(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day").Should().HaveCount(2));
        var missed = page.FindAll(".th-enrollment-day")[0];
        missed.QuerySelector(".th-enrollment-day-break")!.TextContent.Trim().Should().Be("On break");
        missed.QuerySelector(".th-enrollment-day-seat")!.TextContent.Trim().Should().Be("On site");
        missed.QuerySelectorAll(".th-enrollment-day-change, .th-enrollment-day-deadline, .th-enrollment-day-closed, .th-absence-change, .th-enrollment-day-place")
            .Should().BeEmpty();
        var back = page.FindAll(".th-enrollment-day")[1];
        back.QuerySelectorAll(".th-enrollment-day-break").Should().BeEmpty();
        back.QuerySelectorAll(".th-enrollment-day-change, .th-absence-change, .th-enrollment-day-place").Should().HaveCount(3);
        page.Find(".th-break-resumes").TextContent.Should().Contain(SessionTimes.Day(_classes[3].StartsAt));
    }

    /// <summary>With no dated class left to come back for, the return is told without inventing a date.</summary>
    [Fact]
    public void AReturnWithoutADate_SaysSo()
    {
        var enrollment = AnApprovedEnrollment();
        enrollment.ParticipationBreak!.ResumesAt = null;
        Reading(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-break-resumes").TextContent.Trim()
            .Should().Be("You come back at the next class to get a date."));
    }

    /// <summary>A break the participant ended says on which day.</summary>
    [Fact]
    public void ABreakEndedEarly_SaysWhen()
    {
        var ended = ABreak("Ended", _classes[1..3], _classes[3]);
        ended.EndedAt = new DateTimeOffset(2027, 2, 1, 23, 30, 0, TimeSpan.Zero);
        Reading(AnEnrollment(ended));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-break-standing").TextContent.Trim()
            .Should().Be($"Your break ended early, on {SessionTimes.Day(ended.EndedAt.Value)}."));
    }

    /// <summary>ENR-72. Taking back a request asks first. A request the trainer answered meanwhile explains itself.</summary>
    [Theory]
    [InlineData(true, null, "Request taken back. Your classes stay as planned.")]
    [InlineData(true, "This request no longer awaits an answer.", "This request no longer awaits an answer.")]
    [InlineData(false, null, null)]
    public async Task TakingBackARequest_AsksFirst(bool confirm, string? refusal, string? message)
    {
        var pending = AnEnrollment(ABreak("Requested", _classes[1..3], _classes[3]));
        Reading(pending, AnEnrollment(canRequest: true));
        if (refusal is not null)
        {
            _enrollments.Setup(client => client.RetractParticipationBreakAsync(pending.Id))
                .ThrowsAsync(Refusal(409, "Enrollment.BreakChanged", refusal));
        }

        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-break-retract").Should().ContainSingle());
        await page.InvokeAsync(() => page.Find(".th-break-retract").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Take back your request for a break?"));
        _enrollments.Verify(client => client.RetractParticipationBreakAsync(It.IsAny<Guid>()), Times.Never);
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == (confirm ? "Take back the request" : "Cancel")).Click();

        if (confirm)
        {
            page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(message));
            page.WaitForAssertion(() => page.FindAll(".th-break").Should().BeEmpty());
        }

        _enrollments.Verify(client => client.RetractParticipationBreakAsync(pending.Id), confirm ? Times.Once() : Times.Never());
        _enrollments.Verify(client => client.GetMineAsync(1, null), confirm ? Times.Exactly(2) : Times.Once());
    }

    /// <summary>
    /// ENR-72, AC-ENR-60. The confirmation names the classes given back alone: one already begun
    /// stays on break, and one without a date is told as such.
    /// </summary>
    [Theory]
    [InlineData(true, 204)]
    [InlineData(true, 409)]
    [InlineData(true, 503)]
    [InlineData(false, 0)]
    public async Task ReturningEarly_NamesTheClassesGivenBack(bool confirm, int answer)
    {
        var enrollment = AnApprovedEnrollment();
        _classes[0].StartsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        _classes[0].OnBreak = true;
        _classes[2].Postponed = true;
        enrollment.ParticipationBreak = ABreak("Approved", _classes[0..3], _classes[3]);
        Reading(enrollment, AnEnrollment(canRequest: true));
        if (answer is 409 or 503)
        {
            _enrollments.Setup(client => client.ReturnFromParticipationBreakAsync(enrollment.Id))
                .ThrowsAsync(answer == 409 ? Refusal(409, "Enrollment.BreakChanged", "You are not on break.") : ApiExceptions.Unreachable());
        }

        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-break-return-early").Should().ContainSingle());
        await page.InvokeAsync(() => page.Find(".th-break-return-early").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-return-confirm").Should().ContainSingle());

        dialogs.Markup.Should().Contain("Return early to “Event storming”?").And.Contain("Classes you get back: 2");
        dialogs.FindAll(".th-return-day").Should().ContainSingle().Which.TextContent.Should().Contain(SessionTimes.Day(_classes[1].StartsAt));
        dialogs.Find(".th-return-pending").TextContent.Should().Contain(SessionTimes.Day(_classes[2].StartsAt)).And.Contain("New date pending.");
        dialogs.Find(confirm ? ".th-return-confirm" : ".th-return-cancel").Click();

        if (confirm)
        {
            page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(answer switch
            {
                409 => "You are not on break.",
                503 => "The change may not have reached us. Check your break below before trying again.",
                _ => "Your break is over. You are expected at these classes again."
            }));
            page.WaitForAssertion(() => page.FindAll(".th-break").Should().BeEmpty());
        }
        else
        {
            dialogs.WaitForAssertion(() => dialogs.FindAll(".th-return-confirm").Should().BeEmpty());
        }

        _enrollments.Verify(client => client.ReturnFromParticipationBreakAsync(enrollment.Id), confirm ? Times.Once() : Times.Never());
        _enrollments.Verify(client => client.GetMineAsync(1, null), confirm ? Times.Exactly(2) : Times.Once());
    }

    /// <summary>Once the last class of the break has begun, or the API says so, there is nothing to return to.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithNothingToGiveBack_NoReturnIsOffered(bool begun)
    {
        var enrollment = AnApprovedEnrollment();
        enrollment.CanReturnFromBreak = begun;
        if (begun)
        {
            _classes[1].StartsAt = DateTimeOffset.UtcNow.AddMinutes(-2);
            _classes[2].StartsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        }

        Reading(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-break-Approved").Should().ContainSingle());
        page.FindAll(".th-break-return-early").Should().BeEmpty();
    }

    /// <summary>While a change is on its way, no second one can be sent.</summary>
    [Fact]
    public async Task ARequestOnItsWay_BlocksTheOtherActions()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enrollment = AnEnrollment(canRequest: true);
        Reading(enrollment);
        _enrollments.Setup(client => client.RequestParticipationBreakAsync(enrollment.Id, It.IsAny<RequestParticipationBreakHttpRequest>()))
            .Returns(pending.Task);
        var (page, dialogs) = await OpenRequestAsync();
        await ChooseAsync(dialogs, _classes[1], _classes[2]);

        dialogs.Find(".th-break-send").Click();

        page.WaitForAssertion(() => page.Find(".th-enrollment-break").HasAttribute("disabled").Should().BeTrue());
        await page.InvokeAsync(pending.SetResult);
        page.WaitForAssertion(() => page.Find(".th-enrollment-break").HasAttribute("disabled").Should().BeFalse());
    }

    /// <summary>A class moved during the break and declined for good is not listed among those still attended.</summary>
    [Fact]
    public async Task DecliningAMovedClass_LeavesTheClassesOnBreakOutOfThoseAttended()
    {
        var enrollment = AnApprovedEnrollment();
        _classes[4].CanDecline = true;
        Reading(enrollment);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-decline").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-day-decline").Click());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-decline-remaining").Should().HaveCount(2));
        dialogs.FindAll(".th-decline-remaining").Select(line => line.TextContent).Should()
            .NotContain(line => line.Contains(SessionTimes.Day(_classes[1].StartsAt)) || line.Contains(SessionTimes.Day(_classes[2].StartsAt)));
    }

    private static async Task In(string culture, Func<Task> fact)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            await fact();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private async Task<(IRenderedComponent<Enrollments> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenRequestAsync(
        string action = "Ask for a break")
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.Find(".th-enrollment-break").TextContent.Trim().Should().Be(action));

        await page.InvokeAsync(() => page.Find(".th-enrollment-break").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-break-send").Should().ContainSingle());
        return (page, dialogs);
    }

    private static Task ChooseFirstAsync(IRenderedComponent<MudDialogProvider> dialogs, EnrollmentOccurrenceHttpResponse first) =>
        dialogs.InvokeAsync(() => dialogs.FindComponents<MudSelect<Guid?>>()[0].Instance.ValueChanged.InvokeAsync(first.Id));

    private static async Task ChooseAsync(
        IRenderedComponent<MudDialogProvider> dialogs, EnrollmentOccurrenceHttpResponse first, EnrollmentOccurrenceHttpResponse back)
    {
        await ChooseFirstAsync(dialogs, first);
        await dialogs.InvokeAsync(() => dialogs.FindComponents<MudSelect<Guid?>>()[1].Instance.ValueChanged.InvokeAsync(back.Id));
    }

    private static IEnumerable<Guid?> Options(IRenderedComponent<MudDialogProvider> dialogs, int select) =>
        dialogs.FindComponents<MudSelect<Guid?>>()[select].FindComponents<MudSelectItem<Guid?>>().Select(item => item.Instance.Value);

    // The first answer, then the second for every later read.
    private void Reading(EnrollmentHttpResponse first, EnrollmentHttpResponse? then = null)
    {
        var reads = 0;
        _enrollments.Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>())).ReturnsAsync(() =>
            new PagedHttpResponseOfEnrollmentHttpResponse
            {
                Items = [reads++ == 0 ? first : then ?? first],
                Page = 1,
                TotalCount = 1,
                TotalPages = 1
            });
    }

    private EnrollmentHttpResponse AnApprovedEnrollment()
    {
        _classes[1].OnBreak = true;
        _classes[2].OnBreak = true;
        var enrollment = AnEnrollment(ABreak("Approved", _classes[1..3], _classes[3]));
        enrollment.CanReturnFromBreak = true;
        enrollment.ParticipationBreak!.ResumesAt = _classes[3].StartsAt;
        return enrollment;
    }

    private static ParticipationBreakHttpResponse ABreak(
        string status, IEnumerable<EnrollmentOccurrenceHttpResponse> missed, EnrollmentOccurrenceHttpResponse back) => new()
        {
            BreakStatus = status,
            RequestedAt = DateTimeOffset.UtcNow.AddDays(-2),
            DecidedAt = status is "Refused" or "Approved" ? DateTimeOffset.UtcNow.AddDays(-1) : null,
            Occurrences = [.. missed.Select(AsAsked)],
            ReturnOccurrence = AsAsked(back)
        };

    private static BreakOccurrenceHttpResponse AsAsked(EnrollmentOccurrenceHttpResponse day) =>
        new() { TrainingOccurrenceId = day.Id, StartsAt = day.StartsAt };

    private EnrollmentHttpResponse AnEnrollment(ParticipationBreakHttpResponse? taken = null, bool canRequest = false) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingSessionId = Guid.CreateVersion7(),
        Seat = "Onsite",
        AgreedTitle = "Event storming",
        AgreedPrice = new TrainingSessionPriceHttpResponse { AmountExcludingVat = 100, AmountIncludingVat = 121 },
        EnrolledAt = DateTimeOffset.UtcNow.AddDays(-10),
        Status = "Confirmed",
        IsActive = true,
        CanRequestBreak = canRequest,
        ParticipationBreak = taken,
        Session = new EnrollmentSessionHttpResponse
        {
            Id = Guid.CreateVersion7(),
            TrainingId = Guid.CreateVersion7(),
            TrainingTitle = "Event storming",
            TrainingIsOnOffer = true,
            Status = "Published",
            Mode = "Onsite",
            Occurrences = [.. _classes]
        }
    };

    private static EnrollmentOccurrenceHttpResponse AClass(DateTimeOffset startsAt, bool canTakeBreak) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3),
        Seat = "Onsite",
        SeatChangesUntil = startsAt.AddHours(-48),
        CanTakeBreak = canTakeBreak
    };

    private static ApiException<ProblemDetails> Refusal(int status, string code, string message)
    {
        var refusal = ApiExceptions.Refused(status, message);
        refusal.Result.AdditionalProperties["domainErrors"] =
            JsonSerializer.SerializeToElement(new[] { new { errorCode = code, errorMessage = message } });
        return refusal;
    }
}
