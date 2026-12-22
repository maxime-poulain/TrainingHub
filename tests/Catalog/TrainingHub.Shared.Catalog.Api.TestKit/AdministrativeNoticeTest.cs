using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The notices a sanction produces, end to end and on both hosts (ADR 0056).
/// </summary>
/// <remarks>
/// What the unit tests cannot prove is exactly what this chain is made of: an administrative
/// endpoint commits a state change, a domain event becomes an outbox row inside that transaction,
/// a background worker picks it up after the commit, a consumer looks the trainer's account up
/// across two databases, and MailKit puts a message on the wire. Every one of those is real here.
/// <para>
/// The address is the fact worth the most. Every trainer below moves their published contact
/// address somewhere else before the sanction lands, so an implementation reading
/// <c>Trainer.ContactEmail</c> would send to a mailbox nobody is watching — and would pass every
/// test that did not bother to make the two differ.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class AdministrativeNoticeTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource, IMailboxSource
{
    /// <summary>
    /// Suspending a trainer, sends the reason to the account rather than to the contact address.
    /// </summary>
    [Fact]
    public async Task SuspendingATrainer_SendsTheReason_ToTheAccountRatherThanTheContactAddress()
    {
        var trainer = await RegisterTrainerAsync();
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
            $"/Administration/trainers/{trainer.Id}/suspend",
            new SuspendTrainerHttpRequest { Reason = "Repeated breaches of the content policy." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var text = await Mailbox.WaitForEmailAsync(
            Factory, trainer.AccountAddress, "Your trainer account has been suspended");

        text.Should().Contain(
            "Repeated breaches of the content policy.",
            "a sanction the product never explains is one the trainer discovers by failing to do something");

        text.Should().NotContain(
            trainer.ContactAddress,
            "the notice is addressed to the person who signs in, not to the address their profile publishes");
    }

    /// <summary>
    /// Reinstating a trainer, tells the same account the sanction is over.
    /// </summary>
    /// <remarks>
    /// The half a lifting needs and the half that is easiest to leave out: a trainer told they were
    /// sanctioned and never told it ended finds out by trying something and seeing it work.
    /// </remarks>
    [Fact]
    public async Task ReinstatingATrainer_TellsTheSameAccount_TheSanctionIsOver()
    {
        var trainer = await RegisterTrainerAsync();
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
            $"/Administration/trainers/{trainer.Id}/suspend",
            new SuspendTrainerHttpRequest { Reason = "Under review." }))
            .EnsureSuccessStatusCode();

        (await administrator.PostAsync($"/Administration/trainers/{trainer.Id}/reinstate", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        await Mailbox.WaitForEmailAsync(
            Factory, trainer.AccountAddress, "Your trainer account has been reinstated");
    }

    /// <summary>
    /// Withholding a training, names it and its reason to its owner.
    /// </summary>
    [Fact]
    public async Task WithholdingATraining_NamesItAndItsReason_ToItsOwner()
    {
        var trainer = await RegisterTrainerAsync();
        var title = $"Advanced domain modeling {Guid.NewGuid():N}";
        var trainingId = await CreateTrainingAsync(trainer.Client, title);

        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
            $"/Administration/trainings/{trainingId}/withhold",
            new WithholdTrainingHttpRequest { Reason = "Reported for misleading claims." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var text = await Mailbox.WaitForEmailAsync(
            Factory, trainer.AccountAddress, "One of your trainings has been withheld");

        text.Should().Contain(title, "an owner with several trainings has to be told which one");
        text.Should().Contain("Reported for misleading claims.");
    }

    /// <summary>
    /// Releasing a training, notifies nobody.
    /// </summary>
    /// <remarks>
    /// The executable half of ADR 0052's asymmetry, and the only one there is: withholding earns a
    /// fact because consumers wait on it, releasing earns none because the training lands where it
    /// was not indexed and nobody was listening. Everything else in this suite would still pass if
    /// a release quietly published a fact of its own.
    /// <para>
    /// It costs the full delivery budget, spent once, because a message that has not arrived yet
    /// and one that never will look identical at every earlier instant.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task ReleasingATraining_NotifiesNobody()
    {
        var trainer = await RegisterTrainerAsync();
        var trainingId = await CreateTrainingAsync(trainer.Client, $"A training {Guid.NewGuid():N}");

        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
            $"/Administration/trainings/{trainingId}/withhold",
            new WithholdTrainingHttpRequest { Reason = "Taken down for this proof." }))
            .EnsureSuccessStatusCode();

        // Waited for first, so the release below is not racing a delivery that was already owed.
        await Mailbox.WaitForEmailAsync(
            Factory, trainer.AccountAddress, "One of your trainings has been withheld");

        (await administrator.PostAsync($"/Administration/trainings/{trainingId}/release", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Mailbox.NothingEverArrivesAsync(
            Factory, trainer.AccountAddress, "One of your trainings has been released"))
            .Should().BeTrue("a release has no consumer, so it commits no fact and sends no message");
    }

    /// <summary>
    /// Withholding a training, tells the participants of its session that it continues, and never why.
    /// </summary>
    /// <remarks>
    /// The participant's side of a withholding, end to end (ADR 0187). The Catalog commits the
    /// withholding; Scheduling keeps the session for its participants from the delivered fact and
    /// stages the notice in its own outbox; the participant receives the reassurance an
    /// unpublication earns (NOT-12). Their own read says that the training is withheld from the
    /// instant it is, and the reason written to its owner reaches neither the message nor the read.
    /// A release takes the word away and leaves the training off the offer, where its owner
    /// publishes it again.
    /// </remarks>
    [Fact]
    public async Task WithholdingATraining_TellsItsParticipantsThatTheirSessionContinues_AndNeverWhy()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await SessionJourneys.APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("trainingId").GetGuid();
        var (member, memberAddress) = await RegisterMemberAsync();
        var enrolled = await SessionJourneys.EnrollAsync(member, sessionId, "Onsite");
        enrolled.StatusCode.Should().Be(HttpStatusCode.Created);
        var enrollmentId = await enrolled.Content.ReadFromJsonAsync<Guid>();
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
            $"/Administration/trainings/{trainingId}/withhold",
            new WithholdTrainingHttpRequest { Reason = "Reported for misleading claims." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var read = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        foreach (var enrollment in new[] { read, listed })
        {
            var session = enrollment.GetProperty("session");
            session.GetProperty("trainingIsWithheld").GetBoolean().Should().BeTrue();
            session.GetProperty("trainingIsOnOffer").GetBoolean().Should().BeFalse();
            session.GetProperty("trainingTitle").GetString().Should().Be("A training to enroll in");
            enrollment.GetProperty("status").GetString().Should().Be("Confirmed");
            enrollment.GetRawText().Should().NotContain("misleading", "the reason is its owner's to read (ADR 0052)");
        }

        var text = await Mailbox.WaitForEmailAsync(Factory, memberAddress, "Your TrainingHub session remains on schedule");

        text.Should().Contain("A training to enroll in").And.Contain("is still valid");
        text.Should().NotContain("misleading", "a participant is never told why a training left the catalog")
            .And.NotContain("withheld");
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("keptForItsParticipants").GetBoolean().Should().BeTrue();
        (await member.GetAsync($"/Enrollment/prerequisites/{sessionId}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound, "nobody can take a seat there, and the training left the offer (ENR-90)");

        (await administrator.PostAsync($"/Administration/trainings/{trainingId}/release", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var released = (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("session");
        released.GetProperty("trainingIsWithheld").GetBoolean().Should().BeFalse();
        released.GetProperty("trainingIsOnOffer").GetBoolean()
            .Should().BeFalse("a released training is its owner's to publish again (ADR 0052)");
    }

    /// <summary>
    /// Canceling a session whose training left the catalog, sends its participants to the catalog
    /// rather than to a page that no longer answers.
    /// </summary>
    /// <remarks>
    /// The trainer unpublishes the training, the session goes on for its participants, and its
    /// trainer calls it off later for a reason of their own. The title is still known and the cause
    /// says nothing of the training, so only the Catalog can tell that its page is gone (NOT-18).
    /// </remarks>
    [Fact]
    public async Task CancelingASession_WhoseTrainingLeftTheCatalog_LinksItsParticipantsToTheCatalog()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await SessionJourneys.APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("trainingId").GetGuid();
        var (member, memberAddress) = await RegisterMemberAsync();
        (await SessionJourneys.EnrollAsync(member, sessionId, "Remote")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        // Waited for first, so the cancellation below is that of a session kept for its participants.
        await Mailbox.WaitForEmailAsync(Factory, memberAddress, "Your TrainingHub session remains on schedule");

        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var day = SessionJourneys.PlanningDay.ToString("D", CultureInfo.GetCultureInfo("en"));
        var text = await Mailbox.WaitForEmailAsync(
            Factory, memberAddress, $"Session of “A training to enroll in” on {day} canceled");
        text.Should().Contain("Other trainings may be waiting for you in the catalog: ")
            .And.NotContain(trainingId.ToString(), "the training's page answers nobody once it left the catalog");
    }

    /// <summary>
    /// Suspending a russian speaking trainer, writes to them in russian.
    /// </summary>
    /// <remarks>
    /// ADR 0091's whole decision in one fact, and the one no unit test can reach: the trainer
    /// registered in Russian, the administrator who suspends them is served in English, and the
    /// notice crosses a real outbox to a real SMTP server before anybody reads it. The language
    /// that survives that trip is the recipient's, because it was read from the account beside the
    /// address rather than carried from the request that caused the sanction.
    /// <para>
    /// The subject is the assertion, as everywhere in this suite: it is stable per language by
    /// design, which is what makes it the thing a mailbox is searched by.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task SuspendingARussianSpeakingTrainer_WritesToThemInRussian()
    {
        var trainer = await RegisterTrainerAsync("ru");
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
            $"/Administration/trainers/{trainer.Id}/suspend",
            new SuspendTrainerHttpRequest { Reason = "Repeated breaches of the content policy." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var text = await Mailbox.WaitForEmailAsync(
            Factory,
            trainer.AccountAddress,
            "Ваша учетная запись преподавателя приостановлена");

        text.Should().Contain(
            "Repeated breaches of the content policy.",
            "the administrator's own words are quoted as written — only the notice around them is " +
            "translated");
    }

    /// <summary>
    /// A trainer whose account address and published contact address are deliberately different.
    /// </summary>
    /// <param name="Id">The trainer's identifier.</param>
    /// <param name="AccountAddress">The address the account signs in with — where notices go.</param>
    /// <param name="ContactAddress">The address the profile publishes — where they must not.</param>
    /// <param name="Client">A client authenticated as this trainer.</param>
    private sealed record RegisteredTrainer(
        Guid Id, string AccountAddress, string ContactAddress, HttpClient Client);

    /// <param name="language">
    /// The language this trainer registers in, which is the language their account is written to
    /// in from then on (ADR 0091). English by default, which is what every other fact here wants.
    /// </param>
    private async Task<RegisteredTrainer> RegisterTrainerAsync(string language = "en")
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        // Verified like every caller that is not about the verification, so the create door
        // admits the trainings the notices are about (ADR 0090).
        await AuthHelper.MarkEmailVerifiedAsync(Factory, request.Username);

        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        await AuthHelper.BecomeTrainerAsync(client, request);

        // The whole point of the fixture: registration makes the two addresses equal, and this
        // moves them apart so that reading the wrong one is observable.
        var contactAddress = $"published-{request.Username}@example.com";
        var entityTag = await client.GetETagAsync("/Trainer/me");
        (await client.PutWithIfMatchAsync("/Trainer/me", new EditTrainerHttpRequest
        {
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            ContactEmail = contactAddress
        }, entityTag)).EnsureSuccessStatusCode();

        var profile = await client.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me");

        return new RegisteredTrainer(profile!.Id, request.Email, contactAddress, client);
    }

    // A verified member who offers nothing, registered in English, whose account address the
    // proof can watch.
    private async Task<(HttpClient Client, string AccountAddress)> RegisterMemberAsync()
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");

        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();
        await AuthHelper.MarkEmailVerifiedAsync(Factory, request.Username);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await AuthHelper.LoginAsync(client, request.Username, request.Password));

        return (client, request.Email);
    }

    private static async Task<Guid> CreateTrainingAsync(HttpClient client, string title)
    {
        var created = await client.PostAsJsonAsync("/Training", TrainingRequests.Valid(title));
        created.EnsureSuccessStatusCode();

        return await created.Content.ReadFromJsonAsync<Guid>();
    }
}
