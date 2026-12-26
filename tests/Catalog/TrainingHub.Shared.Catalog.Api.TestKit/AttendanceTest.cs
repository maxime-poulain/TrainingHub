using System.Globalization;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;
using static TrainingHub.Shared.Catalog.Api.TestKit.SessionJourneys;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// A trainer reaching the attendance sheet of a day of their own session, over HTTP, on both hosts
/// (ADR 0145).
/// </summary>
/// <remarks>
/// The rules are the domain's and each stack's orchestration is proven against a database in its
/// unit suite, with a clock the test moves. What only this suite proves is the chain on a real host:
/// the trainer policy, the routes, the guard that answers somebody else's session as not found, and
/// the status each refusal leaves with, and a day taken from its start to its outcome. The refusals
/// run on the system's time, against a day in the future. The days that are
/// taken send the host's clock to a morning in Brussels, plan a day that begins ten minutes later
/// and lasts ten minutes, and move the clock past its end: the host believes the day was held, and
/// nothing is written behind its back. It speaks JSON, for the reason
/// <see cref="TrainingSessionTest{TFactory}"/> gives.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class AttendanceTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource, IClockSource, IMailboxSource
{
    private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");

    /// <summary>
    /// A day that has not started has no sheet to open, and nothing is stored: the refusal says so,
    /// and the sheet reads as not found.
    /// </summary>
    [Fact]
    public async Task ADayThatHasNotStarted_HasNoSheetToOpen()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var (sessionId, dayId) = await ASessionWithADayAsync(trainer);

        var opened = await trainer.PutAsync(Sheet(sessionId, dayId), content: null);

        await ShouldBeRefusedWithAsync(opened, HttpStatusCode.BadRequest, "AttendanceSheet.NotStarted");
        (await trainer.GetAsync(Sheet(sessionId, dayId))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Somebody else's session and an occurrence the session does not have answer the same not
    /// found, whatever is asked of the sheet (ADR 0122).
    /// </summary>
    [Fact]
    public async Task ASheetOfSomebodyElsesSession_OrOfAnUnknownDay_IsNotFound_WhateverIsAskedOfIt()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var (sessionId, dayId) = await ASessionWithADayAsync(owner);
        var intruder = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var enrollmentId = Guid.NewGuid();

        var addresses = new (Func<HttpClient, Task<HttpResponseMessage>> Ask, string What)[]
        {
            (client => client.GetAsync(Sheet(sessionId, dayId)), "read"),
            (client => client.PutAsync(Sheet(sessionId, dayId), content: null), "open"),
            (client => client.PutAsJsonAsync($"{Sheet(sessionId, dayId)}/marks/{enrollmentId}", new { mark = "Present" }), "mark"),
            (client => client.PostAsync($"{Sheet(sessionId, dayId)}/close", content: null), "close"),
            (client => client.PostAsJsonAsync($"{Sheet(sessionId, dayId)}/not-given", new { cause = "Other" }), "declare")
        };

        foreach (var (ask, what) in addresses)
        {
            (await ask(intruder)).StatusCode.Should().Be(HttpStatusCode.NotFound, $"the intruder cannot {what} a sheet of somebody else's session");
        }

        (await owner.PutAsync(Sheet(sessionId, Guid.NewGuid()), content: null)).StatusCode
            .Should().Be(HttpStatusCode.NotFound, "the session has no such day");
        (await owner.PostAsync($"{Sheet(sessionId, dayId)}/close", content: null)).StatusCode
            .Should().Be(HttpStatusCode.NotFound, "nobody opened the sheet yet");
    }

    /// <summary>
    /// The empty identifier is refused before it reaches a use case, naming the parameter.
    /// </summary>
    [Fact]
    public async Task TheEmptyIdentifier_IsRefused_NamingTheParameter()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await trainer.GetAsync(Sheet(Guid.Empty, Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateObject()
            .Select(error => error.Name)
            .Should().Contain(name => string.Equals(name, "trainingSessionId", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A day that has begun is taken by its trainer: the sheet lists the participant who holds a seat
    /// that day, by name, with no mark; a mark replaces the one before; closing the sheet once the
    /// day has ended attests it, and the outcome never changes after that.
    /// </summary>
    [Fact]
    public async Task ADayItsTrainerTakes_IsMarkedThenClosed_AndKeepsItsOutcome()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, _) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);

        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsync(sheet, content: null)).StatusCode
            .Should().Be(HttpStatusCode.NoContent, "opening a sheet that exists changes nothing");
        var opened = await trainer.GetFromJsonAsync<JsonElement>(sheet);
        var entry = opened.GetProperty("entries").EnumerateArray().Should().ContainSingle().Subject;
        entry.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
        entry.GetProperty("firstname").GetString().Should().Be("Test");
        entry.GetProperty("seat").GetString().Should().Be("Remote");
        entry.GetProperty("mark").GetString().Should().Be("NotRecorded");

        foreach (var mark in new[] { "Absent", "Late" })
        {
            (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark })).StatusCode
                .Should().Be(HttpStatusCode.NoContent);
        }

        await ShouldBeRefusedWithAsync(
            await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "NotRecorded" }),
            HttpStatusCode.BadRequest, "AttendanceSheet.UnknownMark");
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var closed = await trainer.GetFromJsonAsync<JsonElement>(sheet);
        closed.GetProperty("entries")[0].GetProperty("mark").GetString().Should().Be("Late");
        closed.GetProperty("outcome").GetProperty("kind").GetString().Should().Be("Given");
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsync($"{sheet}/close", content: null), HttpStatusCode.Conflict, "AttendanceSheet.AlreadyHasOutcome");
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsJsonAsync($"{sheet}/not-given", new { cause = "Other" }),
            HttpStatusCode.Conflict, "AttendanceSheet.AlreadyHasOutcome");
    }

    /// <summary>
    /// A trainer who did not give the day says so, once it has ended, with a cause and a note they
    /// alone read back; before the end, the day can be neither closed nor declared.
    /// </summary>
    [Fact]
    public async Task AnOccurrenceNotGiven_KeepsItsCauseAndItsNote_AndIsNotClosedBeforeItEnds()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, _, _) = await ADayWithAParticipantAsync();
        var sheet = Sheet(sessionId, dayId);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));

        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsync($"{sheet}/close", content: null), HttpStatusCode.BadRequest, "AttendanceSheet.NotOver");
        Factory.Clock.Advance(TimeSpan.FromMinutes(10));
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsJsonAsync($"{sheet}/not-given", new { cause = "BelowMinimum" }),
            HttpStatusCode.BadRequest, "AttendanceSheet.UnknownCause");

        (await trainer.PostAsJsonAsync($"{sheet}/not-given", new { cause = "VenueUnavailable", note = "The room was flooded." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var outcome = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("outcome");
        outcome.GetProperty("kind").GetString().Should().Be("NotGiven");
        outcome.GetProperty("cause").GetString().Should().Be("VenueUnavailable");
        outcome.GetProperty("note").GetString().Should().Be("The room was flooded.");
    }

    /// <summary>
    /// A day moved for an unforeseen reason while it was under way takes its sheet along: the sheet
    /// reads the new schedule, keeps its marks, and is not closed before the new end (ADR 0150).
    /// </summary>
    [Fact]
    public async Task ADayMovedWhileUnderWay_TakesItsSheetAlong()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        var sheet = Sheet(sessionId, dayId);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(12));
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Present" })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        var opened = await trainer.GetFromJsonAsync<JsonElement>(sheet);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime);
        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/occurrences/{dayId}/reschedule",
                new { day = Iso(today), startsAt = "10:10:00", endsAt = "10:20:00", reason = "Unforeseen" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        Factory.Clock.Advance(TimeSpan.FromMinutes(13));

        var moved = await trainer.GetFromJsonAsync<JsonElement>(sheet);
        moved.GetProperty("startsAt").GetDateTimeOffset().Should()
            .Be(opened.GetProperty("startsAt").GetDateTimeOffset().AddHours(2));
        moved.GetProperty("entries")[0].GetProperty("mark").GetString().Should().Be("Present");
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsync($"{sheet}/close", content: null), HttpStatusCode.BadRequest, "AttendanceSheet.NotOver");

        var enrollment = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var day = enrollment.GetProperty("session").GetProperty("occurrences")[0];
        var originalStart = opened.GetProperty("startsAt").GetDateTimeOffset();
        day.GetProperty("interruptedStart").GetDateTimeOffset().Should().Be(originalStart);
        day.GetProperty("seatChangesUntil").GetDateTimeOffset().Should().Be(originalStart.AddHours(-48));
        await ShouldBeRefusedWithAsync(
            await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null),
            HttpStatusCode.BadRequest, "Enrollment.SessionStarted");
    }

    /// <summary>Missing evidence becomes a partial refund on both reads after the trainer closes the first day.</summary>
    [Fact]
    public async Task PartialRefund_FollowsTheRecordedOutcomeOnBothMemberReads()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var pending = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        pending.GetProperty("refundPending").GetBoolean().Should().BeTrue();
        (pending.TryGetProperty("partialRefundDue", out var amount) && amount.ValueKind != JsonValueKind.Null)
            .Should().BeFalse();

        (await trainer.PostAsync($"{Sheet(sessionId, dayId)}/close", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var detail = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        foreach (var item in new[] { detail, listed })
        {
            item.GetProperty("partialRefundDue").GetDecimal().Should().Be(272.25m);
            item.GetProperty("refundPending").GetBoolean().Should().BeFalse();
            (item.TryGetProperty("fullRefundDue", out var full) && full.ValueKind != JsonValueKind.Null)
                .Should().BeFalse();
            item.GetRawText().Should().NotContain("outcome").And.NotContain("attendanceMark");
        }
    }

    /// <summary>
    /// FIN-02. A free session canceled during a class, whose minutes taught nobody declared yet, says on
    /// both reads that nothing is owed instead of keeping its participant waiting for an amount.
    /// </summary>
    [Fact]
    public async Task AFreeSessionCutShort_IsNeverPendingOnBothMemberReads()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync(amountExcludingVat: 0m);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));
        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("refundPending").GetBoolean().Should().BeFalse();
            item.GetProperty("fullRefundDue").GetDecimal().Should().Be(0m);
        }
    }

    /// <summary>
    /// Canceling a session during a day settles it as interrupted, even if nobody took attendance.
    /// </summary>
    [Fact]
    public async Task ADayCanceledWhileUnderWay_RecordsTheInterruptionWithoutAnEarlierSheet()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, _) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));

        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var sheet = Sheet(sessionId, dayId);
        var interrupted = await trainer.GetFromJsonAsync<JsonElement>(sheet);
        interrupted.GetProperty("outcome").GetProperty("kind").GetString().Should().Be("Interrupted");
        interrupted.GetProperty("entries")[0].GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        Factory.Clock.Advance(TimeSpan.FromMinutes(10));
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsync($"{sheet}/close", content: null), HttpStatusCode.Conflict, "AttendanceSheet.AlreadyHasOutcome");
    }

    /// <summary>
    /// Once its only day is attested, the worker completes the session, and a completed session
    /// refuses every change, as a canceled one does, the trainer's and its participant's alike, each
    /// told that it is completed (ADR 0145).
    /// </summary>
    [Fact]
    public async Task ASessionWhoseEveryDayIsAttested_IsCompleted_AndRefusesAnyChange()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var url = $"/TrainingSession/{sessionId}";
        await ShouldBecomeCompletedAsync(trainer, sessionId);
        var detail = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var history = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        foreach (var enrollment in new[] { detail, history })
        {
            enrollment.GetProperty("isActive").GetBoolean().Should().BeFalse();
            enrollment.GetProperty("status").GetString().Should().Be("Confirmed");
            var session = enrollment.GetProperty("session");
            session.GetProperty("status").GetString().Should().Be("Completed");
            (session.TryGetProperty("access", out var access) && access.ValueKind != JsonValueKind.Null).Should().BeFalse();
        }

        await ShouldBeRefusedWithAsync(
            await trainer.PutWithIfMatchAsync($"{url}/price", new { amountExcludingVat = 500m, vatRate = 21 }, await trainer.GetETagAsync(url)),
            HttpStatusCode.BadRequest, "TrainingSession.Completed");
        await ShouldBeRefusedWithAsync(
            await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null),
            HttpStatusCode.BadRequest, "TrainingSession.Completed");
        await ShouldBeRefusedWithAsync(
            await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{dayId}/seat", new { seat = "Onsite" }),
            HttpStatusCode.BadRequest, "TrainingSession.Completed");
    }

    /// <summary>
    /// AC-ENR-78, AC-ENR-91, AC-ENR-92, AC-ENR-94 and AC-ENR-95. The participant of a completed session answers its survey,
    /// then reads, changes and deletes their answer, which nobody else finds. Its trainer and the administration read the
    /// averages from the first answer, and nothing says whose it is. Erasing the account deletes the answer.
    /// </summary>
    [Fact]
    public async Task TheAnswerToASurvey_IsItsAuthorsAlone_AndMovesTheAveragesAtOnce()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        var answer = $"/Enrollment/{enrollmentId}/feedback";
        var results = $"/Feedback/{sessionId}";
        const string comment = "Attentive, answers every question.";
        var reviews = new { trainer = new { stars = 5, comment }, training = new { stars = 3 } };
        (await member.PutAsJsonAsync(answer, reviews)).StatusCode.Should().Be(HttpStatusCode.NotFound, "the session is not completed");
        (await trainer.GetAsync(results)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBecomeCompletedAsync(trainer, sessionId);

        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(answer, reviews), HttpStatusCode.BadRequest, "FeedbackSurvey.NotInvited");
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Late" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldHaveAnsweredAsync(false);

        await ShouldBeRefusedWithAsync(
            await member.PutAsJsonAsync(answer, new { trainer = new { stars = 0 }, training = new { stars = 3 } }),
            HttpStatusCode.BadRequest, "FeedbackAnswer.InvalidRating");
        await ShouldBeRefusedWithAsync(
            await member.PutAsJsonAsync(answer, new { trainer = new { stars = 5, comment = new string('a', 1001) }, training = new { stars = 3 } }),
            HttpStatusCode.BadRequest, "FeedbackAnswer.CommentTooLong");
        foreach (var malformed in new object[]
        {
            new { trainer = new { stars = 5 } },
            new { trainer = new { comment }, training = new { stars = 3 } },
            new { trainer = new { stars = 3.5 }, training = new { stars = 3 } }
        })
        {
            (await member.PutAsJsonAsync(answer, malformed)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "both subjects take whole stars");
        }

        (await member.GetAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NotFound, "nothing refused was kept");
        (await member.DeleteAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var intruder = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await intruder.GetAsync(results)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.GetAsync(results)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.GetAsync("/Administration/feedback")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var participant = await member.GetFromJsonAsync<JsonElement>("/Auth/me");
        string[] whoAnswered = [participant.GetProperty("id").GetString()!, participant.GetProperty("lastname").GetString()!, enrollmentId.ToString()];
        await ShouldReadAveragesAsync(null, null);

        (await member.PutAsJsonAsync(answer, reviews)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldReadBackAsync(5, comment, canChange: true);
        await ShouldHaveAnsweredAsync(true);
        await ShouldReadAveragesAsync(5m, 3m);
        (await trainer.GetStringAsync($"/TrainingSession/{sessionId}/enrollments"))
            .Should().NotContainAny("feedback", "answered").And.Contain(enrollmentId.ToString(), "the roster lists them without saying more");
        foreach (var other in new[] { trainer, intruder })
        {
            (await other.PutAsJsonAsync(answer, reviews)).StatusCode.Should().Be(HttpStatusCode.NotFound, "the enrollment is somebody else's");
            (await other.GetAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await other.DeleteAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await member.PutAsJsonAsync(answer, new { trainer = new { stars = 4 }, training = new { stars = 3 } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldReadBackAsync(4, null, canChange: true);
        await ShouldReadAveragesAsync(4m, 3m);

        (await member.DeleteAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.GetAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ShouldReadAveragesAsync(null, null);
        (await member.PutAsJsonAsync(answer, reviews)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Read before the clock moves on: the outbox sweeps what it delivered over thirty seconds ago by that clock.
        var facts = await FactsAsync();
        facts.Should().Contain(fact => fact.Contains(sessionId.ToString(), StringComparison.OrdinalIgnoreCase), "the completion left as a fact");
        facts.Should().NotContain(fact => fact.Contains("feedback", StringComparison.OrdinalIgnoreCase)
            || fact.Contains("survey", StringComparison.OrdinalIgnoreCase)
            || fact.Contains(comment, StringComparison.Ordinal), "no fact says that somebody answered");

        Factory.Clock.Advance(TimeSpan.FromDays(14));
        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(answer, reviews), HttpStatusCode.BadRequest, "FeedbackSurvey.Closed");
        await ShouldReadBackAsync(5, comment, canChange: false);
        await ShouldReadAveragesAsync(5m, 3m);

        (await member.PostAsJsonAsync("/Auth/erase-account", new { password = AuthHelper.MemberPassword }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        for (var attempt = 0; attempt < 40 && await TrainersAverageAsync() is not null; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        await ShouldReadAveragesAsync(null, null);

        async Task ShouldHaveAnsweredAsync(bool answered)
        {
            foreach (var enrollment in await BothReadsOfAsync(member, enrollmentId))
            {
                enrollment.GetProperty("feedback").GetProperty("answered").GetBoolean().Should().Be(answered);
            }
        }

        async Task ShouldReadBackAsync(int stars, string? written, bool canChange)
        {
            var own = await member.GetFromJsonAsync<JsonElement>(answer);
            own.GetProperty("trainer").GetProperty("stars").GetInt32().Should().Be(stars);
            own.GetProperty("trainer").GetProperty("comment").GetString().Should().Be(written);
            own.GetProperty("training").GetProperty("stars").GetInt32().Should().Be(3);
            own.GetProperty("canChange").GetBoolean().Should().Be(canChange);
        }

        async Task ShouldReadAveragesAsync(decimal? ofTheTrainer, decimal? ofTheTraining)
        {
            using var response = await trainer.GetAsync(results);
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            var own = await response.Content.ReadFromJsonAsync<JsonElement>();
            var administration = await admin.GetFromJsonAsync<JsonElement>("/Administration/feedback");
            var listed = administration.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
            listed.GetProperty("trainingSessionId").GetGuid().Should().Be(sessionId);
            listed.GetProperty("trainingTitle").GetString().Should().Be("A training held this morning");
            foreach (var read in new[] { own, listed.GetProperty("feedback") })
            {
                AverageOf(read, "trainer").Should().Be(ofTheTrainer);
                AverageOf(read, "training").Should().Be(ofTheTraining);
                read.EnumerateObject().Select(field => field.Name).Except(["trainer", "training"]).Should().Equal("closesAt");
            }

            foreach (var hint in whoAnswered)
            {
                own.GetRawText().Should().NotContainEquivalentOf(hint);
                administration.GetRawText().Should().NotContainEquivalentOf(hint);
            }
        }

        async Task<decimal?> TrainersAverageAsync() => AverageOf(await trainer.GetFromJsonAsync<JsonElement>(results), "trainer");
    }

    /// <summary>
    /// AC-ENR-110, AC-ENR-111, AC-ENR-112, AC-ENR-114 and AC-ENR-119. Anybody reads the only answer about a training and its
    /// trainer as soon as it is written, and nothing says who wrote it, when, about which session or how many answered. The
    /// reviews go with the public page and come back with it.
    /// </summary>
    [Fact]
    public async Task TheReviews_AreReadByAnybody_AsLongAsThePageIsPublic()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("trainingId").GetGuid();
        var trainerId = (await trainer.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Present" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBecomeCompletedAsync(trainer, sessionId);
        var visitor = Factory.CreateClient();
        var ofTheTraining = $"/Review/trainings/{trainingId}";
        var ofTheTrainer = $"/Review/trainers/{trainerId}";
        await ShouldReadAsync(ofTheTraining, null, []);
        await ShouldReadAsync(ofTheTrainer, null, []);

        var answer = $"/Enrollment/{enrollmentId}/feedback";
        (await member.PutAsJsonAsync(answer, new
        {
            trainer = new { stars = 5, comment = "Attentive, answers every question." },
            training = new { stars = 3, comment = "Too short." }
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldReadAsync(ofTheTraining, 3m, ["Too short."]);
        await ShouldReadAsync(ofTheTrainer, 5m, ["Attentive, answers every question."]);

        (await member.PutAsJsonAsync(answer, new { trainer = new { stars = 4 }, training = new { stars = 2, comment = "Much too short." } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldReadAsync(ofTheTraining, 2m, ["Much too short."]);
        await ShouldReadAsync(ofTheTrainer, 4m, []);

        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        await AdministerAsync($"trainings/{trainingId}/withhold");
        await ShouldNotBeFoundAsync(ofTheTraining);
        await ShouldNotBeFoundAsync(ofTheTrainer, "nothing else of theirs is on offer");
        await AdministerAsync($"trainings/{trainingId}/release");
        (await trainer.PostAsync($"/Training/{trainingId}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldReadAsync(ofTheTraining, 2m, ["Much too short."]);
        // The trainer's page has to be back first. An update of the index still on its way would bring it back after the suspension.
        await ShouldReadAsync(ofTheTrainer, 4m, []);

        await AdministerAsync($"trainers/{trainerId}/suspend");
        await ShouldNotBeFoundAsync(ofTheTraining);
        await ShouldNotBeFoundAsync(ofTheTrainer);
        await AdministerAsync($"trainers/{trainerId}/reinstate");
        await ShouldReadAsync(ofTheTrainer, 4m, []);
        await ShouldNotBeFoundAsync($"/Review/trainings/{Guid.NewGuid()}");
        await ShouldNotBeFoundAsync($"/Review/trainers/{Guid.NewGuid()}");
        (await visitor.GetAsync($"{ofTheTraining}?pageSize=0")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await visitor.GetAsync($"/Review/trainers/{Guid.Empty}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        async Task ShouldReadAsync(string address, decimal? average, string[] comments)
        {
            await ShouldAnswerAsync(address, HttpStatusCode.OK);
            var read = await visitor.GetFromJsonAsync<JsonElement>($"{address}?page=1&pageSize=5");
            read.EnumerateObject().Select(field => field.Name).Except(["rating"]).Should().Equal("comments");
            if (average is null)
            {
                (read.TryGetProperty("rating", out var none) && none.ValueKind != JsonValueKind.Null).Should().BeFalse();
            }
            else
            {
                read.GetProperty("rating").EnumerateObject().Select(field => field.Name).Should().BeEquivalentTo("average", "range");
                read.GetProperty("rating").GetProperty("average").GetDecimal().Should().Be(average);
                read.GetProperty("rating").GetProperty("range").GetString().Should().Be("FewerThanFive");
            }

            var page = read.GetProperty("comments");
            page.GetProperty("totalCount").GetInt32().Should().Be(comments.Length);
            var items = page.GetProperty("items").EnumerateArray().ToList();
            items.Select(comment => comment.GetProperty("text").GetString()).Should().Equal(comments);
            items.Should().OnlyContain(comment => comment.EnumerateObject().Count() == 2, "a comment comes with its own identifier alone");
            items.Should().OnlyContain(comment => comment.GetProperty("commentId").GetGuid() != Guid.Empty);
        }

        Task ShouldNotBeFoundAsync(string address, string because = "") => ShouldAnswerAsync(address, HttpStatusCode.NotFound, because);

        // A trainer's public page follows the catalog's index, which learns of a sanction after the commit (ADR 0070).
        async Task ShouldAnswerAsync(string address, HttpStatusCode expected, string because = "")
        {
            for (var attempt = 0; attempt < 40 && (await visitor.GetAsync(address)).StatusCode != expected; attempt++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }

            (await visitor.GetAsync(address)).StatusCode.Should().Be(expected, because);
        }

        async Task AdministerAsync(string action)
            => (await admin.PostAsJsonAsync($"/Administration/{action}", new { reason = "Under review" }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private static decimal? AverageOf(JsonElement feedback, string subject)
        => feedback.TryGetProperty(subject, out var average) && average.ValueKind != JsonValueKind.Null ? average.GetDecimal() : null;

    // Every fact either context staged, delivered or not. Scheduling's own are read as rows, because this kit is the
    // Catalog's and names no type of Scheduling.
    private async Task<List<string>> FactsAsync()
    {
        using var scope = Factory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<TrainingContext>().Database
            .SqlQuery<string>($"""
                SELECT CONCAT([Name], N' ', [Payload]) AS [Value] FROM [scheduling].[OutboxMessage]
                UNION ALL
                SELECT CONCAT([Name], N' ', [Payload]) FROM [OutboxMessage]
                """)
            .ToListAsync();
    }

    /// <summary>
    /// AC-ENR-97 to AC-ENR-99 and AC-ENR-101 to AC-ENR-104. A visitor reports a comment, an administrator removes it with
    /// the whole answer, and its author is warned by email and answers no more. The administrator who gives a reason reads
    /// the author's identifier, which no other response carries, and nothing is left to find once the account is erased.
    /// </summary>
    [Fact]
    public async Task AReportedComment_IsDecidedOnce_AndItsAuthorIsFoundByARecordedSearchAlone()
    {
        const string insult = "What an idiot.";
        const string reports = "/Administration/comment-reports";
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        (await trainer.PutAsync(Sheet(sessionId, dayId), content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{Sheet(sessionId, dayId)}/marks/{enrollmentId}", new { mark = "Present" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{Sheet(sessionId, dayId)}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBecomeCompletedAsync(trainer, sessionId);
        var answer = $"/Enrollment/{enrollmentId}/feedback";
        var starsAlone = new { trainer = new { stars = 1 }, training = new { stars = 3 } };
        (await member.PutAsJsonAsync(answer, new { trainer = new { stars = 1, comment = insult }, training = new { stars = 3, comment = "Too short." } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var visitor = Factory.CreateClient();
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("trainingId").GetGuid();
        var trainerId = (await trainer.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        string[] publicPages = [$"/Review/trainers/{trainerId}", $"/Review/trainings/{trainingId}"];
        var published = await ThePublicPagesShouldShowAsync([insult, "Too short."], rated: true);
        var (onTheTrainer, onTheTraining) = (published[0], published[1]);
        onTheTrainer.Should().NotBe(onTheTraining, "an identifier in common would tie both comments to one answer");
        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var me = await member.GetFromJsonAsync<JsonElement>("/Auth/me");
        var author = me.GetProperty("id").GetString()!;
        string[] whoWroteIt = [author, me.GetProperty("lastname").GetString()!, enrollmentId.ToString()];

        await ShouldBeRefusedWithAsync(await ReportAsync(onTheTrainer, "LowRating"), HttpStatusCode.BadRequest, "FeedbackAnswer.UnknownGround");
        (await visitor.PostAsJsonAsync($"/CommentReport/{onTheTrainer}", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReportAsync(Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReportAsync(onTheTrainer)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReportAsync(onTheTrainer)).StatusCode.Should().Be(HttpStatusCode.NoContent, "a second report changes nothing");
        (await visitor.GetAsync(reports)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await trainer.GetAsync(reports)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.GetAsync($"{reports}?status=Lost")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var waiting = await OnlyReportAsync("Pending");
        waiting.GetProperty("comment").GetString().Should().Be(insult);
        waiting.GetProperty("otherComment").GetString().Should().Be("Too short.");
        waiting.GetProperty("subject").GetString().Should().Be("Trainer");
        waiting.GetProperty("trainingTitle").GetString().Should().Be("A training held this morning");
        (await member.GetFromJsonAsync<JsonElement>(answer)).GetProperty("trainer").GetProperty("comment").GetString().Should().Be(insult);
        await ThePublicPagesShouldShowAsync([insult, "Too short."], rated: true);

        var report = $"{reports}/{waiting.GetProperty("id").GetGuid()}";
        var version = await admin.GetETagAsync(report);
        (await admin.PostAsJsonAsync($"{report}/decision", new { decision = "Removed" })).StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        await ShouldBeRefusedWithAsync(await SearchAsync("Complaint 12."), HttpStatusCode.Conflict, "AuthorSearch.CommentNotRemoved");
        (await ReportAsync(onTheTraining)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.PostWithIfMatchAsync($"{report}/decision", new { decision = "Removed" }, version))
            .StatusCode.Should().Be(HttpStatusCode.PreconditionFailed, "the answer changed since it was read");
        version = await admin.GetETagAsync(report);
        await ShouldBeRefusedWithAsync(await admin.PostWithIfMatchAsync($"{report}/decision", new { decision = "Pending" }, version),
            HttpStatusCode.BadRequest, "FeedbackAnswer.UnknownDecision");
        var decided = await admin.PostWithIfMatchAsync($"{report}/decision", new { decision = "Removed" }, version);
        decided.StatusCode.Should().Be(HttpStatusCode.OK);
        (await decided.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Removed");
        await ShouldBeRefusedWithAsync(
            await admin.PostWithIfMatchAsync($"{report}/decision", new { decision = "Kept" }, decided.Headers.ETag!.ToString()),
            HttpStatusCode.Conflict, "FeedbackAnswer.ReportAlreadyDecided");

        ShouldNotFind(await member.GetAsync(answer), await member.DeleteAsync(answer), await ReportAsync(onTheTrainer));
        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(answer, starsAlone), HttpStatusCode.BadRequest, "FeedbackAnswer.Removed");
        foreach (var enrollment in await BothReadsOfAsync(member, enrollmentId))
        {
            var invitation = enrollment.GetProperty("feedback");
            invitation.GetProperty("removed").GetBoolean().Should().BeTrue();
            invitation.GetProperty("canComment").GetBoolean().Should().BeTrue("one warning is not three");
            invitation.GetProperty("suspendedUntil").ValueKind.Should().Be(JsonValueKind.Null);
        }

        var right = await member.GetFromJsonAsync<JsonElement>("/FeedbackRight");
        right.GetProperty("canAnswer").GetBoolean().Should().BeTrue();
        var warning = right.GetProperty("activeWarnings").EnumerateArray().Should().ContainSingle().Which;
        warning.EnumerateObject().Select(field => field.Name).Should()
            .BeEquivalentTo(["decidedAt", "endsAt", "ground"], "neither the comment, nor the session, nor who decided");
        warning.GetProperty("ground").GetString().Should().Be("Insulting");
        (warning.GetProperty("endsAt").GetDateTimeOffset() - warning.GetProperty("decidedAt").GetDateTimeOffset())
            .Should().Be(TimeSpan.FromDays(90));

        AverageOf(await trainer.GetFromJsonAsync<JsonElement>($"/Feedback/{sessionId}"), "trainer").Should().BeNull("its stars left with it");
        await ThePublicPagesShouldShowAsync([], rated: false);
        (await Mailbox.WaitForEmailAsync(Factory, me.GetProperty("email").GetString()!, "Your comment was removed"))
            .Should().Contain("Your active warnings: 1 of 3.").And.NotContain(insult);

        (await SearchAsync(" ")).StatusCode.Should().Be(HttpStatusCode.BadRequest, "a search needs a reason");
        var searched = await SearchAsync("Complaint 12.");
        searched.StatusCode.Should().Be(HttpStatusCode.Created);
        var found = searched.Headers.Location!;
        found.AbsolutePath.Should().Be($"{report}/author-searches/{await searched.Content.ReadFromJsonAsync<Guid>()}");
        (await admin.GetFromJsonAsync<JsonElement>(found)).GetProperty("memberId").GetGuid().Should().Be(Guid.Parse(author));
        (await trainer.GetAsync(found)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await OnlyReportAsync("Removed")).GetProperty("searches").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("reason").GetString().Should().Be("Complaint 12.");
        foreach (var url in new[] { reports, report, "/Administration/feedback" })
        {
            var text = await admin.GetStringAsync(url);
            whoWroteIt.Should().NotContain(hint => text.Contains(hint, StringComparison.OrdinalIgnoreCase), url);
        }

        (await FactsAsync()).Should().NotContain(fact => fact.Contains(insult, StringComparison.Ordinal), "no fact quotes a comment");

        (await member.PostAsJsonAsync("/Auth/erase-account", new { password = AuthHelper.MemberPassword }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        for (var attempt = 0; attempt < 40 && (await admin.GetAsync(report)).IsSuccessStatusCode; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        ShouldNotFind(await admin.GetAsync(report), await admin.GetAsync(found), await SearchAsync("Complaint 13."));

        // A trainer's page follows the catalog's index, which learns of a training on offer after the commit (ADR 0070).
        async Task<List<Guid>> ThePublicPagesShouldShowAsync(string[] comments, bool rated)
        {
            var shown = new List<JsonElement>();
            foreach (var page in publicPages)
            {
                for (var attempt = 0; attempt < 40 && !(await visitor.GetAsync(page)).IsSuccessStatusCode; attempt++)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(250));
                }

                var read = await visitor.GetFromJsonAsync<JsonElement>(page);
                (read.TryGetProperty("rating", out var rating) && rating.ValueKind != JsonValueKind.Null).Should().Be(rated, page);
                shown.AddRange(read.GetProperty("comments").GetProperty("items").EnumerateArray());
            }

            shown.Select(comment => comment.GetProperty("text").GetString()).Should().Equal(comments);
            return [.. shown.Select(comment => comment.GetProperty("commentId").GetGuid())];
        }

        static void ShouldNotFind(params HttpResponseMessage[] responses)
            => responses.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.NotFound);

        Task<HttpResponseMessage> ReportAsync(Guid commentId, string ground = "Insulting")
            => visitor.PostAsJsonAsync($"/CommentReport/{commentId}", new { ground });

        Task<HttpResponseMessage> SearchAsync(string reason) => admin.PostAsJsonAsync($"{report}/author-searches", new { reason });

        async Task<JsonElement> OnlyReportAsync(string status)
            => (await admin.GetFromJsonAsync<JsonElement>($"{reports}?status={status}"))
                .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
    }

    /// <summary>
    /// AC-ENR-122 and AC-ENR-123. While their right to answer is suspended, a member reads until when. Their answer stays as
    /// it is, even without a word, until they delete it. At the end they answer again, and nobody had to give the right back.
    /// </summary>
    [Fact]
    public async Task ASuspendedMember_ReadsUntilWhen_AndAnswersAgainAtTheEnd()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        (await trainer.PutAsync(Sheet(sessionId, dayId), content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{Sheet(sessionId, dayId)}/marks/{enrollmentId}", new { mark = "Present" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{Sheet(sessionId, dayId)}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBecomeCompletedAsync(trainer, sessionId);
        var answer = $"/Enrollment/{enrollmentId}/feedback";
        var starsAlone = new { trainer = new { stars = 5 }, training = new { stars = 4 } };
        (await member.PutAsJsonAsync(answer, new { trainer = new { stars = 2, comment = "Too fast." }, training = new { stars = 3 } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldReadTheirRightAsync(null);

        var end = Factory.Clock.GetUtcNow().AddMinutes(20);
        await SuspendAsync(Guid.Parse((await member.GetFromJsonAsync<JsonElement>("/Auth/me")).GetProperty("id").GetString()!), end);

        await ShouldReadTheirRightAsync(end);
        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(answer, starsAlone), HttpStatusCode.BadRequest, "FeedbackAnswer.Suspended");
        var unchanged = (await member.GetFromJsonAsync<JsonElement>(answer)).GetProperty("trainer");
        unchanged.GetProperty("stars").GetInt32().Should().Be(2);
        unchanged.GetProperty("comment").GetString().Should().Be("Too fast.");
        (await member.DeleteAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(answer, starsAlone), HttpStatusCode.BadRequest, "FeedbackAnswer.Suspended");
        (await member.GetAsync(answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await trainer.GetFromJsonAsync<JsonElement>("/FeedbackRight")).GetProperty("canAnswer").GetBoolean()
            .Should().BeTrue("everybody reads their own situation alone");
        (await Factory.CreateClient().GetAsync("/FeedbackRight")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        Factory.Clock.Advance(TimeSpan.FromMinutes(20));
        await ShouldReadTheirRightAsync(null);
        (await member.PutAsJsonAsync(answer, starsAlone)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        async Task ShouldReadTheirRightAsync(DateTimeOffset? suspendedUntil)
        {
            var response = await member.GetAsync("/FeedbackRight");
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            var right = await response.Content.ReadFromJsonAsync<JsonElement>();
            right.EnumerateObject().Select(field => field.Name).Should().BeEquivalentTo("canAnswer", "suspendedUntil", "activeWarnings");
            right.GetProperty("canAnswer").GetBoolean().Should().Be(suspendedUntil is null);
            EndOf(right).Should().Be(suspendedUntil);
            right.GetProperty("activeWarnings").GetArrayLength().Should().Be(suspendedUntil is null ? 0 : 3);
            foreach (var enrollment in await BothReadsOfAsync(member, enrollmentId))
            {
                enrollment.GetProperty("feedback").GetProperty("canComment").GetBoolean().Should().Be(suspendedUntil is null);
                EndOf(enrollment.GetProperty("feedback")).Should().Be(suspendedUntil);
            }
        }

        static DateTimeOffset? EndOf(JsonElement read)
            => read.GetProperty("suspendedUntil") is { ValueKind: not JsonValueKind.Null } end ? end.GetDateTimeOffset() : null;

        // Three warnings of ninety days ago take three sessions and three decisions. The row they leave is written instead.
        async Task SuspendAsync(Guid memberId, DateTimeOffset until)
        {
            using var scope = Factory.CreateScope();
            var warnings = JsonSerializer.Serialize(
                Enumerable.Repeat(new { DecidedAt = until.AddDays(-90), Ground = "Insulting" }, 3));
            await scope.ServiceProvider.GetRequiredService<TrainingContext>().Database.ExecuteSqlAsync($"""
                INSERT INTO [scheduling].[FeedbackRight] ([MemberId], [Warnings], [SuspendedUntil])
                VALUES ({memberId}, {warnings}, {until})
                """);
        }
    }

    /// <summary>Another trainer can read an assessment without gaining access to the sheet or its private notes.</summary>
    [Fact]
    public async Task AnotherTrainerReadsOnlyTheParticipantsCurrentEvaluation()
    {
        using var trip = TravelToAMorningInBrussels();
        var (owner, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(owner, sessionId, TimeSpan.FromMinutes(15));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var author = await owner.GetFromJsonAsync<JsonElement>("/Auth/me");
        var sheet = Sheet(sessionId, dayId);
        (await owner.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var seat = (await owner.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0];
        var lastname = Uri.EscapeDataString(seat.GetProperty("lastname").GetString()!);
        const string root = "/ParticipantHistory/participants";
        var search = $"{root}?firstname=Test&lastname={lastname}";
        (await trainer.GetAsync($"{root}?firstname=Test")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await trainer.GetAsync($"{root}/{Guid.Empty}/history")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await trainer.GetAsync($"{search}&page=0")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var searchResponse = await trainer.GetAsync(search);
        searchResponse.Headers.CacheControl!.NoStore.Should().BeTrue();
        var matches = await searchResponse.Content.ReadFromJsonAsync<JsonElement>();
        var match = matches.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        match.EnumerateObject().Select(field => field.Name).Should().BeEquivalentTo("participantId", "firstname", "lastname");
        var participantId = match.GetProperty("participantId").GetGuid();
        var history = $"{root}/{participantId}/history";
        (await trainer.GetAsync($"{history}?pageSize=101")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await trainer.GetFromJsonAsync<JsonElement>(history)).GetProperty("totalCount").GetInt32().Should().Be(0);

        (await owner.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Present" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await owner.PutAsJsonAsync($"{sheet}/observations/{enrollmentId}", new { text = "Private information" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var evaluation = $"{sheet}/evaluations/{enrollmentId}";
        (await owner.PutAsJsonAsync(evaluation, new { score = 7 })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await owner.PutAsJsonAsync(evaluation, new { score = 0, comment = "Review", motives = new[] { "NotActive" } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The author is the account holder, even after they change their public trainer profile.
        var profile = new { firstname = "Public", lastname = "Profile", contactEmail = "profile@example.org" };
        (await owner.PutWithIfMatchAsync("/Trainer/me", profile, await owner.GetETagAsync("/Trainer/me")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        using var response = await trainer.GetAsync(history);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        var entry = page.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("trainerFirstname").GetString().Should().Be(author.GetProperty("firstname").GetString());
        entry.GetProperty("trainerLastname").GetString().Should().Be(author.GetProperty("lastname").GetString());
        entry.GetProperty("participantLastname").GetString().Should().Be(seat.GetProperty("lastname").GetString());
        entry.GetProperty("motives")[0].GetString().Should().Be("NotActive");
        entry.GetProperty("trainingTitle").GetString().Should().Be("A training held this morning");
        entry.GetProperty("score").GetInt32().Should().Be(0);
        entry.GetProperty("comment").GetString().Should().Be("Review");
        entry.GetProperty("isProvisional").GetBoolean().Should().BeTrue();
        entry.TryGetProperty("mark", out _).Should().BeFalse();
        entry.TryGetProperty("observations", out _).Should().BeFalse();
        entry.TryGetProperty("corrections", out _).Should().BeFalse();

        entry.GetRawText().Should().NotContain("Private information");
        (await trainer.GetAsync(sheet)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.GetAsync(history)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await owner.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Absent" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>(history)).GetProperty("totalCount").GetInt32().Should().Be(0);
        (await owner.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Late" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>(history)).GetProperty("totalCount").GetInt32().Should().Be(1);

        (await member.PostAsJsonAsync("/Auth/erase-account", new { password = AuthHelper.MemberPassword }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        foreach (var address in new[] { search, history })
        {
            var erased = await trainer.GetFromJsonAsync<JsonElement>(address);
            erased.GetProperty("totalCount").GetInt32().Should().Be(0);
            erased.GetProperty("items").GetArrayLength().Should().Be(0);
        }
    }

    /// <summary>Two marks of absence on the same day are still one absence. Only the trainer sees the flag.</summary>
    [Fact]
    public async Task CorrectingOneDayDoesNotCreateRepeatedAbsences()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        foreach (var mark in new[] { "Absent", "Present", "Absent" })
        {
            (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var entry = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0];
        entry.GetProperty("offerSupport").GetBoolean().Should().BeFalse();
        (await member.GetAsync(sheet)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var planned = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
        var next = planned.GetProperty("occurrences")[1];
        Factory.Clock.Advance(next.GetProperty("endsAt").GetDateTimeOffset().AddMinutes(5) - Factory.Clock.GetUtcNow());
        var second = Sheet(sessionId, next.GetProperty("id").GetGuid());
        (await trainer.PutAsync(second, content: null)).EnsureSuccessStatusCode();
        (await trainer.PutAsJsonAsync($"{second}/marks/{enrollmentId}", new { mark = "Absent" })).EnsureSuccessStatusCode();
        (await trainer.PostAsync($"{second}/close", content: null)).EnsureSuccessStatusCode();
        (await trainer.GetFromJsonAsync<JsonElement>(second)).GetProperty("entries")[0]
            .GetProperty("offerSupport").GetBoolean().Should().BeTrue();
        (await member.GetStringAsync($"/Enrollment/{enrollmentId}")).Should().NotContain("offerSupport");
    }

    /// <summary>Both hosts keep administrative corrections separate from trainer and member access.</summary>
    [Fact]
    public async Task AdministratorCorrectsOnlyRecordedMarksWithAPrivateReason()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var sheet = Sheet(sessionId, dayId);
        var marks = $"{sheet}/marks/{enrollmentId}";
        const string root = "/Administration/attendance";
        var target = $"{root}/occurrences/{dayId}/enrollments/{enrollmentId}/corrections";
        var change = new { expectedMark = "Absent", mark = "Present", reason = "Verified the signed register" };

        (await admin.PostAsJsonAsync(target, change)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.PostAsJsonAsync(target, change)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await trainer.PutAsJsonAsync(marks, new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.GetAsync(sheet)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PostAsJsonAsync(target, change)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var entry = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0];
        var first = Uri.EscapeDataString(entry.GetProperty("firstname").GetString()!);
        var last = Uri.EscapeDataString(entry.GetProperty("lastname").GetString()!);
        var search = $"{root}/participants?firstname={first}&lastname={last}";
        (await member.GetAsync(search)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var matches = await admin.GetFromJsonAsync<JsonElement>(search);
        var person = matches.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        var participantId = person.GetProperty("participantId").GetGuid();
        var list = $"{root}/participants/{participantId}/marks";
        (await trainer.GetAsync(list)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var page = await admin.GetFromJsonAsync<JsonElement>(list);
        var row = page.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        row.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
        row.GetProperty("mark").GetString().Should().Be("Absent");
        row.GetProperty("canCorrect").GetBoolean().Should().BeTrue();
        row.TryGetProperty("observations", out _).Should().BeFalse();

        (await admin.PostAsJsonAsync(target, change)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.PostAsJsonAsync(target, change)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await trainer.PutAsJsonAsync(marks, new { mark = "Late" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var corrected = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0];
        corrected.GetProperty("mark").GetString().Should().Be("Present");
        corrected.GetProperty("isMarkLocked").GetBoolean().Should().BeTrue();
        var correction = corrected.GetProperty("corrections").EnumerateArray().Should().ContainSingle().Which;
        correction.GetProperty("authorRole").GetString().Should().Be("Administrator");
        correction.TryGetProperty("reason", out _).Should().BeFalse();
        corrected.GetRawText().Should().NotContain(change.reason);
        (await admin.GetStringAsync(list)).Should().NotContain(change.reason);
    }

    /// <summary>
    /// An exclusion keeps the participant's name on the sheet and their grade in the evaluations,
    /// on both hosts (ENR-44, EVA-03).
    /// </summary>
    [Fact]
    public async Task AnExclusionKeepsTheParticipantOnTheSheetAndInTheEvaluations()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, _) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));
        var sheet = Sheet(sessionId, dayId);
        var register = $"/Attendance/{sessionId}/evaluations";
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Present" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/evaluations/{enrollmentId}", new { score = 10 }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var entryBefore = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0];
        var gradedBefore = (await trainer.GetFromJsonAsync<JsonElement>(register)).GetProperty("entries");

        (await trainer.PostAsJsonAsync(
            $"/TrainingSession/{sessionId}/enrollments/{enrollmentId}/exclude",
            new { motive = "Theft", explanation = "Private justification" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var entry = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0];
        entry.GetProperty("firstname").GetString().Should().NotBeNullOrEmpty()
            .And.Be(entryBefore.GetProperty("firstname").GetString());
        entry.GetProperty("mark").GetString().Should().Be("Present");
        var graded = (await trainer.GetFromJsonAsync<JsonElement>(register)).GetProperty("entries");
        gradedBefore.GetArrayLength().Should().Be(1);
        graded.GetRawText().Should().Be(gradedBefore.GetRawText());
    }

    /// <summary>A correction changes eligibility without losing grades or disclosing the trainer's private notes.</summary>
    [Fact]
    public async Task CorrectingAttendanceKeepsPrivateHistoryAndRecomputesEligibility()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        var marks = $"{sheet}/marks/{enrollmentId}";
        var observations = $"{sheet}/observations/{enrollmentId}";
        var register = $"/Attendance/{sessionId}/evaluations";
        var note = new { text = "  Missed the second meeting  " };
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync(marks, new { mark = "Present" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/evaluations/{enrollmentId}", new { score = 10 }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            (await trainer.PutAsJsonAsync(marks, new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await trainer.PutAsJsonAsync(observations, note)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var read = await trainer.GetFromJsonAsync<JsonElement>(sheet);
        read.GetProperty("canRecord").GetBoolean().Should().BeTrue();
        read.GetProperty("recordingClosesAt").GetDateTimeOffset().Should().Be(read.GetProperty("endsAt").GetDateTimeOffset().AddDays(7));
        read.GetProperty("outcome").GetProperty("kind").GetString().Should().Be("Given");
        var entry = read.GetProperty("entries")[0];
        var correction = entry.GetProperty("corrections").EnumerateArray().Should().ContainSingle().Which;
        correction.GetProperty("previousMark").GetString().Should().Be("Present");
        correction.GetProperty("newMark").GetString().Should().Be("Absent");
        correction.GetProperty("authorRole").GetString().Should().Be("Trainer");
        correction.TryGetProperty("author", out _).Should().BeFalse();
        correction.GetProperty("correctedAt").GetDateTimeOffset().Should().BeOnOrAfter(read.GetProperty("endsAt").GetDateTimeOffset());
        entry.GetProperty("observations").EnumerateArray().Should().ContainSingle().Which
            .GetProperty("text").GetString().Should().Be("Missed the second meeting");
        (await trainer.GetFromJsonAsync<JsonElement>(register)).GetProperty("entries").GetArrayLength().Should().Be(0);
        (await member.GetAsync(sheet)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.PutAsJsonAsync(observations, note)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.GetStringAsync($"/Enrollment/{enrollmentId}")).Should().NotContain("Missed the second meeting");
        var outsider = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await outsider.PutAsJsonAsync(observations, note)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await trainer.PutAsJsonAsync(marks, new { mark = "Late" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var restored = (await trainer.GetFromJsonAsync<JsonElement>(register)).GetProperty("entries")[0];
        restored.GetProperty("average").GetDecimal().Should().Be(10m);
        restored.GetProperty("gradeCount").GetInt32().Should().Be(1);
    }

    /// <summary>Only the session trainer can evaluate the attendee on this day and read the register.</summary>
    [Fact]
    public async Task TheTrainerEvaluatesAnAttendeeAndAmendsTheGrade()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));
        var sheet = Sheet(sessionId, dayId);
        var url = $"{sheet}/evaluations/{enrollmentId}";
        var register = $"/Attendance/{sessionId}/evaluations";
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await trainer.PutAsJsonAsync(url, new { score = 7 }),
            HttpStatusCode.BadRequest, "AttendanceSheet.AttendanceRequired");
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Present" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync(url, new { comment = "No grade" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await ShouldBeRefusedWithAsync(await trainer.PutAsJsonAsync(url, new { score = 5 }),
            HttpStatusCode.BadRequest, "AttendanceSheet.MissingComment");
        (await trainer.PutAsJsonAsync(url, new { score = 0, comment = "Review" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync(url, new { score = 8, comment = "Improved", motives = new[] { "ArrivesLate" } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var row = (await trainer.GetFromJsonAsync<JsonElement>(register))
            .GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        row.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
        row.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(dayId);
        row.GetProperty("score").GetInt32().Should().Be(8);
        row.GetProperty("average").GetDecimal().Should().Be(8m);
        row.GetProperty("gradeCount").GetInt32().Should().Be(1);
        row.GetProperty("isProvisional").GetBoolean().Should().BeTrue();
        row.GetProperty("isNegative").GetBoolean().Should().BeTrue();
        row.GetProperty("comment").GetString().Should().Be("Improved");
        row.GetProperty("motives")[0].GetString().Should().Be("ArrivesLate");

        (await member.GetAsync(register)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.PutAsJsonAsync(url, new { score = 10 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var outsider = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await outsider.GetAsync(register)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await outsider.PutAsJsonAsync(url, new { score = 10 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await outsider.PutAsJsonAsync(url, new { score = 5 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Immediate participant notice and later planning work without a replacement invitation.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Postponement_CanPrecedeTheOriginalStartAndAReplacementDate(bool administration)
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, occurrenceId, _, _) = await ADayWithAParticipantAsync();
        var organizer = administration ? await AuthHelper.SignInAsAdministratorAsync(Factory) : trainer;
        var route = administration ? "/Administration/replacements/postpone" : "/TrainerReplacement/postpone";
        var session = $"/TrainingSession/{sessionId}";
        var start = (await trainer.GetFromJsonAsync<JsonElement>(session))
            .GetProperty("occurrences")[0].GetProperty("startsAt").GetDateTimeOffset();
        var appointment = new { trainingSessionId = sessionId, occurrenceId, expectedStart = start };

        (await organizer.PostAsJsonAsync(route, appointment)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var held = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences")[0];
        held.GetProperty("postponed").GetBoolean().Should().BeTrue();
        held.GetProperty("startsAt").GetDateTimeOffset().Should().Be(start);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime);
        (await trainer.PostAsJsonAsync($"{session}/occurrences/{occurrenceId}/reschedule",
            new { day = Iso(today), startsAt = "10:10:00", endsAt = "10:20:00", reason = "Unforeseen" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var moved = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences")[0];
        moved.GetProperty("postponed").GetBoolean().Should().BeFalse();
        moved.GetProperty("startsAt").GetDateTimeOffset().Should().Be(start.AddHours(2));
        (await organizer.PostAsJsonAsync(route, appointment)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// CAN-07, CAN-08, CAN-09. One day is called off, by the trainer or by the administration, and the
    /// session goes on. The member reads the cause and never the note, the day leaves the schedule,
    /// and a repeated request or the last day is refused.
    /// </summary>
    /// <param name="administration">Whether the administration asks, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACanceledDay_LeavesTheOthers_AndTellsTheMemberWhy(bool administration)
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var organizer = administration ? await AuthHelper.SignInAsAdministratorAsync(Factory) : trainer;
        var route = administration ? "/Administration/replacements/cancel" : "/TrainerReplacement/cancel";
        var session = $"/TrainingSession/{sessionId}";
        var planned = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences");
        var cancellation = new
        {
            trainingSessionId = sessionId,
            occurrenceId = dayId,
            expectedStart = planned[0].GetProperty("startsAt").GetDateTimeOffset(),
            cause = "VenueUnavailable",
            note = "The roof leaks."
        };
        (await member.PostAsJsonAsync("/TrainerReplacement/cancel", cancellation)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var outsider = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await outsider.PostAsJsonAsync("/TrainerReplacement/cancel", cancellation)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await organizer.PostAsJsonAsync(route, cancellation with { cause = "BelowMinimum" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await organizer.PostAsJsonAsync(route, cancellation)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await organizer.PostAsJsonAsync(route, cancellation)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var read = await trainer.GetFromJsonAsync<JsonElement>(session);
        read.GetProperty("status").GetString().Should().Be("Published");
        var left = read.GetProperty("occurrences").EnumerateArray().Should().ContainSingle().Which;
        var canceled = read.GetProperty("canceledOccurrences").EnumerateArray().Should().ContainSingle().Which;
        canceled.GetProperty("id").GetGuid().Should().Be(dayId);
        canceled.GetProperty("note").GetString().Should().Be("The roof leaks.");
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("status").GetString().Should().Be("Confirmed");
            var told = item.GetProperty("session").GetProperty("canceledOccurrences").EnumerateArray().Should().ContainSingle().Which;
            told.GetProperty("cause").GetString().Should().Be("VenueUnavailable");
            told.TryGetProperty("note", out _).Should().BeFalse("the note is the organizers' own");
        }

        await ShouldBeRefusedWithAsync(await organizer.PostAsJsonAsync(route, cancellation with
        {
            occurrenceId = left.GetProperty("id").GetGuid(),
            expectedStart = left.GetProperty("startsAt").GetDateTimeOffset()
        }), HttpStatusCode.BadRequest, "TrainingSession.LastOccurrence");
    }

    /// <summary>
    /// SES-29, ENR-63. One day is held in another place, by the trainer or by the administration, and
    /// the other keeps the session's own. The organizers read the reason; the member holding a seat in
    /// the room reads the new address for that day alone. An outdated start is a conflict, and the same
    /// place twice is refused.
    /// </summary>
    /// <param name="administration">Whether the administration asks, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADayHeldElsewhere_GivesItsOwnAddress_AndLeavesTheOthersInPlace(bool administration)
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var organizer = administration ? await AuthHelper.SignInAsAdministratorAsync(Factory) : trainer;
        var route = administration ? "/Administration/replacements/venue" : "/TrainerReplacement/venue";
        var session = $"/TrainingSession/{sessionId}";
        var next = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences")[1];
        var nextId = next.GetProperty("id").GetGuid();
        var start = next.GetProperty("startsAt").GetDateTimeOffset();
        (await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{nextId}/seat", new { seat = "Onsite" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var move = new
        {
            trainingSessionId = sessionId,
            occurrenceId = nextId,
            expectedStart = start,
            place = new { venueName = "The Annex", street = "Rue Haute 5", postalCode = "1000", city = "Brussels" },
            onsiteCapacity = 20,
            reason = "Burst pipe."
        };
        (await member.PostAsJsonAsync("/TrainerReplacement/venue", move)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var outsider = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await outsider.PostAsJsonAsync("/TrainerReplacement/venue", move)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await organizer.PostAsJsonAsync(route, move with { expectedStart = start.AddHours(1) }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await organizer.PostAsJsonAsync(route, move)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldBeRefusedWithAsync(
            await organizer.PostAsJsonAsync(route, move), HttpStatusCode.BadRequest, "TrainingSession.VenueUnchanged");
        var days = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences");
        days[0].GetProperty("venueChanges").GetArrayLength().Should().Be(0);
        var change = days[1].GetProperty("venueChanges").EnumerateArray().Should().ContainSingle().Which;
        change.GetProperty("reason").GetString().Should().Be("Burst pipe.");
        change.GetProperty("newVenue").GetProperty("place").GetProperty("street").GetString().Should().Be("Rue Haute 5");
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            var read = item.GetProperty("session").GetProperty("occurrences");
            read[0].GetProperty("venueChanged").GetBoolean().Should().BeFalse();
            read[1].GetProperty("venueChanged").GetBoolean().Should().BeTrue();
            read[1].GetProperty("access").GetProperty("street").GetString().Should().Be("Rue Haute 5");
            read[1].GetProperty("seatChangesUntil").GetDateTimeOffset().Should().Be(start);
            item.GetRawText().Should().NotContain("Burst pipe.", "the reason is the organizers' own");
        }
    }

    /// <summary>
    /// AC-ENR-65 to AC-ENR-69. A member shares needs from the closed list with their consent, and the
    /// organizers alone read them. A move of the class says there is something to check, and a
    /// withdrawn request is gone for everybody.
    /// </summary>
    [Fact]
    public async Task AccommodationRequest_IsSharedWithTheOrganizersAlone_UntilWithdrawn()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var route = $"/Enrollment/{enrollmentId}/accommodations";
        var forTrainer = $"/TrainerReplacement/{sessionId}/accommodations";
        var forCenter = $"/Administration/replacements/{sessionId}/accommodations";
        var next = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("occurrences")[1];
        (await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{next.GetProperty("id").GetGuid()}/seat",
            new { seat = "Onsite" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(route, new { needs = new[] { "LargePrint" }, consent = false }),
            HttpStatusCode.BadRequest, "Enrollment.AccommodationConsentRequired");
        var refused = await member.PutAsJsonAsync(route, new { needs = new[] { "I use a wheelchair" }, consent = true });
        (await refused.Content.ReadAsStringAsync()).Should().NotContain("wheelchair", "a refusal never repeats what was written");
        await ShouldBeRefusedWithAsync(refused, HttpStatusCode.BadRequest, "Enrollment.UnknownAccommodationNeed");
        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(route, new { needs = Array.Empty<string>(), consent = true }),
            HttpStatusCode.BadRequest, "Enrollment.NoAccommodationNeed");
        (await member.PutAsJsonAsync(route, new { needs = new[] { "LargePrint" }, consent = true, note = "Because." }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "there is no field to explain oneself in");
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await stranger.PutAsJsonAsync(route, new { needs = new[] { "LargePrint" }, consent = true }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await member.PutAsJsonAsync(route, new { needs = new[] { "ExtraBreaks", "StepFreeAccess" }, consent = true }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("accommodations").GetProperty("needs").EnumerateArray().Select(need => need.GetString())
                .Should().Equal("StepFreeAccess", "ExtraBreaks");
        }

        foreach (var own in new[] { $"/Enrollment/{enrollmentId}", "/Enrollment/mine" })
        {
            (await member.GetAsync(own)).Headers.CacheControl!.NoStore.Should().BeTrue("{0} carries the caller's needs", own);
        }

        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        foreach (var (reader, address) in new[] { (trainer, forTrainer), (administrator, forCenter) })
        {
            var read = await reader.GetAsync(address);
            read.Headers.CacheControl!.NoStore.Should().BeTrue();
            var request = (await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray()
                .Should().ContainSingle().Which;
            request.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
            request.GetProperty("needs").EnumerateArray().Select(need => need.GetString()).Should().Equal("StepFreeAccess", "ExtraBreaks");
            request.GetProperty("classes").GetArrayLength().Should().Be(2);
        }

        (await member.GetAsync(forTrainer)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.GetAsync(forCenter)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var outsider = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await outsider.GetAsync(forTrainer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        foreach (var elsewhere in new[]
                 {
                     $"/TrainingSession/{sessionId}/enrollments", $"/TrainingSession/{sessionId}",
                     "/TrainerReplacement"
                 })
        {
            (await trainer.GetStringAsync(elsewhere)).Should().NotContain("StepFreeAccess", "{0} is not where needs are read", elsewhere);
        }

        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        (await trainer.PostAsJsonAsync("/TrainerReplacement/venue", new
        {
            trainingSessionId = sessionId,
            occurrenceId = next.GetProperty("id").GetGuid(),
            expectedStart = next.GetProperty("startsAt").GetDateTimeOffset(),
            place = new { venueName = "The Annex", street = "Rue Haute 5", postalCode = "1000", city = "Brussels" },
            onsiteCapacity = 20,
            reason = "Burst pipe."
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>(forTrainer)).GetProperty("items")[0].GetProperty("classes").EnumerateArray()
            .ToDictionary(day => day.GetProperty("occurrenceId").GetGuid(), day => day.GetProperty("placeChanged").GetBoolean())
            .Should().BeEquivalentTo(new Dictionary<Guid, bool> { [dayId] = false, [next.GetProperty("id").GetGuid()] = true });

        (await stranger.DeleteAsync(route)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.DeleteAsync(route)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.DeleteAsync(route)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await trainer.GetFromJsonAsync<JsonElement>(forTrainer)).GetProperty("items").GetArrayLength().Should().Be(0);
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            (item.TryGetProperty("accommodations", out var left) && left.ValueKind != JsonValueKind.Null).Should().BeFalse();
        }

        (await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await member.PutAsJsonAsync(route, new { needs = new[] { "LargePrint" }, consent = true }),
            HttpStatusCode.Conflict, "Enrollment.NotActive");
    }

    /// <summary>
    /// AC-ENR-58. The member of a day moved after they enrolled gives that seat back and keeps the
    /// other: the answer names the start they were shown, counts once, and is theirs alone to give.
    /// </summary>
    [Fact]
    public async Task AMovedDay_IsDeclinedOnce_AndTheOthersAreKept()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var session = $"/TrainingSession/{sessionId}";
        var next = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences")[1];
        var nextId = next.GetProperty("id").GetGuid();
        var agreed = next.GetProperty("startsAt").GetDateTimeOffset();
        var route = $"/Enrollment/{enrollmentId}/occurrences/{nextId}/decline";
        await ShouldBeRefusedWithAsync(await member.PostAsJsonAsync(route, new { expectedStart = agreed }),
            HttpStatusCode.BadRequest, "Enrollment.NothingToDecline");

        var newDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agreed, Brussels).DateTime).AddDays(3);
        (await trainer.PostAsJsonAsync($"{session}/occurrences/{nextId}/reschedule",
            new { day = Iso(newDay), startsAt = "09:10:00", endsAt = "09:20:00", reason = "Unforeseen" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var offered = (await BothReadsOfAsync(member, enrollmentId))[0].GetProperty("session").GetProperty("occurrences")[1];
        offered.GetProperty("canDecline").GetBoolean().Should().BeTrue();
        offered.GetProperty("agreedStart").GetDateTimeOffset().Should().Be(agreed);
        var answer = new { expectedStart = offered.GetProperty("startsAt").GetDateTimeOffset() };

        var stranger = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await stranger.PostAsJsonAsync(route, answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ShouldBeRefusedWithAsync(await member.PostAsJsonAsync(route, new { expectedStart = agreed }),
            HttpStatusCode.Conflict, "Enrollment.ProposalChanged");

        var asked = Factory.Clock.GetUtcNow();
        (await member.PostAsJsonAsync(route, answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var answered = Factory.Clock.GetUtcNow();

        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await ShouldBeRefusedWithAsync(
            await member.PostAsJsonAsync(route, answer), HttpStatusCode.Conflict, "Enrollment.OccurrenceDeclined");
        var days = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences");
        days[0].GetProperty("remoteSeatsTaken").GetInt32().Should().Be(1);
        days[1].GetProperty("remoteSeatsTaken").GetInt32().Should().Be(0);
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("status").GetString().Should().Be("Confirmed");
            var read = item.GetProperty("session").GetProperty("occurrences")[1];
            read.GetProperty("declinedAt").GetDateTimeOffset().Should().BeOnOrAfter(asked)
                .And.BeOnOrBefore(answered, "the repeated answer records nothing");
            read.GetProperty("canDecline").GetBoolean().Should().BeFalse();
        }
    }

    /// <summary>
    /// AC-ENR-59, AC-ENR-60. The member asks to miss two classes with the dates they were shown, the trainer
    /// reads the request and answers it against the dates in force, and the seats stay taken through the break
    /// and the early return.
    /// </summary>
    [Fact]
    public async Task ABreak_IsAskedAnsweredAndEndedEarly_WithTheSeatsKept()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 4);
        var session = $"/TrainingSession/{sessionId}";
        var route = $"/Enrollment/{enrollmentId}/participation-break";
        var decision = $"{session}/enrollments/{enrollmentId}/participation-break/decision";
        async Task<JsonElement[]> DaysAsync() => [.. (await BothReadsOfAsync(member, enrollmentId))[0]
            .GetProperty("session").GetProperty("occurrences").EnumerateArray()];
        static object Shown(JsonElement day)
            => new { trainingOccurrenceId = day.GetProperty("id").GetGuid(), expectedStart = day.GetProperty("startsAt").GetDateTimeOffset() };
        static object Asking(JsonElement[] days) => new { occurrences = new[] { Shown(days[1]), Shown(days[2]) }, returnOccurrence = Shown(days[3]) };
        async Task<DateTimeOffset> PendingAsync()
        {
            var row = (await trainer.GetFromJsonAsync<JsonElement>($"{session}/enrollments")).GetProperty("items")[0];
            row.GetProperty("canDecideBreak").GetBoolean().Should().BeTrue();
            return row.GetProperty("participationBreak").GetProperty("requestedAt").GetDateTimeOffset();
        }

        var days = await DaysAsync();
        days.Select(day => day.GetProperty("canTakeBreak").GetBoolean()).Should().Equal(false, true, true, true, false);
        (await member.PostAsJsonAsync(route, new { occurrences = new[] { Shown(days[1]) } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "a break names the class it ends with");
        await ShouldBeRefusedWithAsync(
            await member.PostAsJsonAsync(route, new { occurrences = new[] { Shown(days[0]) }, returnOccurrence = Shown(days[1]) }),
            HttpStatusCode.BadRequest, "Enrollment.InvalidBreak");
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await stranger.PostAsJsonAsync(route, Asking(days))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.PostAsJsonAsync(route, Asking(days))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await ShouldBeRefusedWithAsync(
            await member.PostAsJsonAsync(route, Asking(days)), HttpStatusCode.Conflict, "Enrollment.BreakAlreadyOpen");

        var requestedAt = await PendingAsync();
        (await member.PostAsJsonAsync(decision, new { approved = true, requestedAt })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await (await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory)).PostAsJsonAsync(decision, new { approved = true, requestedAt }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        var newDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(days[1].GetProperty("startsAt").GetDateTimeOffset(), Brussels).DateTime).AddDays(1);
        (await trainer.PostAsJsonAsync($"{session}/occurrences/{days[1].GetProperty("id").GetGuid()}/reschedule",
            new { day = Iso(newDay), startsAt = "09:10:00", endsAt = "09:20:00", reason = "Unforeseen" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsJsonAsync(decision, new { approved = true, requestedAt }), HttpStatusCode.Conflict, "Enrollment.BreakChanged");
        (await PendingAsync()).Should().Be(requestedAt, "a refused approval changes nothing");

        (await member.DeleteAsync(route)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsJsonAsync(route, Asking(await DaysAsync()))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsJsonAsync(decision, new { approved = true, requestedAt = await PendingAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("status").GetString().Should().Be("Confirmed");
            item.GetProperty("canReturnFromBreak").GetBoolean().Should().BeTrue();
            item.GetProperty("participationBreak").GetProperty("breakStatus").GetString().Should().Be("Approved");
            item.GetProperty("session").GetProperty("occurrences").EnumerateArray()
                .Select(day => day.GetProperty("onBreak").GetBoolean()).Should().Equal(false, true, true, false, false);
        }

        await ShouldBeRefusedWithAsync(
            await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{days[2].GetProperty("id").GetGuid()}/seat", new { seat = "Onsite" }),
            HttpStatusCode.Conflict, "Enrollment.OnBreak");
        (await member.PostAsync($"{route}/return", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsync($"{route}/return", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await DaysAsync()).Select(day => day.GetProperty("onBreak").GetBoolean()).Should().AllBeEquivalentTo(false);
        (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences").EnumerateArray()
            .Select(day => day.GetProperty("remoteSeatsTaken").GetInt32()).Should().AllBeEquivalentTo(1);
    }

    /// <summary>
    /// AC-ENR-61, AC-ATT-18. A member asks to make up a class they missed, the trainer proposes one of another
    /// session, and the member comes to it: their own absence stays, counted as made up once. The class stays
    /// in their commitments and in the calendar file once that session is completed (CAL-12, CAL-13).
    /// </summary>
    [Fact]
    public async Task AMissedClass_IsMadeUpInAnotherSession()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        (await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{dayId}/absence", new { requestJustification = false }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var own = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
        var (hostId, host, hostStart) = await AHostTomorrowAsync(trainer, own.GetProperty("trainingId").GetGuid());
        var request = new { enrollmentId, trainingOccurrenceId = dayId, wishedClass = host };
        async Task<JsonElement> MakeUpAsync() => (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("makeUps")[0];

        await ShouldBeRefusedWithAsync(await member.PostAsJsonAsync("/MakeUp", request), HttpStatusCode.BadRequest, "MakeUp.NotAnAbsence");
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await stranger.PostAsJsonAsync("/MakeUp", request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var classes = await member.GetFromJsonAsync<JsonElement>($"/MakeUp/classes/{enrollmentId}/{dayId}");
        classes.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("trainingSessionId").GetGuid())
            .Should().Equal([hostId, hostId], "each class of another session of the training is listed").And.NotContain(sessionId);

        var asked = await member.PostAsJsonAsync("/MakeUp", request);
        asked.StatusCode.Should().Be(HttpStatusCode.Created);
        asked.Headers.Location!.ToString().Should().EndWith($"/Enrollment/{enrollmentId}");
        var id = await asked.Content.ReadFromJsonAsync<Guid>();
        await ShouldBeRefusedWithAsync(await member.PostAsJsonAsync("/MakeUp", request), HttpStatusCode.Conflict, "MakeUp.AlreadyOpen");

        var confirmation = new { expectedStart = hostStart, seat = "Onsite" };
        var pending = (await trainer.GetFromJsonAsync<JsonElement>("/MakeUpRequest")).GetProperty("items")[0];
        pending.GetProperty("id").GetGuid().Should().Be(id);
        pending.GetProperty("status").GetString().Should().Be("Requested");
        (await member.PostAsJsonAsync($"/MakeUpRequest/{id}/proposal", host)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var elsewhere = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await elsewhere.PostAsJsonAsync($"/MakeUpRequest/{id}/proposal", host)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ShouldBeRefusedWithAsync(
            await member.PostAsJsonAsync($"/MakeUp/{id}/confirmation", confirmation), HttpStatusCode.Conflict, "MakeUp.Changed");
        (await trainer.PostAsJsonAsync($"/MakeUpRequest/{id}/proposal", host)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsJsonAsync($"/MakeUp/{id}/confirmation", confirmation)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var booked = await MakeUpAsync();
        booked.GetProperty("status").GetString().Should().Be("Booked");
        booked.GetProperty("access").GetRawText().Should().Contain("Rue de la Loi 16").And.NotContain("meet.example.com");
        var welcomed = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{hostId}");
        welcomed.GetProperty("occurrences").EnumerateArray().Select(day => day.GetProperty("onsiteSeatsTaken").GetInt32())
            .Should().Equal([1, 0], "the guest holds a place on that date alone");
        (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine")).GetProperty("items").GetArrayLength().Should().Be(1);

        await AdvancePastTheEnrollmentsCloseAsync(trainer, hostId, TimeSpan.FromHours(24));
        var hostSheet = Sheet(hostId, host.TrainingOccurrenceId);
        (await trainer.PutAsync(hostSheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>(hostSheet)).GetProperty("entries").EnumerateArray()
            .Select(entry => entry.GetProperty("isGuest").GetBoolean()).Should().BeEquivalentTo([true, false]);
        (await trainer.PutAsJsonAsync($"{hostSheet}/marks/{enrollmentId}", new { mark = "Present" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{hostSheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await MakeUpAsync()).GetProperty("attended").GetBoolean().Should().BeTrue();
        var summary = (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("participation");
        summary.GetProperty("absent").GetInt32().Should().Be(1);
        summary.GetProperty("madeUp").GetInt32().Should().Be(1);
        await ShouldBeRefusedWithAsync(await member.PostAsJsonAsync("/MakeUp", request), HttpStatusCode.Conflict, "MakeUp.AlreadyMadeUp");

        Factory.Clock.Advance(TimeSpan.FromDays(7));
        var lastSheet = Sheet(hostId, welcomed.GetProperty("occurrences")[1].GetProperty("id").GetGuid());
        (await trainer.PutAsync(lastSheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{lastSheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBecomeCompletedAsync(trainer, hostId);
        (await member.GetFromJsonAsync<JsonElement>("/PersonalCalendar")).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("isMakeUp").GetBoolean()).Select(item => item.GetProperty("trainingOccurrenceId").GetGuid())
            .Should().Equal(host.TrainingOccurrenceId);
        Unfolded(await member.GetStringAsync("/PersonalCalendar/export"))
            .SkipWhile(line => line != $"UID:{host.TrainingOccurrenceId}-participant@traininghub").TakeWhile(line => line != "END:VEVENT")
            .Should().Contain("STATUS:CONFIRMED");
    }

    /// <summary>
    /// ENR-100, ENR-103. A proposal holds a place on that date before anybody confirms it, giving it up releases the place
    /// and uses one proposal, and the third one leaves nothing to ask for.
    /// </summary>
    [Fact]
    public async Task AProposal_HoldsAPlace_AndThreeAreTheMost()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        (await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{dayId}/absence", new { requestJustification = false }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var own = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
        var (hostId, host, hostStart) = await AHostTomorrowAsync(trainer, own.GetProperty("trainingId").GetGuid());
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var request = new { enrollmentId, trainingOccurrenceId = dayId };

        for (var left = 3; left > 0; left--)
        {
            var asked = await member.PostAsJsonAsync("/MakeUp", request);
            asked.StatusCode.Should().Be(HttpStatusCode.Created);
            var id = await asked.Content.ReadFromJsonAsync<Guid>();
            (await trainer.PostAsJsonAsync($"/MakeUpRequest/{id}/proposal", host)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var held = await MakeUpAsync(id);
            held.GetProperty("status").GetString().Should().Be("Proposed");
            held.GetProperty("seat").GetString().Should().Be("Onsite");
            held.GetProperty("confirmBy").GetDateTimeOffset().Should().Be(hostStart, "the class starts before the three days are over");
            held.GetProperty("proposalsLeft").GetInt32().Should().Be(left);
            (await PlacesAsync()).Should().Equal([1, 0], "a proposal holds a place on that date alone");

            (await member.DeleteAsync($"/MakeUp/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await MakeUpAsync(id)).GetProperty("proposalsLeft").GetInt32().Should().Be(left - 1);
            (await PlacesAsync()).Should().Equal(0, 0);
        }

        await ShouldBeRefusedWithAsync(await member.PostAsJsonAsync("/MakeUp", request), HttpStatusCode.Conflict, "MakeUp.NoProposalLeft");
        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("makeUpOpportunities")
            .GetArrayLength().Should().Be(0);

        async Task<JsonElement> MakeUpAsync(Guid id)
            => (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("makeUps").EnumerateArray()
                .Single(makeUp => makeUp.GetProperty("id").GetGuid() == id);

        async Task<int[]> PlacesAsync()
            => [.. (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{hostId}")).GetProperty("occurrences").EnumerateArray()
                .Select(day => day.GetProperty("onsiteSeatsTaken").GetInt32())];
    }

    /// <summary>
    /// ENR-106, AC-ENR-87. A member who misses the make-up class too, asks again and books another keeps every class in
    /// My commitments and in the calendar file, each once.
    /// </summary>
    [Fact]
    public async Task AMissedMakeUpClass_StaysInMyCommitments_BesideTheNextOne()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        (await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{dayId}/absence", new { requestJustification = false }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var own = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
        var (hostId, first, _) = await AHostTomorrowAsync(trainer, own.GetProperty("trainingId").GetGuid());
        var hosted = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{hostId}")).GetProperty("occurrences");
        await MissAsync(Sheet(sessionId, dayId));
        await BookAsync(hosted[0]);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, hostId, TimeSpan.FromHours(24));
        await MissAsync(Sheet(hostId, first.TrainingOccurrenceId));

        await BookAsync(hosted[1]);

        var next = hosted[1].GetProperty("id").GetGuid();
        Guid[] classes = [dayId, first.TrainingOccurrenceId, own.GetProperty("occurrences")[1].GetProperty("id").GetGuid(), next];
        var items = (await member.GetFromJsonAsync<JsonElement>("/PersonalCalendar")).GetProperty("items").EnumerateArray().ToArray();
        items.Select(item => item.GetProperty("trainingOccurrenceId").GetGuid()).Should().Equal(classes);
        items.Select(item => item.GetProperty("isMakeUp").GetBoolean()).Should().Equal(false, true, false, true);
        var file = Unfolded(await member.GetStringAsync("/PersonalCalendar/export"));
        file.Where(line => line.StartsWith("UID:", StringComparison.Ordinal))
            .Should().Equal(classes.Select(id => $"UID:{id}-participant@traininghub"));
        file.Where(line => line.StartsWith("STATUS:", StringComparison.Ordinal))
            .Should().Equal(Enumerable.Repeat("STATUS:CONFIRMED", classes.Length));

        async Task MissAsync(string sheet)
        {
            (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        async Task BookAsync(JsonElement day)
        {
            var asked = await member.PostAsJsonAsync("/MakeUp", new { enrollmentId, trainingOccurrenceId = dayId });
            asked.StatusCode.Should().Be(HttpStatusCode.Created);
            var id = await asked.Content.ReadFromJsonAsync<Guid>();
            (await trainer.PostAsJsonAsync($"/MakeUpRequest/{id}/proposal", new HostClass(hostId, day.GetProperty("id").GetGuid())))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await member.PostAsJsonAsync($"/MakeUp/{id}/confirmation",
                    new { expectedStart = day.GetProperty("startsAt").GetDateTimeOffset(), seat = "Onsite" }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
    }

    /// <summary>
    /// ENR-74. Whoever stays away without a word is marked absent and has nothing to make up, and a report comes
    /// too late once the class began.
    /// </summary>
    [Fact]
    public async Task AnAbsenceNobodyReported_CannotBeMadeUp()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Absent" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{dayId}/absence", new { requestJustification = false }))
            .IsSuccessStatusCode.Should().BeFalse("the class has begun");
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldBeRefusedWithAsync(
            await member.PostAsJsonAsync("/MakeUp", new { enrollmentId, trainingOccurrenceId = dayId }),
            HttpStatusCode.BadRequest, "MakeUp.AbsenceNotReported");
        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("makeUpOpportunities")
            .GetArrayLength().Should().Be(0);
    }

    // Another session of the same training, tomorrow and a week later, with one participant of its own so that
    // the settlement of enrollments keeps it.
    private async Task<(Guid SessionId, HostClass Class, DateTimeOffset StartsAt)> AHostTomorrowAsync(HttpClient trainer, Guid trainingId)
    {
        var tomorrow = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime).AddDays(1);
        var created = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var sessionId = await PublishSessionAsync(trainer, await created.Content.ReadFromJsonAsync<Guid>(), new SessionPlan(
            Day: tomorrow, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: tomorrow.AddDays(-2), OpensAt: "09:00:00",
            ClosesOn: tomorrow, ClosesAt: "08:05:00",
            MinimumParticipants: 1), onsiteCapacity: 12, weeklyRepeats: 1);
        var participant = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await SessionJourneys.EnrollAsync(participant, sessionId, "Remote")).StatusCode.Should().Be(HttpStatusCode.Created);
        var day = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("occurrences")[0];

        return (sessionId, new HostClass(sessionId, day.GetProperty("id").GetGuid()), day.GetProperty("startsAt").GetDateTimeOffset());
    }

    private sealed record HostClass(Guid TrainingSessionId, Guid TrainingOccurrenceId);

    /// <summary>
    /// A day postponed without a new date has no start left to reach: past its former start both of
    /// the member's reads still say the enrollment is active and the day postponed, and the member
    /// withdraws from the whole session, once (ENR-10, #309).
    /// </summary>
    [Fact]
    public async Task APostponedDay_PastItsFormerStart_LeavesWithdrawalOpen()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var session = $"/TrainingSession/{sessionId}";
        var planned = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences");
        var start = planned[0].GetProperty("startsAt").GetDateTimeOffset();
        planned.EnumerateArray().Select(day => day.GetProperty("remoteSeatsTaken").GetInt32()).Should().Equal(1, 1);
        (await trainer.PostAsJsonAsync("/TrainerReplacement/postpone",
                new { trainingSessionId = sessionId, occurrenceId = dayId, expectedStart = start }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(12));

        var withdrawal = $"/Enrollment/{enrollmentId}/withdraw";
        var detail = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        foreach (var item in new[] { detail, listed })
        {
            item.GetProperty("isActive").GetBoolean().Should().BeTrue();
            item.GetProperty("session").GetProperty("occurrences").EnumerateArray()
                .Select(day => day.GetProperty("postponed").GetBoolean()).Should().Equal(true, false);
        }

        (await member.PostAsync(withdrawal, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}"))
            .GetProperty("status").GetString().Should().Be("Withdrawn");
        (await trainer.GetFromJsonAsync<JsonElement>($"{session}/enrollments"))
            .GetProperty("items").EnumerateArray().Should().BeEmpty();
        var emptied = await trainer.GetFromJsonAsync<JsonElement>(session);
        emptied.GetProperty("remoteSeatsTaken").GetInt32().Should().Be(0);
        emptied.GetProperty("occurrences").EnumerateArray()
            .Select(day => day.GetProperty("remoteSeatsTaken").GetInt32()).Should().Equal(0, 0);
        await ShouldBeRefusedWithAsync(
            await member.PostAsync(withdrawal, content: null), HttpStatusCode.Conflict, "Enrollment.NotActive");
    }

    /// <summary>
    /// ENR-35. The former start of a day postponed without a new date closes nothing: past it the
    /// roster still offers the refusal, and the trainer's refusal is accepted (#386).
    /// </summary>
    [Fact]
    public async Task APostponedDay_PastItsFormerStart_LeavesTheRefusalOffered()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var first = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("occurrences")[0];
        (await trainer.PostAsJsonAsync("/TrainerReplacement/postpone", new
        {
            trainingSessionId = sessionId,
            occurrenceId = dayId,
            expectedStart = first.GetProperty("startsAt").GetDateTimeOffset()
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(12));

        var roster = $"/TrainingSession/{sessionId}/enrollments";
        (await trainer.GetFromJsonAsync<JsonElement>(roster)).GetProperty("items")[0]
            .GetProperty("canRefuse").GetBoolean().Should().BeTrue();
        (await trainer.PostAsJsonAsync($"{roster}/{enrollmentId}/refuse", new { motive = "ArrivesLate" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}"))
            .GetProperty("status").GetString().Should().Be("Refused");
    }

    /// <summary>
    /// With its only day postponed without a new date the member's seat is held and gives no way
    /// in: both reads say that new dates are pending, before the former slot and once it has gone
    /// by, while the trainer reads since when and the offer which slot it was. A new date brings the
    /// appointment, the activity and the way in back (ENR-52 to ENR-56, #310).
    /// </summary>
    [Fact]
    public async Task EveryDayPostponed_HoldsTheSeatWithoutAccess_UntilANewDateIsSet()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        var session = $"/TrainingSession/{sessionId}";
        var asked = Factory.Clock.GetUtcNow();
        var start = await PostponeTheOnlyDayAsync(trainer, sessionId, dayId);

        var held = await trainer.GetFromJsonAsync<JsonElement>(session);
        var since = held.GetProperty("occurrences")[0].GetProperty("postponedAt").GetDateTimeOffset();
        since.Should().BeOnOrAfter(asked).And.BeOnOrBefore(Factory.Clock.GetUtcNow());
        (await trainer.GetFromJsonAsync<JsonElement>("/TrainerReplacement"))
            .GetProperty("items")[0].GetProperty("slots")[0].GetProperty("postponedAt").GetDateTimeOffset().Should().Be(since);
        var offered = (await Factory.CreateClient().GetFromJsonAsync<JsonElement>(
                $"/OfferedSession/trainings/{held.GetProperty("trainingId").GetGuid()}"))
            .GetProperty("items")[0].GetProperty("occurrences")[0];
        offered.GetProperty("postponed").GetBoolean().Should().BeTrue();
        offered.GetProperty("startsAt").GetDateTimeOffset().Should().Be(start);
        await ShouldHoldASeatAwaitingNewDatesAsync(member, enrollmentId);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        await ShouldHoldASeatAwaitingNewDatesAsync(member, enrollmentId);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime);
        (await trainer.PostAsJsonAsync($"{session}/occurrences/{dayId}/reschedule",
            new { day = Iso(today), startsAt = "10:10:00", endsAt = "10:20:00", reason = "Unforeseen" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("isActive").GetBoolean().Should().BeTrue();
            item.GetProperty("awaitsNewDates").GetBoolean().Should().BeFalse();
            var read = item.GetProperty("session");
            read.GetProperty("access").GetProperty("remoteUrl").GetString().Should().Be("https://meet.example.com/enrollment");
            var day = read.GetProperty("occurrences")[0];
            day.GetProperty("postponed").GetBoolean().Should().BeFalse();
            day.GetProperty("startsAt").GetDateTimeOffset().Should().Be(start.AddHours(2));
        }

        var dated = (await trainer.GetFromJsonAsync<JsonElement>(session)).GetProperty("occurrences")[0];
        (dated.TryGetProperty("postponedAt", out var still) && still.ValueKind != JsonValueKind.Null)
            .Should().BeFalse("the day has a date again");
    }

    /// <summary>
    /// Nothing was taught, so the seat can still be given back once every former slot has gone by:
    /// the member withdraws while new dates are pending, once, and the seat is free again
    /// (ENR-10, ENR-53, #310).
    /// </summary>
    [Fact]
    public async Task EveryDayPostponed_PastItsFormerEnd_LeavesWithdrawalOpen()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await PostponeTheOnlyDayAsync(trainer, sessionId, dayId);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        await ShouldHoldASeatAwaitingNewDatesAsync(member, enrollmentId);
        var withdrawal = $"/Enrollment/{enrollmentId}/withdraw";

        (await member.PostAsync(withdrawal, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("status").GetString().Should().Be("Withdrawn");
            item.GetProperty("awaitsNewDates").GetBoolean().Should().BeFalse();
        }

        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("occurrences")[0].GetProperty("remoteSeatsTaken").GetInt32().Should().Be(0);
        await ShouldBeRefusedWithAsync(
            await member.PostAsync(withdrawal, content: null), HttpStatusCode.Conflict, "Enrollment.NotActive");
    }

    /// <summary>
    /// A session canceled while new dates are pending is canceled like any other: the enrollment
    /// ends with it, the whole price is owed because nothing was taught, and no new date can be set
    /// afterward (ENR-53, FIN-07, #310).
    /// </summary>
    [Fact]
    public async Task CanceledWhileEveryDayAwaitsANewDate_EndsTheEnrollment_AndNoNewDateRevivesIt()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        var session = $"/TrainingSession/{sessionId}";
        await PostponeTheOnlyDayAsync(trainer, sessionId, dayId);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));

        (await trainer.PostAsJsonAsync($"{session}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime);
        await ShouldBeRefusedWithAsync(
            await trainer.PostAsJsonAsync($"{session}/occurrences/{dayId}/reschedule",
                new { day = Iso(today), startsAt = "10:10:00", endsAt = "10:20:00", reason = "Unforeseen" }),
            HttpStatusCode.BadRequest, "TrainingSession.Canceled");
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("status").GetString().Should().Be("Canceled");
            item.GetProperty("isActive").GetBoolean().Should().BeFalse();
            item.GetProperty("awaitsNewDates").GetBoolean().Should().BeFalse();
            item.GetProperty("fullRefundDue").GetDecimal().Should().Be(544.50m);
        }
    }

    /// <summary>Only accepted teaching appears, and the participant sees no access details.</summary>
    [Fact]
    public async Task PersonalCalendar_TracksAcceptedTeachingAndConfirmedAttendance()
    {
        using var trip = TravelToAMorningInBrussels();
        var (owner, sessionId, occurrenceId, enrollmentId, member) = await ADayWithAParticipantAsync();
        const string calendar = "/PersonalCalendar";
        using var response = await member.GetAsync(calendar);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var participant = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0];
        participant.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
        participant.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(occurrenceId);
        participant.GetProperty("seat").GetString().Should().Be("Remote");
        participant.GetProperty("shortTrip").GetBoolean().Should().BeFalse();
        participant.TryGetProperty("remoteUrl", out _).Should().BeFalse();
        participant.TryGetProperty("address", out _).Should().BeFalse();
        (await member.GetAsync(calendar + "?pageSize=101")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var proposal = new { trainingSessionId = sessionId, candidateId, occurrenceIds = new[] { occurrenceId }, qualificationConfirmed = true };
        (await owner.PostAsJsonAsync("/TrainerReplacement/propose", proposal)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await colleague.GetFromJsonAsync<JsonElement>(calendar)).GetProperty("items").GetArrayLength().Should().Be(0);
        var original = (await owner.GetFromJsonAsync<JsonElement>(calendar)).GetProperty("items")[0];
        original.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(occurrenceId);
        original.GetProperty("isReplacement").GetBoolean().Should().BeFalse();
        var duties = await colleague.GetFromJsonAsync<JsonElement>("/TrainerReplacement");
        var invitationId = duties.GetProperty("items")[0].GetProperty("slots")[0].GetProperty("invitationId").GetGuid();
        var answer = new { trainingSessionId = sessionId, invitationId, accept = true };
        (await colleague.PostAsJsonAsync("/TrainerReplacement/answer", answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await owner.GetFromJsonAsync<JsonElement>(calendar)).GetProperty("items").GetArrayLength().Should().Be(0);
        var teaching = (await colleague.GetFromJsonAsync<JsonElement>(calendar)).GetProperty("items")[0];
        teaching.GetProperty("role").GetString().Should().Be("Trainer");
        teaching.GetProperty("isReplacement").GetBoolean().Should().BeTrue();
        teaching.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(occurrenceId);
    }

    /// <summary>
    /// AC-CAL-05, AC-CAL-06 and AC-CAL-09. A member downloads their own commitments, a moved class keeps
    /// its event, and the file says nothing of how to get in.
    /// </summary>
    [Fact]
    public async Task CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn()
    {
        const string export = "/PersonalCalendar/export";
        using var trip = TravelToAMorningInBrussels();
        (await Factory.CreateClient().GetAsync(export)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var (owner, sessionId, occurrenceId, _, member) = await ADayWithAParticipantAsync();
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await stranger.GetAsync(export)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var response = await member.GetAsync(export);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Content.Headers.ContentType!.ToString().Should().Be("text/calendar; charset=utf-8");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileName.Should().Be("my-commitments.ics");
        var first = Unfolded(await response.Content.ReadAsStringAsync());
        first.Should().ContainSingle(line => line == "BEGIN:VEVENT");
        first.Should().Contain($"UID:{occurrenceId}-participant@traininghub").And.Contain("STATUS:CONFIRMED")
            .And.Contain("SUMMARY:A training held this morning");
        first.Should().NotContain(line => line.Contains("http", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("LOCATION", StringComparison.Ordinal));

        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime);
        (await owner.PostAsJsonAsync($"/TrainingSession/{sessionId}/occurrences/{occurrenceId}/reschedule",
            new { day = Iso(today), startsAt = "10:10:00", endsAt = "10:20:00", reason = "Unforeseen" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var second = Unfolded(await member.GetStringAsync(export));
        second.Should().ContainSingle(line => line == "BEGIN:VEVENT");
        Value(second, "UID").Should().Be(Value(first, "UID"));
        Value(second, "DTSTART").Should().NotBe(Value(first, "DTSTART"));
        long.Parse(Value(second, "SEQUENCE"), CultureInfo.InvariantCulture)
            .Should().BeGreaterThan(long.Parse(Value(first, "SEQUENCE"), CultureInfo.InvariantCulture));
        Value(Unfolded(await owner.GetStringAsync(export)), "UID").Should().Be($"{occurrenceId}-trainer@traininghub");
    }

    /// <summary>AC-CAL-07. A canceled class is canceled in the file, in the language the member reads.</summary>
    [Fact]
    public async Task CalendarExport_CancelsACanceledClass_InTheMembersLanguage()
    {
        using var trip = TravelToAMorningInBrussels();
        var (owner, sessionId, occurrenceId, _, member) = await ADayWithAParticipantAsync();
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        (await owner.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        member.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");

        var file = Unfolded(await member.GetStringAsync("/PersonalCalendar/export"));

        Value(file, "UID").Should().Be($"{occurrenceId}-participant@traininghub");
        file.Should().Contain("STATUS:CANCELLED");
        Value(file, "SUMMARY").Should().Be("Annulé : A training held this morning");
        file.Should().Contain("TRANSP:TRANSPARENT");
    }

    private static string[] Unfolded(string file) => file.Replace("\r\n ", string.Empty, StringComparison.Ordinal).Split("\r\n");

    private static string Value(string[] lines, string name)
        => lines.Single(line => line.StartsWith(name + ":", StringComparison.Ordinal))[(name.Length + 1)..];

    /// <summary>The invited colleague gains access at the accepted start and loses it at the end.</summary>
    [Fact]
    public async Task Replacement_CanReviewDisciplineOnlyDuringAcceptedTeaching()
    {
        using var trip = TravelToAMorningInBrussels();
        var (owner, sessionId, occurrenceId, enrollmentId, _) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var proposal = new { trainingSessionId = sessionId, candidateId, occurrenceIds = new[] { occurrenceId }, qualificationConfirmed = true };
        (await owner.PostAsJsonAsync("/TrainerReplacement/propose", proposal)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var duties = await colleague.GetFromJsonAsync<JsonElement>("/TrainerReplacement");
        var invitationId = duties.GetProperty("items")[0].GetProperty("slots")[0].GetProperty("invitationId").GetGuid();
        var answer = new { trainingSessionId = sessionId, invitationId, accept = true };
        (await colleague.PostAsJsonAsync("/TrainerReplacement/answer", answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var roster = $"/TrainingSession/{sessionId}/enrollments";
        var reprimands = $"{roster}/{enrollmentId}/reprimands";
        var minor = new { severity = "Minor", justification = "Late for class" };
        (await colleague.GetAsync(roster)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await colleague.PostAsJsonAsync(reprimands, minor)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AdvancePastTheEnrollmentsCloseAsync(owner, sessionId, TimeSpan.FromMinutes(10));
        (await colleague.GetAsync(roster)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await colleague.PostAsJsonAsync(reprimands, minor)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Factory.Clock.Advance(TimeSpan.FromMinutes(10));
        (await colleague.GetAsync(roster)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await colleague.PostAsJsonAsync(reprimands, minor)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync(roster)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Both hosts enforce the two actor routes and expose only the outcome to the member.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Exclusion_ProtectsTheDecisionAndAdministrativeCorrection(bool byAdministrator)
    {
        using var trip = TravelToAMorningInBrussels();
        var (owner, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync();
        var other = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var trainerRoute = $"/TrainingSession/{sessionId}/enrollments/{enrollmentId}/exclude";
        var adminRoute = $"/Administration/enrollments/sessions/{sessionId}/{enrollmentId}";
        var decision = new { motive = "Theft", explanation = "Private justification" };

        await ShouldBeRefusedWithAsync(await owner.PostAsJsonAsync(trainerRoute, decision),
            HttpStatusCode.BadRequest, "Enrollment.SessionNotStarted");
        await AdvancePastTheEnrollmentsCloseAsync(owner, sessionId, TimeSpan.FromMinutes(15));
        (await other.PostAsJsonAsync(trainerRoute, decision)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.PostAsJsonAsync(trainerRoute, decision)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await owner.PostAsJsonAsync($"{adminRoute}/exclude", decision)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var result = byAdministrator
            ? await administrator.PostAsJsonAsync($"{adminRoute}/exclude", decision)
            : await owner.PostAsJsonAsync(trainerRoute, decision);
        result.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var detail = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        detail.GetProperty("status").GetString().Should().Be("Excluded");
        detail.GetProperty("isActive").GetBoolean().Should().BeFalse();
        detail.GetProperty("exclusionRefundDue").GetDecimal().Should().BePositive();
        detail.GetRawText().Should().NotContain("Private justification").And.NotContain("Theft").And.NotContain("https://meet.");
        await ShouldBeRefusedWithAsync(await owner.PostAsJsonAsync(trainerRoute, decision),
            HttpStatusCode.Conflict, "Enrollment.NotActive");

        var trainerDocument = $"/TrainingSession/{sessionId}/enrollments/{enrollmentId}/document";
        (await other.PostAsJsonAsync(trainerDocument, new { action = "Video" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.PostAsJsonAsync(trainerDocument, new { action = "Video" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await administrator.PostAsJsonAsync($"{adminRoute}/document", new { action = "Refused" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var unsigned = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        unsigned.GetProperty("exclusionRefundDue").GetDecimal().Should().Be(detail.GetProperty("exclusionRefundDue").GetDecimal());
        unsigned.GetProperty("canPayExclusionRefund").GetBoolean().Should().BeFalse();
        unsigned.GetProperty("signatureDeadline").GetString().Should().NotBeNullOrEmpty();
        (await owner.PostAsJsonAsync(trainerDocument, new { action = "Electronic" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var signed = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        signed.GetProperty("canPayExclusionRefund").GetBoolean().Should().BeTrue();
        signed.GetRawText().Should().NotContain("Private justification").And.NotContain("Electronic");

        var correction = new { justification = "Wrong enrollment" };
        (await owner.PostAsJsonAsync($"{adminRoute}/reinstate", correction)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.PostAsJsonAsync($"{adminRoute}/reinstate", correction)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var restored = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        restored.GetProperty("isActive").GetBoolean().Should().BeTrue();
    }

    /// <summary>
    /// ENR-44, ENR-45. The last class is postponed without a new date and its former end goes by: the
    /// session is not over, so both hosts still offer and accept the trainer's reprimand and the
    /// administration's exclusion. The case names the first class as the start, and no end (ENR-105).
    /// </summary>
    [Fact]
    public async Task Discipline_PastTheFormerEndOfAPostponedLastClass_IsStillOfferedAndAccepted()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync(weeklyRepeats: 1);
        var occurrences = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("occurrences");
        var first = occurrences[0];
        var last = occurrences[1];
        (await trainer.PostAsJsonAsync("/TrainerReplacement/postpone", new
        {
            trainingSessionId = sessionId,
            occurrenceId = last.GetProperty("id").GetGuid(),
            expectedStart = last.GetProperty("startsAt").GetDateTimeOffset()
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));

        // The first class has its outcome, so the attendance worker has nothing left to write here.
        (await trainer.PutAsync(Sheet(sessionId, dayId), content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{Sheet(sessionId, dayId)}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        Factory.Clock.Advance(last.GetProperty("endsAt").GetDateTimeOffset().AddMinutes(5) - Factory.Clock.GetUtcNow());
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        var roster = $"/TrainingSession/{sessionId}/enrollments";
        var offered = (await trainer.GetFromJsonAsync<JsonElement>(roster)).GetProperty("items")[0].GetProperty("discipline");
        offered.ValueKind.Should().Be(JsonValueKind.Object, "the roster offers the decision");
        offered.GetProperty("inProgress").GetBoolean().Should().BeTrue();
        ShouldStartWithoutAnEnd(offered, first.GetProperty("startsAt").GetDateTimeOffset());
        (await trainer.PostAsJsonAsync($"{roster}/{enrollmentId}/reprimands", new { severity = "Minor", justification = "Late reply" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var asked = Factory.Clock.GetUtcNow();
        (await administrator.PostAsJsonAsync($"/Administration/enrollments/sessions/{sessionId}/{enrollmentId}/exclude",
            new { motive = "Theft", explanation = "Private justification" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var answered = Factory.Clock.GetUtcNow();

        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}"))
            .GetProperty("status").GetString().Should().Be("Excluded");
        var decided = await AdministrativeCaseAsync(administrator, trainer, roster);
        ShouldStartWithoutAnEnd(decided, first.GetProperty("startsAt").GetDateTimeOffset());
        decided.GetProperty("excludedAt").GetDateTimeOffset().Should().BeOnOrAfter(asked).And.BeOnOrBefore(answered);
    }

    /// <summary>
    /// ENR-52, ENR-105. While the only class awaits a new date, both hosts answer the administration a
    /// case with no start, rather than the former slot, and no end.
    /// </summary>
    [Fact]
    public async Task Discipline_WhileTheOnlyClassAwaitsANewDate_NamesNeitherAStartNorAnEnd()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, _, _) = await ADayWithAParticipantAsync();
        await PostponeTheOnlyDayAsync(trainer, sessionId, dayId);
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        ShouldStartWithoutAnEnd(
            await AdministrativeCaseAsync(administrator, trainer, $"/TrainingSession/{sessionId}/enrollments"), start: null);
    }

    // The single case the administration finds under the name the trainer's roster gives.
    private static async Task<JsonElement> AdministrativeCaseAsync(HttpClient administrator, HttpClient trainer, string roster)
    {
        const string root = "/Administration/enrollments/participants";
        var row = (await trainer.GetFromJsonAsync<JsonElement>(roster)).GetProperty("items")[0];
        var first = Uri.EscapeDataString(row.GetProperty("firstname").GetString()!);
        var last = Uri.EscapeDataString(row.GetProperty("lastname").GetString()!);
        var participant = (await administrator.GetFromJsonAsync<JsonElement>($"{root}?firstname={first}&lastname={last}"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which.GetProperty("participantId").GetGuid();

        return (await administrator.GetFromJsonAsync<JsonElement>($"{root}/{participant}/sessions"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
    }

    private static void ShouldStartWithoutAnEnd(JsonElement discipline, DateTimeOffset? start)
    {
        discipline.GetProperty("startsAt").Deserialize<DateTimeOffset?>().Should().Be(start);
        discipline.TryGetProperty("endsAt", out _).Should().BeFalse("an exclusion has no end date");
    }

    /// <summary>An administrative bookmark cannot outlive the account or the enrollment's operational window.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Exclusion_ClosesDisciplinaryAccessOnErasureOrExpiry(bool eraseAccount)
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));
        var rosterUrl = $"/TrainingSession/{sessionId}/enrollments";
        var decision = new { motive = "Theft", explanation = "Confidential account of the incident" };
        (await trainer.PostAsJsonAsync($"{rosterUrl}/{enrollmentId}/exclude", decision))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var roster = await trainer.GetFromJsonAsync<JsonElement>(rosterUrl);
        var row = roster.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        row.GetProperty("discipline").GetProperty("explanation").GetString().Should().Be(decision.explanation);
        var first = Uri.EscapeDataString(row.GetProperty("firstname").GetString()!);
        var last = Uri.EscapeDataString(row.GetProperty("lastname").GetString()!);
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        const string root = "/Administration/enrollments/participants";
        var search = $"{root}?firstname={first}&lastname={last}";
        var names = await administrator.GetFromJsonAsync<JsonElement>(search);
        var participant = names.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        var bookmark = $"{root}/{participant.GetProperty("participantId").GetGuid()}/sessions";
        var cases = await administrator.GetFromJsonAsync<JsonElement>(bookmark);
        var item = cases.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        item.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
        item.GetProperty("explanation").GetString().Should().Be(decision.explanation);

        if (eraseAccount)
        {
            (await member.PostAsJsonAsync("/Auth/erase-account", new { password = AuthHelper.MemberPassword }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
            var remaining = await trainer.GetFromJsonAsync<JsonElement>(rosterUrl);
            var anonymous = remaining.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
            anonymous.GetProperty("enrollmentId").GetGuid().Should().Be(enrollmentId);
            anonymous.GetProperty("lastname").ValueKind.Should().Be(JsonValueKind.Null);
            anonymous.GetProperty("discipline").ValueKind.Should().Be(JsonValueKind.Null);
            anonymous.GetRawText().Should().NotContain(decision.explanation);
        }
        else
        {
            // The token issued before the trip would have expired too.
            var cutoff = item.GetProperty("excludedAt").GetDateTimeOffset().AddMonths(24);
            Factory.Clock.Advance(cutoff - Factory.Clock.GetUtcNow());
            administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        }

        foreach (var address in new[] { search, bookmark })
        {
            var empty = await administrator.GetFromJsonAsync<JsonElement>(address);
            empty.GetProperty("totalCount").GetInt32().Should().Be(0);
            empty.GetProperty("items").GetArrayLength().Should().Be(0);
        }
    }

    /// <summary>A mixed record permits confirmation only while both reprimands remain in force.</summary>
    [Fact]
    public async Task Reprimands_RequireReviewAndOnlyAdministrationCorrectsThem()
    {
        using var trip = TravelToAMorningInBrussels();
        var (owner, sessionId, _, enrollmentId, member) = await ADayWithAParticipantAsync();
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        await AdvancePastTheEnrollmentsCloseAsync(owner, sessionId, TimeSpan.FromMinutes(15));
        var trainer = $"/TrainingSession/{sessionId}/enrollments/{enrollmentId}";
        var center = $"/Administration/enrollments/sessions/{sessionId}/{enrollmentId}";
        var minor = new { severity = "Minor", justification = "Late for class" };
        var serious = new { severity = "Serious", justification = "Repeated disruption" };
        var decision = new { motive = "DisturbsOthers", explanation = "Disruption continued" };

        (await member.PostAsJsonAsync($"{trainer}/reprimands", minor)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await owner.PostAsJsonAsync($"{trainer}/reprimands", minor)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await owner.PostAsJsonAsync($"{trainer}/exclude", decision),
            HttpStatusCode.BadRequest, "Enrollment.ReprimandsRequired");
        (await administrator.PostAsJsonAsync($"{center}/reprimands", serious)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var active = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        active.GetProperty("status").GetString().Should().Be("Confirmed");
        active.GetRawText().Should().NotContain("Repeated disruption");

        (await administrator.PostAsJsonAsync($"{center}/reprimands/correct", new { justification = "Unspecified" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var correction = new { index = 0, justification = "Delay excused" };
        (await owner.PostAsJsonAsync($"{center}/reprimands/correct", correction)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.PostAsJsonAsync($"{center}/reprimands/correct", correction)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await owner.PostAsJsonAsync($"{trainer}/exclude", decision),
            HttpStatusCode.BadRequest, "Enrollment.ReprimandsRequired");
        (await owner.PostAsJsonAsync($"{trainer}/reprimands", minor)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await owner.PostAsJsonAsync($"{trainer}/exclude", decision)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // Eight o'clock on a teaching day in Brussels: far enough from midnight for a short day to fit in
    // one date, and reached before anybody signs in, so every token is issued on the moved clock.
    private IDisposable TravelToAMorningInBrussels()
    {
        var morning = SessionJourneys.PlanningDay.ToDateTime(new TimeOnly(8, 0));
        var eightOClock = new DateTimeOffset(morning, Brussels.GetUtcOffset(morning));

        return Factory.Clock.TravelTo(eightOClock);
    }

    // A session published at eight, whose one day runs from 08:10 to 08:20, Brussels time, with one
    // verified member following it remotely. Enrollment closes at 08:05, and one participant is the
    // minimum, so the settlement of enrollments confirms the session rather than canceling it.
    private async Task<(HttpClient Trainer, Guid SessionId, Guid DayId, Guid EnrollmentId, HttpClient Member)> ADayWithAParticipantAsync(
        int weeklyRepeats = 0, decimal amountExcludingVat = 450m)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Factory.Clock.GetUtcNow(), Brussels).DateTime);
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer, "A training held this morning", new SessionPlan(
            Day: today, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: today.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: today, ClosesAt: "08:05:00",
            MinimumParticipants: 1, AmountExcludingVat: amountExcludingVat), weeklyRepeats: weeklyRepeats);
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrolled = await SessionJourneys.EnrollAsync(member, sessionId, "Remote");
        enrolled.StatusCode.Should().Be(HttpStatusCode.Created);
        var session = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");

        return (trainer, sessionId, session.GetProperty("occurrences")[0].GetProperty("id").GetGuid(),
            await enrolled.Content.ReadFromJsonAsync<Guid>(), member);
    }

    /// <summary>
    /// Moves the clock past the enrollment's close, and waits for the settlement worker to settle
    /// the session before the test writes to it again.
    /// </summary>
    /// <remarks>
    /// The worker polls on a real timer, so a clock that jumps past the close makes the session due
    /// at a moment the test does not choose. Its save and the test's next write then race on the
    /// session's row version: the loser answers 409, and a fact failed now and then. Waiting until
    /// the session reads as settled puts the worker's one write first; a settled session is never
    /// settled again, so nothing but the test writes to it afterward, save the completion the last
    /// fact waits for.
    /// </remarks>
    /// <param name="trainer">The trainer's client, who may read the session.</param>
    /// <param name="sessionId">The session whose enrollment closes.</param>
    /// <param name="duration">How far to move the clock, past the close.</param>
    private async Task AdvancePastTheEnrollmentsCloseAsync(HttpClient trainer, Guid sessionId, TimeSpan duration)
    {
        Factory.Clock.Advance(duration);

        var url = $"/TrainingSession/{sessionId}";
        var settled = false;
        for (var attempt = 0; attempt < 40 && !settled; attempt++)
        {
            settled = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("enrollmentSettled").GetBoolean();

            if (!settled)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }
        }

        settled.Should().BeTrue("the settlement worker settles a session once its enrollment has closed");
    }

    // Calls the only day of the session off without a new date, as its trainer, and answers the
    // start it had.
    private static async Task<DateTimeOffset> PostponeTheOnlyDayAsync(HttpClient trainer, Guid sessionId, Guid dayId)
    {
        var start = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("occurrences")[0].GetProperty("startsAt").GetDateTimeOffset();
        (await trainer.PostAsJsonAsync("/TrainerReplacement/postpone",
                new { trainingSessionId = sessionId, occurrenceId = dayId, expectedStart = start }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        return start;
    }

    // The enrollment as its member reads it alone, then in their list.
    private static async Task<JsonElement[]> BothReadsOfAsync(HttpClient member, Guid enrollmentId)
        =>
        [
            await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}"),
            (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
                .GetProperty("items").EnumerateArray().Should().ContainSingle().Which
        ];

    // A seat held while every day awaits a new date: confirmed in a published session, neither
    // active nor over, its day read as a former slot and nothing saying how to get in.
    private static async Task ShouldHoldASeatAwaitingNewDatesAsync(HttpClient member, Guid enrollmentId)
    {
        foreach (var item in await BothReadsOfAsync(member, enrollmentId))
        {
            item.GetProperty("status").GetString().Should().Be("Confirmed");
            item.GetProperty("isActive").GetBoolean().Should().BeFalse();
            item.GetProperty("awaitsNewDates").GetBoolean().Should().BeTrue();
            var session = item.GetProperty("session");
            session.GetProperty("status").GetString().Should().Be("Published");
            session.GetProperty("occurrences")[0].GetProperty("postponed").GetBoolean().Should().BeTrue();
            (session.TryGetProperty("access", out var access) && access.ValueKind != JsonValueKind.Null)
                .Should().BeFalse("a former slot gives no way in");
        }
    }

    // The attendance worker completes a session whose every day has an outcome, at its next poll.
    private static async Task ShouldBecomeCompletedAsync(HttpClient trainer, Guid sessionId)
    {
        var status = "Published";
        for (var attempt = 0; attempt < 40 && status != "Completed"; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            status = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("status").GetString();
        }

        status.Should().Be("Completed", "the attendance worker completes a session whose every day has an outcome");
    }

    private static async Task ShouldBeRefusedWithAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        response.StatusCode.Should().Be(status);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("domainErrors").EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(errorCode);
    }

    // A published session whose only day is in the future.
    private static async Task<(Guid SessionId, Guid DayId)> ASessionWithADayAsync(HttpClient trainer)
    {
        var sessionId = await APublishedSessionOfAsync(trainer);
        var session = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");

        return (sessionId, session.GetProperty("occurrences")[0].GetProperty("id").GetGuid());
    }

    private static string Sheet(Guid sessionId, Guid dayId) => $"/Attendance/{sessionId}/occurrences/{dayId}";

    /// <summary>Only a trainer declaration can resolve an interruption. Corrections keep the reason private.</summary>
    [Fact]
    public async Task InterruptedMinutes_AreDeclaredOnceAndCorrectedAfterReview()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(15));
        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var claim = $"/Enrollment/{enrollmentId}";
        var sheet = Sheet(sessionId, dayId);
        var declare = $"{sheet}/taught-minutes";
        const string administration = "/Administration/attendance";
        var times = $"{administration}/teaching-times?day={SessionJourneys.PlanningDay:yyyy-MM-dd}";
        var correct = $"{administration}/occurrences/{dayId}/taught-minutes/corrections";
        var correction = new { minutes = 4, expectedMinutes = 3, reason = "A minute was missed" };
        var pending = await member.GetFromJsonAsync<JsonElement>(claim);
        pending.GetProperty("refundPending").GetBoolean().Should().BeTrue();
        (await admin.PostAsJsonAsync(correct, correction)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await trainer.GetAsync(times)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.PostAsJsonAsync(declare, new { minutes = 3 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PostAsJsonAsync(declare, new { minutes = -1 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await trainer.PostAsJsonAsync(declare, new { minutes = 3 })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsJsonAsync(declare, new { minutes = 3 })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var declared = await member.GetFromJsonAsync<JsonElement>(claim);
        declared.GetProperty("partialRefundDue").GetDecimal().Should().Be(381.15m);
        var row = (await admin.GetFromJsonAsync<JsonElement>(times)).GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("trainingOccurrenceId").GetGuid() == dayId);
        row.GetProperty("taughtMinutes").GetInt32().Should().Be(3);
        row.TryGetProperty("entries", out _).Should().BeFalse();
        (await trainer.PostAsJsonAsync(correct, correction)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PostAsJsonAsync(correct, correction)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.PostAsJsonAsync(correct, correction)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var corrected = await member.GetFromJsonAsync<JsonElement>(claim);
        corrected.GetProperty("partialRefundDue").GetDecimal().Should().Be(326.70m);
        corrected.GetRawText().Should().NotContain(correction.reason);
        var outcome = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("outcome");
        outcome.GetProperty("taughtMinutes").GetInt32().Should().Be(4);
        outcome.GetProperty("kind").GetString().Should().Be("Interrupted");
        outcome.GetRawText().Should().NotContain(correction.reason);
    }

    /// <summary>A participant can challenge only their own mark. Approval refreshes the printable evidence.</summary>
    [Fact]
    public async Task PrivateReviewRefreshesOnlyTheOwnersStatement()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, session, day, enrollment, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, session, TimeSpan.FromMinutes(25));
        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var sheet = Sheet(session, day);
        var detail = $"/Enrollment/{enrollment}";
        var submit = $"{detail}/occurrences/{day}/review";
        const string pending = "/Administration/attendance/reviews";
        var decide = $"/Administration/attendance/occurrences/{day}/enrollments/{enrollment}/review";
        var request = new { requestedMark = "Present", appeal = false };

        (await trainer.PutAsync(sheet, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollment}", new { mark = "Absent" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsJsonAsync(submit, request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.PostAsJsonAsync(submit, request)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsJsonAsync(submit, request)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await member.GetAsync(pending)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var receipt = (await member.GetFromJsonAsync<JsonElement>(detail)).GetProperty("attendanceReviews")[0];
        receipt.GetProperty("currentMark").GetString().Should().Be("Absent");
        receipt.TryGetProperty("observations", out _).Should().BeFalse();
        var row = (await admin.GetFromJsonAsync<JsonElement>(pending)).GetProperty("items")[0];
        var decision = new
        {
            requestedAt = row.GetProperty("requestedAt").GetDateTimeOffset(),
            appeal = false,
            expectedMark = "Absent",
            expectedMarkRevision = row.GetProperty("markRevision").GetInt32(),
            accepted = true,
            reason = "Verified signature"
        };
        (await trainer.PostAsJsonAsync(decide, decision)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var corrections = $"/Administration/attendance/occurrences/{day}/enrollments/{enrollment}/corrections";
        foreach (var (expectedMark, mark) in new[] { ("Absent", "Late"), ("Late", "Absent") })
        {
            (await admin.PostAsJsonAsync(corrections, new { expectedMark, mark, reason = "Checked the register" }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        (await admin.PostAsJsonAsync(decide, decision)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var refreshed = (await admin.GetFromJsonAsync<JsonElement>(pending)).GetProperty("items")[0];
        decision = decision with { expectedMarkRevision = refreshed.GetProperty("markRevision").GetInt32() };
        decision.expectedMarkRevision.Should().Be(2);
        (await admin.PostAsJsonAsync(decide, decision)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.PostAsJsonAsync(decide, decision)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var updated = await member.GetFromJsonAsync<JsonElement>(detail);
        updated.GetProperty("attendanceReviews")[0].GetProperty("accepted").GetBoolean().Should().BeTrue();
        updated.GetProperty("statement").GetProperty("occurrences")[0].GetProperty("mark").GetString().Should().Be("Present");
        updated.GetRawText().Should().NotContain(decision.reason);
    }

    /// <summary>
    /// A missing mark belongs to the trainer for seven days. Afterwards an accepted request supplies it,
    /// and nothing else does.
    /// </summary>
    [Fact]
    public async Task PrivateReviewSuppliesAMissingMarkOnlyAfterTheTrainersWindow()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, session, day, enrollment, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, session, TimeSpan.FromMinutes(25));
        var sheet = Sheet(session, day);
        var root = $"/Administration/attendance/occurrences/{day}/enrollments/{enrollment}";
        const string pending = "/Administration/attendance/reviews";
        (await trainer.PutAsync(sheet, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PostAsync($"{sheet}/close", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsJsonAsync($"/Enrollment/{enrollment}/occurrences/{day}/review",
            new { requestedMark = "Present", appeal = false })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var row = (await admin.GetFromJsonAsync<JsonElement>(pending)).GetProperty("items")[0];
        row.GetProperty("canApprove").GetBoolean().Should().BeFalse();
        var decision = new
        {
            requestedAt = row.GetProperty("requestedAt").GetDateTimeOffset(),
            appeal = false,
            expectedMark = "NotRecorded",
            expectedMarkRevision = 0,
            accepted = true,
            reason = "Verified signature"
        };
        await ShouldBeRefusedWithAsync(await admin.PostAsJsonAsync($"{root}/review", decision),
            HttpStatusCode.BadRequest, "AttendanceSheet.InvalidCorrection");

        Factory.Clock.Advance(TimeSpan.FromDays(7));
        admin = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await admin.GetFromJsonAsync<JsonElement>(pending)).GetProperty("items")[0]
            .GetProperty("canApprove").GetBoolean().Should().BeTrue();
        await ShouldBeRefusedWithAsync(await admin.PostAsJsonAsync($"{root}/corrections",
                new { expectedMark = "Absent", mark = "Present", reason = "No request" }),
            HttpStatusCode.BadRequest, "AttendanceSheet.InvalidCorrection");
        (await admin.PostAsJsonAsync($"{root}/review", decision with { expectedMark = "Absent" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.PostAsJsonAsync($"{root}/review", decision)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var updated = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollment}");
        updated.GetProperty("statement").GetProperty("occurrences")[0].GetProperty("mark").GetString().Should().Be("Present");
        updated.GetRawText().Should().NotContain(decision.reason);
        var change = (await trainer.GetFromJsonAsync<JsonElement>(sheet)).GetProperty("entries")[0].GetProperty("corrections")[0];
        change.GetProperty("previousMark").GetString().Should().Be("NotRecorded");
    }

    /// <summary>Both hosts attest observed minutes and withhold the private reasoning behind a correction.</summary>
    [Fact]
    public async Task AttendanceTimes_ReviseTheParticipantsStatement()
    {
        using var trip = TravelToAMorningInBrussels();
        var (trainer, sessionId, dayId, enrollmentId, member) = await ADayWithAParticipantAsync();
        await AdvancePastTheEnrollmentsCloseAsync(trainer, sessionId, TimeSpan.FromMinutes(25));
        var sheet = Sheet(sessionId, dayId);
        (await trainer.PutAsync(sheet, content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollmentId}", new { mark = "Late" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var read = await trainer.GetFromJsonAsync<JsonElement>(sheet);
        var start = read.GetProperty("startsAt").GetDateTimeOffset();
        var actualEnd = read.GetProperty("endsAt").GetDateTimeOffset();
        var visits = new[] { new { from = start.AddMinutes(1), until = start.AddMinutes(9) } };
        var times = $"{sheet}/times/{enrollmentId}";
        var request = new { visits, actualEnd, expectedRevision = 0, breaks = Array.Empty<object>() };
        (await member.PutAsJsonAsync(times, request)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PutAsJsonAsync(times, request)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.PutAsJsonAsync(times, request)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await trainer.PostAsync($"{sheet}/close", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var detail = $"/Enrollment/{enrollmentId}";
        var original = (await member.GetFromJsonAsync<JsonElement>(detail)).GetProperty("statement");
        original.GetProperty("occurrences")[0].GetProperty("attendedMinutes").GetInt32().Should().Be(8);

        var admin = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var url = $"/Administration/attendance/occurrences/{dayId}/enrollments/{enrollmentId}/time-corrections";
        var breaks = new[] { new { from = start.AddMinutes(3), until = start.AddMinutes(5) } };
        var correction = new { time = new { expectedRevision = 1, visits, breaks, actualEnd }, reason = "Private evidence" };
        (await admin.PostAsJsonAsync(url, correction)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var result = await member.GetFromJsonAsync<JsonElement>(detail);
        result.GetProperty("participation").GetProperty("attendedMinutes").GetInt32().Should().Be(6);
        var revised = result.GetProperty("statement");
        revised.GetProperty("revision").GetString().Should().NotBe(original.GetProperty("revision").GetString());
        revised.GetRawText().Should().NotContain("Private evidence").And.NotContain("visits");
        (await trainer.GetStringAsync(sheet)).Should().NotContain("Private evidence");
    }
}
