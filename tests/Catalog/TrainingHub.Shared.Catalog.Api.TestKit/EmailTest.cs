using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using Xunit;
using static TrainingHub.Shared.Catalog.Api.TestKit.PublicPages;
using static TrainingHub.Shared.Catalog.Api.TestKit.SessionJourneys;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Proves the email path end to end: a fact committed by the API leaves the host as a real SMTP
/// message and arrives addressed, titled and worded as its handler composed it.
/// </summary>
/// <remarks>
/// The messages are read back from the mail server they were sent to rather than a substituted
/// port, because delivery is exactly what a substitute would assume: that MailKit connects, that
/// the options point somewhere real, that the sender the deployment configured is the one on the
/// wire. Every recipient below is unique per test — the registration helper mints them — so the
/// mailbox accumulating across a fixture's lifetime cannot make one test read another's message.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture — one per host, since the wiring under test is
/// each host's own.</typeparam>
public abstract class EmailTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource, IMailboxSource
{
    /// <summary>
    /// Registering a trainer, delivers the welcome email, through real SMTP.
    /// </summary>
    [Fact]
    public async Task RegisteringATrainer_DeliversTheWelcomeEmail_ThroughRealSmtp()
    {
        var request = AuthHelper.CreateUniqueRegisterRequest();

        var response = await AuthHelper.RegisterTrainerAsync(Factory.CreateClient(), request);
        response.EnsureSuccessStatusCode();

        var text = await Mailbox.WaitForEmailAsync(Factory, request.Email, "Welcome aboard!");

        text.Should().Contain(
            $"{request.Firstname} {request.Lastname}",
            "the handler addresses the trainer by the name the fact carried");
    }

    /// <summary>
    /// Emails sent at the same time, each arrive whole, dots and accents included.
    /// </summary>
    /// <remarks>
    /// A dot at the start of a line is what SMTP ends a message with, so a sender doubles it and a
    /// receiver takes one off. An end that forgot its half would cut the text there or change it.
    /// </remarks>
    [Fact]
    public async Task EmailsSentAtTheSameTime_EachArriveWhole_ThroughRealSmtp()
    {
        using var scope = Factory.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var recipients = Enumerable.Range(1, 8).Select(_ => $"{Guid.NewGuid():N}@example.com").ToList();

        await Task.WhenAll(recipients.Select(recipient => sender.SendAsync(
            new EmailMessage(recipient, "Déjà reçu", $"Première ligne\n.\n..deux points\n{recipient}"))));

        foreach (var recipient in recipients)
        {
            var text = await Mailbox.WaitForEmailAsync(Factory, recipient, "Déjà reçu");

            text.ReplaceLineEndings("\n").TrimEnd()
                .Should().Be($"Première ligne\n.\n..deux points\n{recipient}");
        }
    }

    /// <summary>
    /// A receiver that meets what it does not handle, fails every later read instead of holding an
    /// email less.
    /// </summary>
    [Fact]
    public async Task AReceiverThatMeetsWhatItDoesNotHandle_FailsTheRead()
    {
        var receiver = new SmtpReceiver();

        using (var client = new TcpClient(receiver.Host, receiver.Port))
        using (var reader = new StreamReader(client.GetStream()))
        {
            (await reader.ReadLineAsync()).Should().StartWith("220");
            await client.GetStream().WriteAsync("STARTTLS\r\n"u8.ToArray());
            (await reader.ReadLineAsync()).Should().StartWith("503");
        }

        receiver.Invoking(broken => broken.Emails)
            .Should().Throw<InvalidOperationException>().WithMessage("*STARTTLS*");
        await receiver.Awaiting(broken => broken.DisposeAsync().AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
    }

    /// <summary>
    /// A member who registered in French, is welcomed in French, whatever language they become a
    /// trainer in.
    /// </summary>
    /// <remarks>
    /// The welcome reads the language the account recorded, as every other notice does, rather
    /// than the culture of the request that made the trainer (ADR 0158).
    /// </remarks>
    [Fact]
    public async Task TheWelcome_IsWrittenInTheLanguageTheAccountRecorded()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.AcceptLanguage.Clear();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await AuthHelper.BecomeTrainerAsync(client, request);

        var text = await Mailbox.WaitForEmailAsync(Factory, request.Email, "Bienvenue à bord !");

        text.Should().Contain(
            $"{request.Firstname} {request.Lastname}",
            "the language changed, never the recipient");
    }

    /// <summary>
    /// Changing the contact email, warns the address that lost it.
    /// </summary>
    [Fact]
    public async Task ChangingTheContactEmail_WarnsTheAddressThatLostIt()
    {
        // Signed in by hand rather than through the one-call helper, because this test needs to
        // keep the original address: it is the recipient the warning must go to.
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();
        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await AuthHelper.BecomeTrainerAsync(client, request);

        var newAddress = $"changed-{request.Username}@example.com";
        var entityTag = await client.GetETagAsync("/Trainer/me");
        var response = await client.PutWithIfMatchAsync("/Trainer/me", new EditTrainerHttpRequest
        {
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            ContactEmail = newAddress
        }, entityTag);
        response.EnsureSuccessStatusCode();

        var text = await Mailbox.WaitForEmailAsync(
            Factory, request.Email, "Your contact email address was changed");

        text.Should().Contain(
            newAddress,
            "the warning tells the previous owner where their profile now points");
    }

    /// <summary>
    /// A refused participant is given the way to write to the trainer while that trainer has a public
    /// page, in the notice and in My enrollments. Once nothing of theirs is on offer, a refusal is
    /// announced without it, and an earlier one no longer names the trainer (ENR-107, ADR 0208).
    /// </summary>
    [Fact]
    public async Task ARefusal_GivesTheWayToWriteToTheTrainer_OnlyWhileTheyHaveAPublicPage()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainerId = (await trainer.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var sessionId = await APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("trainingId").GetGuid();
        var first = await AParticipantOfAsync(sessionId);
        var second = await AParticipantOfAsync(sessionId);
        var anonymous = Factory.CreateClient();
        (await WaitForProfileStatusAsync(anonymous, trainerId, HttpStatusCode.OK)).Should().Be(HttpStatusCode.OK);

        await RefuseAsync(trainer, sessionId, first.EnrollmentId);

        (await Mailbox.WaitForEmailAsync(Factory, first.Address, "Your enrollment was refused"))
            .Should().Contain($"/catalog/trainers/{trainerId}");
        foreach (var refused in await BothReadsAsync(first))
        {
            refused.GetProperty("refusedByTrainerId").GetGuid().Should().Be(trainerId);
        }

        (await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WaitForProfileStatusAsync(anonymous, trainerId, HttpStatusCode.NotFound)).Should().Be(HttpStatusCode.NotFound);

        // Unpublishing also keeps the session for its participants, in a consumer of its own. This
        // notice is committed with it, so waiting for it keeps the refusal below off that write's version.
        await Mailbox.WaitForEmailAsync(Factory, second.Address, "Your TrainingHub session remains on schedule");

        await RefuseAsync(trainer, sessionId, second.EnrollmentId);

        (await Mailbox.WaitForEmailAsync(Factory, second.Address, "Your enrollment was refused"))
            .Should().Contain("The trainer refused your enrollment in “A training to enroll in”.")
            .And.Contain("full refund")
            .And.NotContain("/catalog/trainers/", "the page it would link to is not found")
            .And.NotContain("write to the trainer");
        foreach (var refused in (JsonElement[])[.. await BothReadsAsync(first), .. await BothReadsAsync(second)])
        {
            refused.GetProperty("status").GetString().Should().Be("Refused");
            refused.GetProperty("fullRefundDue").GetDecimal().Should().Be(544.50m);
            (refused.TryGetProperty("refusedByTrainerId", out var named) && named.ValueKind != JsonValueKind.Null)
                .Should().BeFalse("the trainer has no public page to write to them through");
        }
    }

    private async Task<(HttpClient Client, string Address, Guid EnrollmentId)> AParticipantOfAsync(Guid sessionId)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();
        await AuthHelper.MarkEmailVerifiedAsync(Factory, request.Username);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await AuthHelper.LoginAsync(client, request.Username, request.Password));
        var enrolled = await EnrollAsync(client, sessionId, "Onsite");
        enrolled.StatusCode.Should().Be(HttpStatusCode.Created);

        return (client, request.Email, await enrolled.Content.ReadFromJsonAsync<Guid>());
    }

    private static async Task RefuseAsync(HttpClient trainer, Guid sessionId, Guid enrollmentId)
        => (await trainer.PostAsJsonAsync(
                $"/TrainingSession/{sessionId}/enrollments/{enrollmentId}/refuse", new { motive = "ArrivesLate" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

    // The enrollment as its participant reads it alone, then in the page of theirs, which holds it alone.
    private static async Task<JsonElement[]> BothReadsAsync((HttpClient Client, string Address, Guid EnrollmentId) participant)
        =>
        [
            await participant.Client.GetFromJsonAsync<JsonElement>($"/Enrollment/{participant.EnrollmentId}"),
            (await participant.Client.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
                .GetProperty("items").EnumerateArray().Should().ContainSingle().Which
        ];
}
