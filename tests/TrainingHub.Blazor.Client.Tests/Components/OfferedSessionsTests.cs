using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>
/// The sessions under a catalog sheet, as a visitor and as a member see them (ADR 0128).
/// </summary>
public sealed class OfferedSessionsTests : ComponentTest
{
    private static readonly Guid TrainingId = Guid.CreateVersion7();

    private readonly Mock<IOfferedSessionClient> _sessions = new();
    private readonly Mock<IEnrollmentClient> _enrollments = new();
    private readonly Mock<IDialogService> _dialogs = new();

    /// <summary>Registers the offer's client and the dialogs.</summary>
    public OfferedSessionsTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(_enrollments.Object);
        Services.AddSingleton(_dialogs.Object);
    }

    /// <summary>
    /// A visitor reads when, how, where, the price and the seats left, and is sent to sign in and
    /// brought back to this training.
    /// </summary>
    [Fact]
    public void AVisitor_ReadsTheSession_AndIsSentToSignIn()
    {
        AddAuthorization();
        Offering(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-offered-session").Should().ContainSingle());
        list.Find(".th-offered-mode").TextContent.Trim().Should().Be("On site or remote");
        list.Find(".th-offered-price").TextContent.Trim().Should().Be("544.50 € incl. VAT (450.00 € excl. VAT)");
        list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("Seats left on site: 3");
        list.Find(".th-offered-remote").TextContent.Trim().Should().Be("Remote: no limit on seats");
        list.Find(".th-offered-sign-in").GetAttribute("href")
            .Should().Be($"/login?returnUrl=%2Fcatalog%2F{TrainingId}");
        list.FindAll(".th-offered-enroll").Should().BeEmpty();
    }

    /// <summary>SES-29. A class held elsewhere says in which city, and at which venue when it has a name.</summary>
    /// <param name="venue">What the other place is called, or none.</param>
    /// <param name="place">How the place reads.</param>
    [Theory]
    [InlineData("The Annex", "This class is held elsewhere: The Annex, Ghent")]
    [InlineData(null, "This class is held elsewhere: Ghent")]
    public void AMovedClass_SaysWhereItIsHeld(string? venue, string place)
    {
        AddAuthorization();
        var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3);
        session.Occurrences[0].MovedToCity = "Ghent";
        session.Occurrences[0].MovedToVenue = venue;
        Offering(session);

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-moved").TextContent.Trim().Should().Be(place));
    }

    /// <summary>A member is offered to enroll once enrollment has opened.</summary>
    [Fact]
    public void AMember_IsOfferedToEnroll()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorized("grace");
        authorization.SetPolicies(SessionPolicies.Member);
        Offering(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-enroll").HasAttribute("disabled").Should().BeFalse());
        list.FindAll(".th-offered-sign-in").Should().BeEmpty();
    }

    /// <summary>
    /// Before enrollment opens, the reader learns the day and the time it does, in Brussels time,
    /// and cannot enroll yet.
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="opening">How the opening is worded.</param>
    [Theory]
    [InlineData("en", "Enrollment opens on {0} at {1}.")]
    [InlineData("fr", "Les inscriptions ouvrent le {0} à {1}.")]
    [InlineData("ru", "Открытие записи: {0} в {1}.")]
    public void BeforeTheOpening_TheDayAndTheTimeAreSaid_AndNobodyEnrolls(string culture, string opening)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var authorization = AddAuthorization();
            authorization.SetAuthorized("grace");
            authorization.SetPolicies(SessionPolicies.Member);
            var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3);
            session.EnrollmentOpensAt = DateTimeOffset.UtcNow.AddDays(3);
            Offering(session);

            var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

            list.WaitForAssertion(() => list.Find(".th-offered-window").TextContent.Trim().Should().Be(string.Format(
                CultureInfo.InvariantCulture,
                opening,
                SessionTimes.Day(session.EnrollmentOpensAt),
                SessionTimes.Time(session.EnrollmentOpensAt))));
            list.Find(".th-offered-enroll").HasAttribute("disabled").Should().BeTrue();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// Before enrollment opens, no seat is announced as left: members of an earlier waiting list are
    /// served first and nobody else is told. A room whose seats are all taken still reads as full (WAI-08).
    /// </summary>
    /// <param name="onsiteLeft">The seats nobody has taken.</param>
    /// <param name="seats">What the page says of the room.</param>
    [Theory]
    [InlineData(3, new string[0])]
    [InlineData(0, new[] { "On site: Full" })]
    public void BeforeTheOpening_NoSeatIsAnnouncedAsLeft(int onsiteLeft, string[] seats)
    {
        AddAuthorization();
        var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft);
        session.EnrollmentOpensAt = DateTimeOffset.UtcNow.AddDays(3);
        Offering(session);

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-offered-session").Should().ContainSingle());
        list.FindAll(".th-offered-onsite").Select(line => line.TextContent.Trim()).Should().Equal(seats);
        list.FindAll(".th-waiting-list, .th-my-priority").Should().BeEmpty();
    }

    /// <summary>
    /// A member finds the way back to their own request, whatever became of its session: a seat held, a
    /// priority kept or a request still waiting.
    /// </summary>
    /// <param name="situation">What became of the request.</param>
    /// <param name="sentence">What the member reads.</param>
    [Theory]
    [InlineData("held", "A seat is held for you until Friday, 07 May 2027 at 10:00 (Brussels time).")]
    [InlineData("kept", "You keep your priority for the next session of this training until")]
    [InlineData("waiting", "You are waiting for a seat in a session of this training.")]
    public void AMember_FindsTheirOwnRequest_EvenWithoutASessionOnOffer(string situation, string sentence)
    {
        SignInAsAMember();
        var waited = Guid.CreateVersion7();
        _enrollments.Setup(client => client.GetWaitingPriorityAsync(TrainingId)).ReturnsAsync(new WaitingPriorityHttpResponse
        {
            TrainingSessionId = waited,
            WaitingEntryId = Guid.CreateVersion7(),
            ExpiresAt = situation == "held" ? new DateTimeOffset(2027, 5, 7, 8, 0, 0, TimeSpan.Zero) : null,
            PriorityUntil = situation == "kept" ? new DateTimeOffset(2028, 3, 1, 8, 0, 0, TimeSpan.Zero) : null
        });
        Offering();

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-my-priority").TextContent.Trim().Should().StartWith(sentence));
        list.Find(".th-my-request").GetAttribute("href").Should().Be($"/waiting-list/{waited}");
        list.FindAll(".th-offered-sessions-none").Should().ContainSingle();
    }

    /// <summary>The deadline of a seat held reads as a day and a time, in every language.</summary>
    /// <param name="culture">The language of the page.</param>
    /// <param name="held">How the seat is announced.</param>
    [Theory]
    [InlineData("en", "A seat is held for you until Friday, May 7, 2027 at 10:00 AM (Brussels time).")]
    [InlineData("fr", "Une place vous est réservée jusqu’au vendredi 7 mai 2027 à 10:00 (heure de Bruxelles).")]
    [InlineData("ru", "Место зарезервировано для вас. Крайний срок ответа: пятница, 7 мая 2027 г. в 10:00 (брюссельское время).")]
    public void ASeatHeld_SaysItsDeadlineAsADayAndATime(string culture, string held)
    {
        var (language, format) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            SignInAsAMember();
            var seat = AHeldSeat();
            seat.ExpiresAt = seat.ExpiresAt!.Value.AddSeconds(33);
            _enrollments.Setup(client => client.GetWaitingPriorityAsync(TrainingId)).ReturnsAsync(seat);
            Offering();

            var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

            list.WaitForAssertion(() => list.Find(".th-my-priority p").TextContent.Trim()
                .Replace('\u202f', ' ').Replace('\u00a0', ' ').Should().Be(held));
            Stylesheet.HasABrassFocus(".th-my-priority .mud-button-root").Should().BeTrue();
        }
        finally
        {
            (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture) = (language, format);
        }
    }

    /// <summary>
    /// The page of the training asks again each time it opens, so a member back from declining their seat finds
    /// no notice of it, without reloading the application (WAI-14).
    /// </summary>
    [Fact]
    public void BackFromDecliningTheSeat_NothingIsAnnounced()
    {
        SignInAsAMember();
        _enrollments.SetupSequence(client => client.GetWaitingPriorityAsync(TrainingId))
            .ReturnsAsync(AHeldSeat()).ReturnsAsync((WaitingPriorityHttpResponse)null!);
        Offering();
        var before = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));
        before.WaitForAssertion(() => before.FindAll(".th-my-priority").Should().ContainSingle());

        var after = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        after.WaitForAssertion(() => _enrollments.Verify(client => client.GetWaitingPriorityAsync(TrainingId), Times.Exactly(2)));
        after.WaitForAssertion(() => after.FindAll(".th-offered-sessions-none").Should().ContainSingle());
        after.FindAll(".th-my-priority").Should().BeEmpty();
    }

    /// <summary>
    /// A member without a request reads the sessions alone, and so does one whose request cannot be read.
    /// </summary>
    /// <param name="unreachable">Whether the read failed, or answered that there is nothing.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutARequest_TheSessionsAreReadAlone(bool unreachable)
    {
        SignInAsAMember();
        _enrollments.Setup(client => client.GetWaitingPriorityAsync(TrainingId))
            .ThrowsAsync(unreachable ? ApiExceptions.Unreachable() : ApiExceptions.NoContent());
        Offering(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-offered-enroll").Should().ContainSingle());
        list.FindAll(".th-my-priority, .th-offered-sessions-failed").Should().BeEmpty();
    }

    /// <summary>The sessions are shown before the member's own request is read, which joins them when it arrives.</summary>
    [Fact]
    public void ASlowRequest_NeverKeepsTheSessionsWaiting()
    {
        SignInAsAMember();
        var slow = new TaskCompletionSource<WaitingPriorityHttpResponse>();
        _enrollments.Setup(client => client.GetWaitingPriorityAsync(TrainingId)).Returns(slow.Task);
        Offering(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-offered-enroll").Should().ContainSingle());
        list.FindAll(".mud-skeleton, .th-my-priority").Should().BeEmpty();

        slow.SetResult(AHeldSeat());

        list.WaitForAssertion(() => list.FindAll(".th-my-priority").Should().ContainSingle());
        list.FindAll(".th-offered-enroll").Should().ContainSingle();
    }

    /// <summary>A member still finds their own request when the sessions cannot be read, or are still being read.</summary>
    /// <param name="failed">Whether the read of the sessions failed, or has not answered.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SessionsNotRead_NeverHideTheRequest(bool failed)
    {
        SignInAsAMember();
        _enrollments.Setup(client => client.GetWaitingPriorityAsync(TrainingId)).ReturnsAsync(AHeldSeat());
        _sessions.Setup(client => client.GetOfferedSessionsByTrainingAsync(TrainingId, 1, It.IsAny<int?>()))
            .Returns(failed
                ? Task.FromException<PagedHttpResponseOfOfferedSessionHttpResponse>(ApiExceptions.Unreachable())
                : new TaskCompletionSource<PagedHttpResponseOfOfferedSessionHttpResponse>().Task);

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-my-priority").Should().ContainSingle());
        list.WaitForAssertion(() => list.FindAll(".th-offered-sessions-failed").Should().HaveCount(failed ? 1 : 0));
    }

    /// <summary>
    /// Enrolling ends the priority, so the alert goes away with the next read, and an answer to the earlier
    /// read that arrives last never brings it back.
    /// </summary>
    /// <param name="late">Whether the first read answers only after the second.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnceEnrolled_TheRequestIsGone_WhateverAnEarlierReadAnswers(bool late)
    {
        SignInAsAMember();
        var first = new TaskCompletionSource<WaitingPriorityHttpResponse>();
        _enrollments.SetupSequence(client => client.GetWaitingPriorityAsync(TrainingId))
            .Returns(first.Task).ThrowsAsync(ApiExceptions.NoContent());
        var accepted = new Mock<IDialogReference>();
        accepted.Setup(dialog => dialog.Result).ReturnsAsync(DialogResult.Ok(true));
        _dialogs.Setup(service => service.ShowAsync<EnrollDialog>(It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(accepted.Object);
        Offering(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3));
        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));
        list.WaitForAssertion(() => list.FindAll(".th-offered-enroll").Should().ContainSingle());
        if (!late)
        {
            first.SetResult(AHeldSeat());
            list.WaitForAssertion(() => list.FindAll(".th-my-priority").Should().ContainSingle());
        }

        list.Find(".th-offered-enroll").Click();
        list.WaitForAssertion(() => _enrollments.Verify(client => client.GetWaitingPriorityAsync(TrainingId), Times.Exactly(2)));
        if (late)
        {
            await list.InvokeAsync(() => first.SetResult(AHeldSeat()));
        }

        list.WaitForAssertion(() => list.FindAll(".th-my-priority").Should().BeEmpty());
    }

    /// <summary>A visitor or an administrator has no request, so none is asked for.</summary>
    /// <param name="signedIn">Whether they signed in, without being a member.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoeverIsNoMember_IsAskedForNoRequest(bool signedIn)
    {
        var authorization = AddAuthorization();
        if (signedIn)
        {
            authorization.SetAuthorized("administrator");
        }

        Offering(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-offered-session").Should().ContainSingle());
        _enrollments.Verify(client => client.GetWaitingPriorityAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>A participant changing sessions already holds a seat in the training, so no request is asked for.</summary>
    [Fact]
    public void ATransfer_AsksForNoRequest()
    {
        SignInAsAMember();
        var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3);
        Offering(session);
        var source = new EnrollmentHttpResponse { TrainingSessionId = Guid.CreateVersion7(), AgreedPrice = session.Price };

        var list = Render<OfferedSessions>(parameters => parameters
            .Add(component => component.TrainingId, TrainingId)
            .Add(component => component.TransferFrom, source));

        list.WaitForAssertion(() => list.FindAll(".th-offered-session").Should().ContainSingle());
        _enrollments.Verify(client => client.GetWaitingPriorityAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>
    /// A session held in a room alone, with every seat taken, says so and offers nobody a way in.
    /// </summary>
    [Fact]
    public void AFullSession_SaysSo_AndOffersNoWayIn()
    {
        AddAuthorization();
        Offering(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 0));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-full").TextContent.Trim().Should().Be("Full"));
        list.FindAll(".th-offered-sign-in").Should().BeEmpty();
    }

    /// <summary>
    /// A full room beside a remote room does not close the session: it says the room is full, and
    /// still offers a way in.
    /// </summary>
    [Fact]
    public void AFullRoomBesideARemoteRoom_StillOffersAWayIn()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorized("grace");
        authorization.SetPolicies(SessionPolicies.Member);
        Offering(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 0));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-enroll").HasAttribute("disabled").Should().BeFalse());
        list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("On site: Full");
        list.Find(".th-waiting-list").GetAttribute("href").Should().StartWith("/waiting-list/");
        list.FindAll(".th-offered-full").Should().BeEmpty();
    }

    /// <summary>
    /// A day awaiting a new date is offered as the former slot it is, never as a date to keep free,
    /// in every language; the day that kept its date reads as it always did (ENR-55, #310).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="former">How a former slot is worded.</param>
    [Theory]
    [InlineData("en", "Was planned for {0}, {1} – {2}. New date pending.")]
    [InlineData("fr", "Était prévue le {0}, {1} – {2}. Nouvelle date à convenir.")]
    [InlineData("ru", "Было запланировано: {0}, {1} – {2}. Новая дата уточняется.")]
    public void ADayAwaitingANewDate_IsOfferedAsAFormerSlot_InEveryLanguage(string culture, string former)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            AddAuthorization();
            var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3);
            var dated = session.Occurrences.Single();
            var undated = new SessionOccurrenceHttpResponse
            {
                StartsAt = dated.StartsAt.AddDays(-7),
                EndsAt = dated.EndsAt.AddDays(-7),
                Postponed = true
            };
            session.Occurrences = [undated, dated];
            Offering(session);

            var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

            list.WaitForAssertion(() => list.FindAll(".th-offered-occurrence").Select(day => day.TextContent.Trim()).Should().Equal(
                string.Format(
                    CultureInfo.InvariantCulture,
                    former,
                    SessionTimes.Day(undated.StartsAt),
                    SessionTimes.Time(undated.StartsAt),
                    SessionTimes.Time(undated.EndsAt)),
                $"{SessionTimes.Day(dated.StartsAt)}, {SessionTimes.Time(dated.StartsAt)} – {SessionTimes.Time(dated.EndsAt)}"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A training offered in no session says so, and an unreachable offer says that instead.</summary>
    [Fact]
    public void NoSession_AndAnUnreachableOffer_AreToldApart()
    {
        AddAuthorization();
        Offering();

        var none = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));
        none.WaitForAssertion(() => none.FindAll(".th-offered-sessions-none").Should().ContainSingle());

        _sessions
            .Setup(client => client.GetOfferedSessionsByTrainingAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var failed = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));
        failed.WaitForAssertion(() => failed.FindAll(".th-offered-sessions-failed").Should().ContainSingle());
    }

    private static WaitingPriorityHttpResponse AHeldSeat() => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        WaitingEntryId = Guid.CreateVersion7(),
        ExpiresAt = new DateTimeOffset(2027, 5, 7, 8, 0, 0, TimeSpan.Zero)
    };

    private void SignInAsAMember()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorized("grace");
        authorization.SetPolicies(SessionPolicies.Member);
    }

    private void Offering(params OfferedSessionHttpResponse[] sessions) =>
        _sessions
            .Setup(client => client.GetOfferedSessionsByTrainingAsync(TrainingId, 1, It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [.. sessions], TotalCount = sessions.Length });
}
