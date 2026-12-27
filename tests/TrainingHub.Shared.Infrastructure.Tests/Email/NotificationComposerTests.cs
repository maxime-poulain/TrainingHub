using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Infrastructure.Email;
using TrainingHub.Translations;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Email;

/// <summary>
/// Behavior covered for the presenter that turns a language and a handful of facts into the
/// notices this application sends (ADR 0090, ADR 0091).
/// </summary>
/// <remarks>
/// Through the real localizer over the real resource files, because the property under test is
/// the wiring itself: that the family resolves, that the language parameter — not the test
/// runner's culture — picks the words, and that the worker's thread comes back speaking whatever
/// it spoke before. A substituted localizer would prove string concatenation and nothing else.
/// </remarks>
public sealed class NotificationComposerTests
{
    private const string Username = "grace.hopper";
    private const string Link = "https://web.test/verify-email?token=the-minted-token";
    private const string Recipient = "Grace Hopper";

    private readonly NotificationComposer _sut = new(
        new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .BuildServiceProvider()
            .GetRequiredService<IStringLocalizer<NotificationResources>>(),
        Options.Create(new PublicSiteOptions { BaseAddress = "https://web.test/" }));

    private static readonly Guid TrainingId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    /// <summary>Both starts reflect the clock in Brussels even across a daylight saving transition.</summary>
    [Theory]
    [InlineData("fr", "ne vous déplacez pas", "09:00", "10:00")]
    [InlineData("ru", "не приезжайте", "09:00", "10:00")]
    [InlineData(null, "Do not travel", "9:00", "10:00")]
    public void RescheduleText_UsesTheRecipientsLanguageAndBrusselsTime(
        string? language, string action, string original, string updated)
    {
        var first = new DateTimeOffset(2027, 3, 26, 8, 0, 0, TimeSpan.Zero);

        var text = _sut.RescheduleText(language, first, first.AddDays(3));

        text.Should().Contain(action).And.Contain(original).And.Contain(updated);
    }

    /// <summary>
    /// NOT-52. Every step of a class changing hands has its own words in each language, and only what its reader
    /// has to act on, a question or a class given up, links to the page where they do it.
    /// </summary>
    [Theory]
    [InlineData("en", "Can you give this class back to its trainer? Without a reply, you keep it.",
        "The replacement is no longer needed. You do not have to reply.")]
    [InlineData("fr", "Pouvez-vous rendre ce cours à son formateur ? Sans réponse, vous le gardez.",
        "Le remplacement n’est plus nécessaire. Vous n’avez plus à répondre.")]
    [InlineData("ru", "Можете вернуть это занятие его преподавателю? Без ответа оно остаётся за вами.",
        "Замена больше не нужна. Отвечать не требуется.")]
    public void TrainerReplacement_SaysWhatChanged_AndLinksOnlyAQuestion(string language, string question, string noLongerNeeded)
    {
        string[] outcomes =
        [
            "Pending", "Accepted", "Declined", "Unavailable", "Expired", "Postponed", "Withdrawn", "TakenBack", "ReturnRequested",
            "ReturnAccepted", "ReturnDeclined", "ReturnExpired", "ReturnUnavailable", "ReturnWithdrawn", "GivenUp"
        ];

        var notices = outcomes.ToDictionary(outcome => outcome,
            outcome => _sut.TrainerReplacement(language, Recipient, "Introduction to .NET", outcome, SessionStart));

        notices.Values.Select(notice => notice.Subject).Should().OnlyHaveUniqueItems()
            .And.NotContain(subject => subject.StartsWith("Replacement", StringComparison.Ordinal) && !subject.Contains(' '));
        notices["ReturnRequested"].Subject.Should().Be(question);
        notices["Withdrawn"].Subject.Should().Be(noLongerNeeded);
        notices.Where(notice => notice.Value.Body.Contains("https://web.test/replacements", StringComparison.Ordinal))
            .Select(notice => notice.Key).Should().Equal("Pending", "ReturnRequested", "GivenUp");
    }

    /// <summary>
    /// The trainer whose colleague gave a class up reads which one, what they can do and what happens otherwise,
    /// with the page where they do it.
    /// </summary>
    [Theory]
    [InlineData("en", "Your colleague can no longer teach this class. It needs a replacement again.",
        "Ask another colleague, or take back the absence if you can teach the class. If nobody covers it before it starts, it will be postponed.")]
    [InlineData("fr", "Votre collègue ne peut plus assurer ce cours. Il faut à nouveau un remplaçant.",
        "Demandez à un autre collègue, ou retirez l’absence si vous pouvez assurer le cours. Si personne ne l’assure avant son début, il sera reporté.")]
    [InlineData("ru", "Ваш коллега больше не может провести это занятие. Снова требуется замена.",
        "Пригласите другого коллегу или отзовите сообщение об отсутствии, если можете провести занятие сами. Если до начала замены не будет, занятие перенесут.")]
    public void AClassGivenUp_TellsItsTrainerWhatToDo(string language, string subject, string next)
    {
        var notice = _sut.TrainerReplacement(language, Recipient, "Introduction to .NET", "GivenUp", SessionStart);
        var takenBack = _sut.TrainerReplacement(language, Recipient, "Introduction to .NET", "TakenBack", SessionStart);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain("Introduction to .NET").And.Contain(subject).And.Contain(next)
            .And.Contain("https://web.test/replacements");
        takenBack.Body.Should().NotContain(next);
    }

    /// <summary>
    /// NOT-54. The colleague reads in their language which class is off, that no date is set and that they are free.
    /// Only somebody who was asked to give the class back reads that they need not answer.
    /// </summary>
    [Theory]
    [InlineData("en", "The class you agreed to teach is postponed", "No new date is set yet. Your time is free", "You no longer need to reply")]
    [InlineData("fr", "Le cours que vous aviez accepté d’assurer est reporté", "Aucune nouvelle date n’est encore fixée. Votre créneau est de nouveau libre", "Vous n’avez plus à répondre")]
    [InlineData("ru", "Занятие, которое вы согласились провести, перенесено", "Новая дата пока не назначена. Это время у вас снова свободно", "Отвечать на запрос")]
    public void AHeldClassPostponed_FreesTheColleague(string language, string subject, string body, string answer)
    {
        var notice = _sut.HeldClassPostponed(language, Recipient, "Introduction to .NET", SessionStart, wasAskedBack: false);
        var asked = _sut.HeldClassPostponed(language, Recipient, title: null, SessionStart, wasAskedBack: true);
        var toItsTrainer = _sut.TrainerReplacement(language, Recipient, "Introduction to .NET", "Postponed", SessionStart);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain(Recipient).And.Contain("Introduction to .NET").And.Contain(body).And.NotContain(answer)
            .And.NotContain("https://");
        asked.Body.Should().Contain(body).And.Contain(answer);
        toItsTrainer.Body.Should().NotContain(body);
    }

    /// <summary>
    /// NOT-55. The colleague reads in their language that the session is canceled, which of their classes are off in
    /// Brussels time and that they are free. Only somebody who was asked to give a class back reads that they need not
    /// answer, here or in the notice of one canceled class.
    /// </summary>
    [Theory]
    [InlineData("en", "A session you agreed to teach in is canceled", "Your time is free, and you do not have to come or connect.", "You no longer need to reply")]
    [InlineData("fr", "Une session où vous aviez accepté de donner cours est annulée", "vous n’avez pas à venir ni à vous connecter.", "Vous n’avez plus à répondre")]
    [InlineData("ru", "Сессия, в которой вы согласились вести занятия, отменена", "приезжать и подключаться не нужно.", "Отвечать на запрос")]
    public void ACanceledSession_FreesTheColleagueOfEachClass(string language, string subject, string free, string answer)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var first = new DateTimeOffset(2027, 3, 26, 8, 0, 0, TimeSpan.Zero);
        var second = new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero);

        var notice = _sut.HeldClassesCanceled(language, Recipient, "Introduction to .NET", [first, second], wasAskedBack: false);
        var asked = _sut.HeldClassesCanceled(language, Recipient, title: null, [first], wasAskedBack: true);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain(Recipient).And.Contain("Introduction to .NET").And.Contain(free).And.NotContain(answer);
        var paragraphs = notice.Body.Split("\n\n");
        paragraphs[2].Should().Contain(Brussels(26, 9, "D")).And.Contain(Brussels(26, 9, "t"));
        paragraphs[3].Should().Contain(Brussels(29, 10, "D")).And.Contain(Brussels(29, 10, "t"));
        asked.Body.Should().Contain(answer).And.Contain(Brussels(26, 9, "D")).And.NotContain(Brussels(29, 10, "D")).And.NotContain("{0}");
        _sut.OccurrenceCanceledForItsTrainer(language, Recipient, null, first, "Other", wasAskedBack: true).Body.Should().Contain(answer);
        _sut.OccurrenceCanceledForItsTrainer(language, Recipient, null, first, "Other", wasAskedBack: false).Body.Should().NotContain(answer);

        string Brussels(int day, int hour, string format)
            => new DateTime(2027, 3, day, hour, 0, 0, DateTimeKind.Unspecified).ToString(format, culture);
    }

    /// <summary>An undated postponement identifies the original Brussels start and tells the reader what to do.</summary>
    [Theory]
    [InlineData("en", "Your TrainingHub class has been postponed",
        "Do not travel to the venue or join online at that time. A new date has not been set yet.",
        "Do not travel or connect. New date pending.")]
    [InlineData("fr", "Votre séance TrainingHub est reportée",
        "Ne vous déplacez pas et ne vous connectez pas à cette heure. La nouvelle date reste à fixer.",
        "Ne vous déplacez pas et ne vous connectez pas. Nouvelle date à fixer.")]
    [InlineData("ru", "Ваше занятие в TrainingHub переносится",
        "В это время не приезжайте и не подключайтесь к занятию. Новая дата пока не назначена.",
        "Не приезжайте и не подключайтесь. Новая дата пока не назначена.")]
    public void Postponement_UsesTheOriginalBrusselsStartInBothChannels(
        string language, string subject, string emailInstructions, string textInstructions)
    {
        const string title = "Introduction to .NET";
        var startsAt = new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero);
        var brussels = new DateTime(2027, 3, 29, 10, 0, 0, DateTimeKind.Unspecified)
            .ToString("g", CultureInfo.GetCultureInfo(language));

        var notice = _sut.OccurrencePostponed(language, Recipient, title, startsAt);
        var text = _sut.OccurrencePostponedText(language, title, startsAt);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain(Recipient).And.Contain(title).And.Contain(brussels).And.Contain(emailInstructions);
        text.Should().Contain(title).And.Contain(brussels).And.Contain(textInstructions).And.NotContain(Recipient);
    }

    /// <summary>A missing training title or language cannot hide a travel warning.</summary>
    [Fact]
    public void Postponement_WithoutATitleOrLanguage_StillWarnsInEnglish()
    {
        var startsAt = new DateTimeOffset(2027, 3, 26, 8, 0, 0, TimeSpan.Zero);
        var notice = _sut.OccurrencePostponed(null, Recipient, null, startsAt);
        var text = _sut.OccurrencePostponedText(null, " ", startsAt);

        notice.Body.Should().Contain("Your class scheduled for").And.Contain("9:00")
            .And.Contain("A new date has not been set yet.");
        text.Should().Contain("Your class scheduled for").And.Contain("9:00").And.Contain("New date pending.");
    }

    /// <summary>
    /// NOT-36. A class called off reads apart from a postponed one: it is not replaced, the other
    /// classes go on and its share of the price is owed, unless the session is free (FIN-02).
    /// </summary>
    [Theory]
    [InlineData("en", "One class of your training session is canceled", "will not be replaced", "Your enrollment and your other classes are unchanged.", "is owed to you")]
    [InlineData("fr", "Une séance de votre session de formation est annulée", "ne sera pas remplacée", "Votre inscription et vos autres séances restent inchangées.", "vous est due")]
    [InlineData("ru", "Одно занятие вашей учебной сессии отменено", "Замены не будет", "Ваша запись и остальные занятия остаются в силе.", "Вам полагается возврат")]
    public void ACanceledClass_SaysWhatGoesOnAndWhatIsOwed(
        string language, string subject, string final, string enrollment, string refund)
    {
        var startsAt = new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero);
        var day = new DateTime(2027, 3, 29, 10, 0, 0, DateTimeKind.Unspecified).ToString("D", CultureInfo.GetCultureInfo(language));

        var notice = _sut.OccurrenceCanceled(language, Recipient, "Introduction to .NET", startsAt, "VenueUnavailable", seatHasAPrice: true);
        var free = _sut.OccurrenceCanceled(language, Recipient, "Introduction to .NET", startsAt, "VenueUnavailable", seatHasAPrice: false);
        var text = _sut.OccurrenceCanceledText(language, null, startsAt);
        var trainer = _sut.OccurrenceCanceledForItsTrainer(language, Recipient, null, startsAt, "Other", wasAskedBack: false);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain(Recipient).And.Contain("Introduction to .NET").And.Contain(day)
            .And.Contain(final).And.Contain(enrollment).And.Contain(refund);
        free.Body.Should().Contain(final).And.Contain(enrollment).And.NotContain(refund);
        text.Should().Contain(day).And.Contain(final).And.NotContain(Recipient);
        trainer.Body.Should().Contain(Recipient).And.Contain(day).And.NotContain(refund);
        new[] { "TrainerUnavailable", "VenueUnavailable", "InsufficientDemand", "Other" }
            .Select(cause => _sut.OccurrenceCanceled(language, Recipient, null, startsAt, cause, seatHasAPrice: true).Body)
            .Should().OnlyHaveUniqueItems("each cause has its own sentence");
    }

    /// <summary>
    /// NOT-30. A move gives the day, both hours and the whole new address, says what stays, and offers
    /// the remote room only where there is one.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("ru")]
    public void AMovedClass_GivesItsNewAddress(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var startsAt = new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero);
        var brussels = new DateTime(2027, 3, 29, 10, 0, 0, DateTimeKind.Unspecified);
        var moved = new MovedClassNotice(new NoticeSchedule(startsAt, startsAt.AddHours(3)),
            new AccessNotice("Annex", "Rue Haute 3", "1000", "Brussels", "Ring twice.", null, null));

        var hybrid = _sut.OccurrenceVenueChanged(language, Recipient, "Introduction to .NET", moved, true, "15 min");
        var onsite = _sut.OccurrenceVenueChanged(language, Recipient, null, moved, false, null);
        var trainer = _sut.OccurrenceVenueChangedForItsTrainer(language, Recipient, "Introduction to .NET", moved, false);
        var enrolled = _sut.EnrollmentConfirmed(language, Recipient, new SeatNotice("C#", startsAt, "Onsite", 3, 12), null, [moved]);

        foreach (var notice in new[] { hybrid, onsite, trainer })
        {
            notice.Subject.Should().Contain(brussels.ToString("D", culture));
            notice.Body.Should().Contain(Recipient).And.Contain(brussels.ToString("t", culture))
                .And.Contain(brussels.AddHours(3).ToString("t", culture)).And.Contain("Annex").And.Contain("Rue Haute 3")
                .And.Contain("1000").And.Contain("Ring twice.");
        }

        hybrid.Body.Should().Contain("15 min").And.Contain("Introduction to .NET");
        onsite.Body.Length.Should().BeLessThan(hybrid.Body.Length);
        enrolled.Body.Should().Contain("Rue Haute 3").And.Contain(brussels.ToString("D", culture));
    }

    /// <summary>NOT-45, NOT-46. A trainer with requests to check is told where to look, and no need is named.</summary>
    /// <param name="language">The trainer's language.</param>
    /// <param name="attention">The start of the sentence.</param>
    /// <param name="needs">The needs a participant may choose, in words.</param>
    [Theory]
    [InlineData("en", "Participants asked for accommodations before this change.",
        new[] { "step-free", "seating", "captions", "large print", "breaks" })]
    [InlineData("fr", "Des participants avaient demandé des aménagements avant ce changement.",
        new[] { "sans marche", "place assise", "sous-titres", "gros caractères", "pauses" })]
    [InlineData("ru", "До этого изменения участники попросили об особых условиях.",
        new[] { "без ступенек", "сидения", "субтитры", "шрифт", "перерывы" })]
    public void AMovedClass_WithRequestsToCheck_SaysSoWithoutNamingANeed(string language, string attention, string[] needs)
    {
        var startsAt = new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero);
        var moved = new MovedClassNotice(new NoticeSchedule(startsAt, startsAt.AddHours(3)),
            new AccessNotice("Annex", "Rue Haute 3", "1000", "Brussels", null, null, null));

        var told = _sut.OccurrenceVenueChangedForItsTrainer(language, Recipient, null, moved, requestsToCheck: true);

        told.Body.Should().Contain(attention);
        _sut.OccurrenceVenueChangedForItsTrainer(language, Recipient, null, moved, requestsToCheck: false).Body
            .Should().NotContain(attention);
        foreach (var need in needs)
        {
            told.Body.Should().NotContainEquivalentOf(need);
        }
    }

    /// <summary>Catalog withdrawal leaves enrollment and the session schedule intact.</summary>
    [Theory]
    [InlineData("en", "Your TrainingHub session remains on schedule",
        "no longer appears in the public catalog", "is still valid. No action is needed.")]
    [InlineData("fr", "Votre session TrainingHub est maintenue",
        "ne figure plus au", "reste valable. Vous n’avez aucune démarche à faire.")]
    [InlineData("ru", "Расписание вашей сессии TrainingHub не изменилось",
        "больше не отображается в открытом каталоге", "остаётся в силе. Вам ничего не нужно делать.")]
    public void SessionMaintained_ReassuresParticipantsWithoutLinkingToTheCatalog(
        string language, string subject, string catalogChange, string enrollment)
    {
        const string title = "Introduction to .NET";
        var startsAt = new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero);
        var brussels = new DateTime(2027, 3, 29, 10, 0, 0, DateTimeKind.Unspecified);
        var culture = CultureInfo.GetCultureInfo(language);

        var notice = _sut.SessionMaintained(language, Recipient, title, startsAt);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain(Recipient).And.Contain(title).And.Contain(catalogChange)
            .And.Contain(brussels.ToString("D", culture)).And.Contain(brussels.ToString("t", culture))
            .And.Contain(enrollment).And.NotContain("https://");
    }

    /// <summary>The session remains identifiable after the training title disappears.</summary>
    [Fact]
    public void SessionMaintained_WhenTheTitleIsMissing_StillIdentifiesTheSession()
    {
        var startsAt = new DateTimeOffset(2027, 3, 26, 8, 0, 0, TimeSpan.Zero);

        var notice = _sut.SessionMaintained(null, Recipient, null, startsAt);

        notice.Body.Should().Contain("Your training no longer appears in the public catalog.")
            .And.Contain("9:00").And.Contain("Brussels time").And.Contain("is still valid.");
    }

    /// <summary>The email thanks the reader for their choice, without claiming they attended.</summary>
    [Theory]
    [InlineData("en", "Your TrainingHub session has ended", "Hello Grace Hopper,",
        "Thank you for choosing TrainingHub for your training.", "Explore other training opportunities at")]
    [InlineData("fr", "Votre session TrainingHub est terminée", "Bonjour Grace Hopper,",
        "Merci d’avoir choisi TrainingHub pour votre formation.", "Découvrez nos autres formations sur")]
    [InlineData("ru", "Ваша сессия TrainingHub завершена", "Здравствуйте, Grace Hopper!",
        "Спасибо, что выбрали TrainingHub для обучения.", "Другие тренинги доступны по ссылке")]
    public void Completion_ThanksWithoutCertifyingAttendance(
        string language, string subject, string greeting, string thanks, string next)
    {
        var notice = _sut.SessionCompleted(language, Recipient, null);

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Be($"{greeting}\n\n{thanks}\n\n{next} https://web.test/catalog");
    }

    /// <summary>
    /// The invitation to the survey sits in the thank-you, with its deadline in Brussels time and the page that asks.
    /// </summary>
    [Theory]
    [InlineData("en", "Your stars and comments may appear on the public pages of the trainer and of the training, without your name. Your answer is accepted before Wednesday, July 14, 2027 at 9:00",
        "Give your opinion here: ")]
    [InlineData("fr", "Vos étoiles et vos commentaires peuvent apparaître sur les pages publiques du formateur et de la formation, sans votre nom. Votre réponse est acceptée avant le mercredi 14 juillet 2027 à 09:00",
        "Donnez votre avis ici : ")]
    [InlineData("ru", "Ваши оценки и комментарии могут появиться на общедоступных страницах преподавателя и тренинга, без вашего имени. Срок ответа: среда, 14 июля 2027",
        "Поделиться мнением можно здесь: ")]
    public void Completion_ForAnInvitedParticipant_AsksForTheirOpinionInTheSameNotice(string language, string deadline, string link)
    {
        var enrollment = Guid.CreateVersion7();
        var closesAt = new DateTimeOffset(2027, 7, 14, 7, 0, 0, TimeSpan.Zero);

        var notice = _sut.SessionCompleted(language, Recipient, new FeedbackNotice(enrollment, closesAt));

        var paragraphs = notice.Body.Replace('\u202f', ' ').Split("\n\n");
        paragraphs.Should().HaveCount(5);
        paragraphs[2].Should().Contain(deadline);
        paragraphs[3].Should().Be($"{link}https://web.test/account/enrollments/{enrollment}/feedback");
    }

    /// <summary>
    /// The reminder of a survey names the training, gives the deadline in Brussels time and links to the page that asks.
    /// </summary>
    [Theory]
    [InlineData("en", "Last day to give your opinion on “Advanced C#”", "You attended “Advanced C#”,",
        "Your answer is accepted before Wednesday, July 14, 2027 at 9:00", "Give your opinion here: ")]
    [InlineData("fr", "Dernier jour pour donner votre avis sur « Advanced C# »", "Vous avez suivi « Advanced C# »",
        "Votre réponse est acceptée avant le mercredi 14 juillet 2027 à 09:00", "Donnez votre avis ici : ")]
    [InlineData("ru", "Последний день, чтобы оставить отзыв о тренинге «Advanced C#»", "Вы посетили тренинг «Advanced C#»,",
        "Срок ответа: среда, 14 июля 2027", "Поделиться мнением можно здесь: ")]
    public void FeedbackReminder_NamesTheTrainingTheDeadlineAndThePage(
        string language, string subject, string attended, string deadline, string link)
    {
        var enrollment = Guid.CreateVersion7();

        var notice = _sut.FeedbackReminder(language, Recipient, "Advanced C#",
            new FeedbackNotice(enrollment, new DateTimeOffset(2027, 7, 14, 7, 0, 0, TimeSpan.Zero)));

        notice.Subject.Should().Be(subject);
        var paragraphs = notice.Body.Replace('\u202f', ' ').Split("\n\n");
        paragraphs.Should().HaveCount(6);
        paragraphs[1].Should().StartWith(attended);
        paragraphs[2].Should().Contain(deadline);
        paragraphs[3].Should().Be($"{link}https://web.test/account/enrollments/{enrollment}/feedback");
    }

    /// <summary>Without its title, the reminder still reads as whole sentences.</summary>
    [Fact]
    public void FeedbackReminder_WithoutATitle_LeavesNoHole()
    {
        var notice = _sut.FeedbackReminder("en", Recipient, null, new FeedbackNotice(Guid.CreateVersion7(), DateTimeOffset.UnixEpoch));

        notice.Subject.Should().Be("Last day to give your opinion on your training");
        notice.Body.Should().Contain("You attended a training with TrainingHub, and we do not have your opinion yet.")
            .And.NotContain("“");
    }

    /// <summary>
    /// NOT-57. The email says which comment was removed and that the whole answer went with it. It never quotes the comment.
    /// </summary>
    [Theory]
    [InlineData("en", true, "Your comment was removed", "your comment about the trainer of “Advanced C#”", "Your whole answer was removed")]
    [InlineData("en", false, "Your comment was removed", "your comment about the training “Advanced C#”", "Your whole answer was removed")]
    [InlineData("fr", true, "Votre commentaire a été retiré", "votre commentaire sur le formateur de « Advanced C# »", "Votre réponse entière a été retirée")]
    [InlineData("fr", false, "Votre commentaire a été retiré", "votre commentaire sur la formation « Advanced C# »", "Votre réponse entière a été retirée")]
    [InlineData("ru", true, "Ваш комментарий удалён", "о преподавателе тренинга «Advanced C#»", "удалён весь ваш ответ")]
    [InlineData("ru", false, "Ваш комментарий удалён", "о тренинге «Advanced C#»", "удалён весь ваш ответ")]
    public void CommentRemoved_SaysWhatWasRemoved(string language, bool aboutTheTrainer, string subject, string removed, string answer)
    {
        var notice = _sut.CommentRemoved(language, Recipient, FirstWarning with { AboutTheTrainer = aboutTheTrainer });

        notice.Subject.Should().Be(subject);
        var paragraphs = ParagraphsOf(notice);
        paragraphs.Should().HaveCount(5);
        paragraphs[1].Should().Contain(removed);
        paragraphs[2].Should().Contain(answer);
    }

    /// <summary>
    /// AC-NOT-60. A warning says how many count and when this one ends. The third says that stars and comments are suspended
    /// and until when. A removal during the suspension says that it adds nothing. Every end is in Brussels time.
    /// </summary>
    [Theory]
    [InlineData("en", 2, true, false, "Your active warnings: 2 of 3. This one stops counting on Sunday, May 2, 2027 at 12:00 PM, Brussels time.")]
    [InlineData("en", 3, true, true, "3 of your warnings are now active. You can give no stars and write no comments until Sunday, May 2, 2027 at 12:00 PM, Brussels time.")]
    [InlineData("en", 3, false, true, "gives you no new warning, because your right to answer surveys is already suspended. Its end does not change: you can give stars and write comments again on Sunday, May 2, 2027 at 12:00 PM, Brussels time.")]
    [InlineData("fr", 2, true, false, "Vos avertissements actifs : 2 sur 3. Celui-ci cesse de compter le dimanche 2 mai 2027 à 12:00, heure de Bruxelles.")]
    [InlineData("fr", 3, true, true, "3 de vos avertissements sont maintenant actifs. Vous ne pouvez ni donner d’étoiles ni écrire de commentaire jusqu’au dimanche 2 mai 2027 à 12:00, heure de Bruxelles.")]
    [InlineData("fr", 3, false, true, "ne vous vaut pas de nouvel avertissement, parce que votre droit de répondre aux enquêtes est déjà suspendu. La fin de la suspension ne change pas : vous pourrez de nouveau donner des étoiles et écrire des commentaires le dimanche 2 mai 2027 à 12:00, heure de Bruxelles.")]
    [InlineData("ru", 2, true, false, "Действующих предупреждений: 2 из 3. Это предупреждение перестанет учитываться: воскресенье, 2 мая 2027 г., 12:00 по брюссельскому времени.")]
    [InlineData("ru", 3, true, true, "Действующих предупреждений: 3. Вы не можете ставить звёзды и писать комментарии. Окончание приостановки: воскресенье, 2 мая 2027 г., 12:00 по брюссельскому времени.")]
    [InlineData("ru", 3, false, true, "Окончание приостановки не меняется: вы снова сможете ставить звёзды и писать комментарии воскресенье, 2 мая 2027 г., 12:00 по брюссельскому времени.")]
    public void CommentRemoved_SaysWhatItCosts_AndUntilWhen(string language, int active, bool warned, bool suspended, string cost)
    {
        var notice = _sut.CommentRemoved(language, Recipient, FirstWarning with
        {
            ActiveWarnings = active,
            WarningEndsAt = warned ? WarningEnd : null,
            SuspendedUntil = suspended ? WarningEnd : null
        });

        ParagraphsOf(notice)[3].Should().Contain(cost);
    }

    /// <summary>
    /// AC-NOT-60. An end between two minutes is written as the next one, so nobody is refused at the time they read. An end
    /// in the hour that happens twice says which one is meant.
    /// </summary>
    [Theory]
    [InlineData("2027-05-30T10:00:37Z", "Sunday, May 30, 2027 at 12:01 PM,")]
    [InlineData("2027-05-30T10:00:00Z", "Sunday, May 30, 2027 at 12:00 PM,")]
    [InlineData("2027-05-30T21:59:59.9999999Z", "Monday, May 31, 2027 at 12:00 AM,")]
    [InlineData("2027-10-31T01:30:00Z", "Sunday, October 31, 2027 at 2:30 AM +01:00,")]
    public void CommentRemoved_NeverAnnouncesAnEndTooEarly(string end, string written)
    {
        var instant = DateTimeOffset.Parse(end, CultureInfo.InvariantCulture);

        ParagraphsOf(_sut.CommentRemoved("en", Recipient, FirstWarning with { WarningEndsAt = instant }))[3].Should().Contain(written);
        ParagraphsOf(_sut.CommentRemoved("en", Recipient, FirstWarning with { SuspendedUntil = instant }))[3].Should().Contain(written);
    }

    /// <summary>Once nothing counts any more, a late email says what was removed and announces no end.</summary>
    [Fact]
    public void CommentRemoved_WhenNothingCountsAnyMore_AnnouncesNoEnd()
        => ParagraphsOf(_sut.CommentRemoved("en", Recipient, FirstWarning with { ActiveWarnings = 0, WarningEndsAt = null }))
            .Should().HaveCount(4).And.NotContain(paragraph => paragraph.Contains("Brussels time") || paragraph.Contains("warning"));

    /// <summary>Without its title, the warning still reads as whole sentences.</summary>
    [Theory]
    [InlineData(true, "your comment about a trainer,")]
    [InlineData(false, "your comment about a training,")]
    public void CommentRemoved_WithoutATitle_LeavesNoHole(bool aboutTheTrainer, string removed)
        => _sut.CommentRemoved("en", Recipient, FirstWarning with { Title = null, AboutTheTrainer = aboutTheTrainer }).Body
            .Should().Contain(removed).And.NotContain("“");

    private static readonly DateTimeOffset WarningEnd = new(2027, 5, 2, 10, 0, 0, TimeSpan.Zero);

    private static CommentWarningNotice FirstWarning => new("Advanced C#", true, 1, 3, WarningEnd, null);

    // The spaces some cultures write between a number and its unit read as plain ones here.
    private static string[] ParagraphsOf(Notification notice) => notice.Body.Replace('\u202f', ' ').Replace('\u00a0', ' ').Split("\n\n");

    /// <summary>
    /// Verification link, the default culture, writes the english subject and body around the link.
    /// </summary>
    [Fact]
    public void VerificationLink_TheDefaultCulture_WritesTheEnglishSubjectAndBodyAroundTheLink()
    {
        var notification = _sut.VerificationLink("en", Username, Link);

        notification.Subject.Should().Be(
            "Verify your TrainingHub email address",
            "the subject is stable per language — it is the key the mailbox assertions find a message by");
        notification.Body.Should().Contain($"Hello {Username},");
        notification.Body.Should().Contain(Link);
        notification.Body.Should().Contain(
            "Only the most recent link works",
            "the one behavior the reader must know: asking again kills this link");
    }

    /// <summary>
    /// Verification link, the requested language, answers it whatever the thread speaks.
    /// </summary>
    [Fact]
    public void VerificationLink_TheRequestedLanguage_AnswersItWhateverTheThreadSpeaks()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru");

        try
        {
            var notification = _sut.VerificationLink("fr", Username, Link);

            notification.Subject.Should().Be(
                "Vérifiez votre adresse e-mail TrainingHub",
                "the recipient's language decides the words — the worker's thread was speaking Russian");
            notification.Body.Should().Contain($"Bonjour {Username},");
            notification.Body.Should().Contain(Link);

            CultureInfo.CurrentUICulture.Should().Be(
                CultureInfo.GetCultureInfo("ru"),
                "the worker's thread serves every consumer in turn and must come back unchanged");
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    /// <summary>
    /// Verification link, a language that names nothing, falls back to the default instead of throwing.
    /// </summary>
    [Fact]
    public void VerificationLink_ALanguageThatNamesNothing_FallsBackToTheDefaultInsteadOfThrowing()
    {
        var notification = _sut.VerificationLink("not a culture", Username, Link);

        notification.Subject.Should().Be(
            "Verify your TrainingHub email address",
            "an outbox row is retried for days, and a message would rather arrive in English " +
            "than poison the delivery");
    }

    /// <summary>
    /// Verification link, no language at all, falls back to the default.
    /// </summary>
    /// <remarks>
    /// The silence an account that never chose a language sends down every one of these methods.
    /// The read port passes it through rather than filling it, so this is the one place in the
    /// application where it becomes English (ADR 0091).
    /// </remarks>
    [Fact]
    public void VerificationLink_NoLanguageAtAll_FallsBackToTheDefault()
    {
        var notification = _sut.VerificationLink(null, Username, Link);

        notification.Subject.Should().Be("Verify your TrainingHub email address");
    }

    /// <summary>
    /// Every notice, the three supported languages, answers words of that language.
    /// </summary>
    /// <remarks>
    /// The census: twelve notices times three languages, asserted through the subject alone, because
    /// the subject is what a resource file misses first and what a mailbox is searched by. The
    /// bodies are covered by the four facts above and by the end-to-end fact in the TestKit; what
    /// this holds is that no notice was left composing English for a Russian reader.
    /// </remarks>
    /// <param name="language">The language the recipient reads in.</param>
    /// <param name="welcome">The welcome message's subject in that language.</param>
    /// <param name="suspension">The suspension notice's subject in that language.</param>
    [Theory]
    [InlineData("en", "Welcome aboard!", "Your trainer account has been suspended")]
    [InlineData("fr", "Bienvenue à bord !", "Votre compte de formateur a été suspendu")]
    [InlineData("ru", "Добро пожаловать!", "Ваш аккаунт преподавателя приостановлен")]
    public void EveryNotice_TheThreeSupportedLanguages_AnswersWordsOfThatLanguage(
        string language,
        string welcome,
        string suspension)
    {
        _sut.Welcome(language, Recipient).Subject.Should().Be(welcome);
        _sut.Suspension(language, Recipient, "spam").Subject.Should().Be(suspension);

        var everyNotice = new[]
        {
            _sut.Welcome(language, Recipient),
            _sut.VerificationLink(language, Username, Link),
            _sut.ContactEmailChanged(language, "new@example.org"),
            _sut.AccountErased(language, Username, wasTrainer: true),
            _sut.AccountErased(language, Username, wasTrainer: false),
            _sut.PasswordChanged(language, Username),
            _sut.PasswordResetLink(language, Username, Link, TimeSpan.FromMinutes(15)),
            _sut.Suspension(language, Recipient, "spam"),
            _sut.Reinstatement(language, Recipient),
            _sut.Withholding(language, Recipient, "Domain-Driven Design", "off topic"),
            _sut.ContactMessage(language, Recipient, "Ada Lovelace", "ada@example.org", "Hi!", null),
            _sut.TrainingHandedOver(language, Recipient, "Domain-Driven Design", "Ada Lovelace"),
            _sut.TrainingHandedOver(language, Recipient, "Domain-Driven Design", null),
            _sut.TrainingReceived(language, Recipient, "Domain-Driven Design", "Ada Lovelace"),
            _sut.TrainingReceived(language, Recipient, "Domain-Driven Design", null),
        };

        everyNotice.Should().AllSatisfy(notification =>
        {
            notification.Subject.Should().NotBeNullOrWhiteSpace(
                "a notice with no subject is a resource key nobody declared");
            notification.Subject.Should().NotContain(
                "Subject",
                "a localizer answers the key itself when the family does not declare it");
            notification.Body.Should().NotBeNullOrWhiteSpace();
        });
    }

    /// <summary>
    /// Training handed over and received, name the training and the other trainer, or say
    /// "another trainer" in the reader's language when that account is gone (ADR 0155).
    /// </summary>
    [Fact]
    public void ATransfer_NamesTheTrainingAndTheOtherTrainer_OrNobodyInTheReadersLanguage()
    {
        var handedOver = _sut.TrainingHandedOver("fr", Recipient, "Domain-Driven Design", "Ada Lovelace");
        var received = _sut.TrainingReceived("en", Recipient, "Domain-Driven Design", "Ada Lovelace");
        var unnamed = _sut.TrainingReceived("fr", Recipient, "Domain-Driven Design", null);

        handedOver.Subject.Should().Be("Vous avez cédé « Domain-Driven Design »");
        handedOver.Body.Should().Contain("appartient désormais à Ada Lovelace");
        received.Subject.Should().Be("You received the training “Domain-Driven Design”");
        received.Body.Should().Contain("Ada Lovelace handed you their training “Domain-Driven Design”");
        unnamed.Body.Should().Contain("Un collègue vous a cédé sa formation « Domain-Driven Design »");
    }

    /// <summary>
    /// Password reset link, the announced window, is the one the store stamped.
    /// </summary>
    [Fact]
    public void PasswordResetLink_TheAnnouncedWindow_IsTheOneTheStoreStamped()
    {
        var notification = _sut.PasswordResetLink("en", Username, Link, TimeSpan.FromMinutes(15));

        notification.Body.Should().Contain(
            "works for 15 minutes",
            "the email announces the window the database enforces, or it is a lie (ADR 0084)");
    }

    /// <summary>
    /// Contact message, a training the visitor was reading, names it in both the subject and the body.
    /// </summary>
    [Fact]
    public void ContactMessage_ATrainingTheVisitorWasReading_NamesItInBothTheSubjectAndTheBody()
    {
        var notification = _sut.ContactMessage(
            "en", Recipient, "Ada Lovelace", "ada@example.org", "Is it still open?", "Domain-Driven Design");

        notification.Subject.Should().Contain("Domain-Driven Design");
        notification.Body.Should().Contain("Domain-Driven Design");
        notification.Body.Should().Contain(
            "Is it still open?",
            "what the visitor wrote is theirs and is never translated");
    }

    /// <summary>
    /// Contact message, a visitor writing in another language, keeps their words and translates the rest.
    /// </summary>
    /// <remarks>
    /// The decision ADR 0091 exists for, in one assertion: the trainer reads their own language,
    /// and the message inside it is whatever the visitor typed.
    /// </remarks>
    [Fact]
    public void ContactMessage_AVisitorWritingInAnotherLanguage_KeepsTheirWordsAndTranslatesTheRest()
    {
        var notification = _sut.ContactMessage(
            "ru", Recipient, "Ada Lovelace", "ada@example.org", "Bonjour, une question", null);

        notification.Body.Should().Contain("Здравствуйте, Grace Hopper!");
        notification.Body.Should().Contain("Bonjour, une question");
    }

    /// <summary>
    /// Every notice, however it ends, leaves the thread speaking what it spoke.
    /// </summary>
    /// <remarks>
    /// The <c>finally</c> is the whole point of the pinning: the delivery worker's thread serves
    /// every consumer in turn, and a notice that kept its language would put the next message in
    /// the wrong one.
    /// </remarks>
    [Fact]
    public void EveryNotice_HoweverItEnds_LeavesTheThreadSpeakingWhatItSpoke()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru");

        try
        {
            _sut.Reinstatement("fr", Recipient);
            _sut.AccountErased("en", Username, wasTrainer: false);

            CultureInfo.CurrentUICulture.Should().Be(CultureInfo.GetCultureInfo("ru"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    /// <summary>
    /// The farewell, thanks a trainer for having taught and a member for having learned.
    /// </summary>
    /// <remarks>
    /// A member who never offered a training is told nothing about trainings or a portrait
    /// (ADR 0158).
    /// </remarks>
    /// <param name="language">The language the recipient reads in.</param>
    /// <param name="taught">The words only a trainer's farewell holds.</param>
    /// <param name="learned">The words only a member's farewell holds.</param>
    [Theory]
    [InlineData("en", "taught with us", "learned with us")]
    [InlineData("fr", "enseigné avec nous", "appris avec nous")]
    [InlineData("ru", "преподавали вместе с нами", "учились вместе с нами")]
    public void TheFarewell_SpeaksOfTeachingOnlyToATrainer(string language, string taught, string learned)
    {
        var trainer = _sut.AccountErased(language, Username, wasTrainer: true);
        var member = _sut.AccountErased(language, Username, wasTrainer: false);

        trainer.Body.Should().Contain(taught).And.NotContain(learned);
        member.Body.Should().Contain(learned).And.NotContain(taught);
        member.Subject.Should().Be(trainer.Subject, "the subject says what happened, to whoever it happened");
    }

    // A spring Wednesday, after the clocks moved: 07:00 UTC is 09:00 in Brussels.
    private static readonly DateTimeOffset SessionStart = new(2027, 3, 31, 7, 0, 0, TimeSpan.Zero);

    /// <summary>Keeps the delivery supplement local to the opening, in the reader's language.</summary>
    [Theory]
    [InlineData("en", "Brussels Hall", false, " (Brussels Hall)")]
    [InlineData("en", null, true, " (online)")]
    [InlineData("en", "Brussels Hall", true, " (Brussels Hall / online)")]
    [InlineData("en", null, false, null)]
    [InlineData("fr", "Brussels Hall", false, " (Brussels Hall)")]
    [InlineData("fr", null, true, " (en ligne)")]
    [InlineData("fr", "Brussels Hall", true, " (Brussels Hall / en ligne)")]
    [InlineData("fr", null, false, null)]
    [InlineData("ru", "Brussels Hall", false, " (Brussels Hall)")]
    [InlineData("ru", null, true, " (онлайн)")]
    [InlineData("ru", "Brussels Hall", true, " (Brussels Hall / онлайн)")]
    [InlineData("ru", null, false, null)]
    public void SessionCanceled_DescribesItsDeliveryWhenKnown(
        string language, string? venue, bool online, string? supplement)
    {
        var baseline = _sut.SessionCanceled(language, "Grace", "Advanced C#", TrainingId, SessionStart, "BelowMinimum");
        var delivery = supplement is null ? null : new SessionCancellationDelivery(venue, online);
        var notification = _sut.SessionCanceled(language, "Grace", "Advanced C#", TrainingId, SessionStart, "BelowMinimum", delivery);

        notification.Subject.Should().Be(baseline.Subject);
        if (supplement is null)
        {
            notification.Body.Should().Be(baseline.Body);
            return;
        }

        notification.Body.Should().Contain(supplement);
        notification.Body.Replace(supplement, string.Empty, StringComparison.Ordinal).Should().Be(baseline.Body);
    }

    private static string InBrussels(DateTime local, string format, string language) =>
        local.ToString(format, CultureInfo.GetCultureInfo(language));

    /// <summary>Only the greeting changes when a participant has no first name.</summary>
    [Theory]
    [InlineData("en", "Hello Grace,", "Hello,", "Brussels time")]
    [InlineData("fr", "Bonjour Grace,", "Bonjour,", "heure de Bruxelles")]
    [InlineData("ru", "Здравствуйте, Grace!", "Здравствуйте!", "по брюссельскому времени")]
    public void SessionCanceled_GreetsByFirstNameOrWithoutAName(
        string language, string named, string unnamed, string timeZone)
    {
        var time = InBrussels(new DateTime(2027, 3, 31, 9, 0, 0), "t", language);
        var notice = _sut.SessionCanceled(language, "Grace", "C#", TrainingId, SessionStart, "Other");

        notice.Body.Should().StartWith(named + "\n\n").And.Contain(time).And.Contain(timeZone);
        foreach (var missing in new string?[] { null, string.Empty, " " })
        {
            var generic = _sut.SessionCanceled(language, missing, "C#", TrainingId, SessionStart, "Other");
            generic.Subject.Should().Be(notice.Subject);
            generic.Body.Should().Be(unnamed + notice.Body[named.Length..]);
        }
    }

    /// <summary>
    /// Session canceled, follows the decided text: the training and its first day in the subject
    /// and the body, as Brussels reads them, and the cause's own sentence.
    /// </summary>
    [Fact]
    public void SessionCanceled_FollowsTheDecidedText()
    {
        var day = InBrussels(new DateTime(2027, 3, 31), "D", "fr");
        var notification = _sut.SessionCanceled("fr", "Grace", "C# avancé", TrainingId, SessionStart, "BelowMinimum");

        notification.Subject.Should().Be($"Annulation de la session « C# avancé » du {day}");
        notification.Body.Should().Contain("Bonjour Grace,");
        notification.Body.Should().Contain(
            $"Nous sommes au regret de vous informer que la session de la formation « C# avancé », prévue à partir du {day} à {InBrussels(new DateTime(2027, 3, 31, 9, 0, 0), "t", "fr")}, heure de Bruxelles, est annulée.",
            "a participant reads the time the clocks show where the session takes place, in their own language");
        notification.Body.Should().Contain("Le nombre minimum de participants nécessaire à la tenue de cette session n'a pas été atteint.");
        notification.Body.Should().Contain("Nous vous prions de nous excuser pour ce contretemps.");
    }

    /// <summary>Without an established entitlement, only the cancellation is confirmed.</summary>
    [Fact]
    public void SessionCanceled_SaysTheEnrollmentIsCanceled_AndPromisesNoRefund()
    {
        var notification = _sut.SessionCanceled("fr", "Grace", "C# avancé", TrainingId, SessionStart, "Other");

        notification.Body.Should().Contain(
            "Votre inscription est annulée automatiquement : vous n'avez aucune démarche à effectuer.");
        notification.Body.Should().NotContain("rembours");
    }

    /// <summary>The participant reads the amount due without a promise of payment.</summary>
    [Theory]
    [InlineData("en", "You are owed a full refund of 544.50 € including VAT.")]
    [InlineData("fr", "Un remboursement intégral de 544,50 € TVAC vous est dû.")]
    [InlineData("ru", "Вам полагается полный возврат в размере 544,50 € с НДС.")]
    public void SessionCanceled_StatesTheFullRefundDueInTheRecipientsLanguage(string language, string refund)
    {
        var delivery = new SessionCancellationDelivery("Studio 1", true);
        var baseline = _sut.SessionCanceled(language, "Grace", "Advanced C#", TrainingId, SessionStart, "Other", delivery);
        var notification = _sut.SessionCanceled(
            language, "Grace", "Advanced C#", TrainingId, SessionStart, "Other", delivery, fullRefundDue: 544.50m);

        notification.Subject.Should().Be(baseline.Subject);
        notification.Body.Should().Contain(refund);
        notification.Body.Replace("\n\n" + refund, string.Empty, StringComparison.Ordinal).Should().Be(baseline.Body);
    }

    /// <summary>A partial amount must not promise a full refund or change the greeting.</summary>
    [Theory]
    [InlineData("en", "You are owed a partial refund of 33.34 € including VAT.")]
    [InlineData("fr", "Un remboursement partiel de 33,34 € TVAC vous est dû.")]
    [InlineData("ru", "Вам полагается частичный возврат в размере 33,34 € с НДС.")]
    public void SessionCanceled_StatesThePartialRefundDueInTheRecipientsLanguage(string language, string refund)
    {
        var baseline = _sut.SessionCanceled(language, Recipient, "Advanced C#", TrainingId, SessionStart, "Other");
        var notification = _sut.SessionCanceled(
            language, Recipient, "Advanced C#", TrainingId, SessionStart, "Other", partialRefundDue: 33.34m);

        notification.Subject.Should().Be(baseline.Subject);
        notification.Body.Should().Contain(refund);
        notification.Body.Replace("\n\n" + refund, string.Empty, StringComparison.Ordinal).Should().Be(baseline.Body);
    }

    /// <summary>A known zero amount identifies a free session, even without the training title.</summary>
    [Fact]
    public void SessionCanceled_ExplainsThatTheSessionWasFree()
    {
        var notification = _sut.SessionCanceled("en", "Grace", null, TrainingId, SessionStart, "Other", fullRefundDue: 0m);

        notification.Body.Should().Contain("This session was free. There is no amount to refund.").And.NotContain("€");
    }

    /// <summary>
    /// A seat taken, is told to the trainer with the participant and the seats of that kind now taken.
    /// </summary>
    [Fact]
    public void ParticipantEnrolledForTheTrainer_NamesTheParticipantAndTheSeats()
    {
        var day = InBrussels(new DateTime(2027, 3, 31), "D", "fr");
        var notification = _sut.ParticipantEnrolledForTheTrainer(
            "fr", "Alan Turing", "Ada Lovelace", new SeatNotice("C# avancé", SessionStart, "Onsite", 3, 12));

        notification.Subject.Should().Be($"Nouveau participant à « C# avancé » du {day}");
        notification.Body.Should().Contain("Bonjour Alan Turing,");
        notification.Body.Should().Contain("Ada Lovelace s'est inscrit à votre session « C# avancé », qui commence le");
        notification.Body.Should().Contain("3 des 12 places en salle sont désormais occupées.");
    }

    /// <summary>The alert names the participant and counts negative entries. Only the linked history reveals details.</summary>
    [Theory]
    [InlineData("en", "Review a new participant’s history", "Hello Grace Hopper,",
        "The record for Ada Lovelace includes 1 negative entry from another session.",
        "The record for Ada Lovelace includes 21 negative entries from other sessions.",
        "View participant history", "The TrainingHub team")]
    [InlineData("fr", "Consultez l’historique d’un nouveau participant", "Bonjour Grace Hopper,",
        "Pour Ada Lovelace, l’historique contient 1 entrée négative liée à une autre session.",
        "Pour Ada Lovelace, l’historique contient 21 entrées négatives liées à d’autres sessions.",
        "Voir l’historique du participant", "L'équipe TrainingHub")]
    [InlineData("ru", "Проверьте историю нового участника", "Здравствуйте, Grace Hopper!",
        "В истории участника Ada Lovelace есть 1 отрицательная запись по другой сессии.",
        "В истории участника Ada Lovelace есть отрицательные записи по другим сессиям. Всего их 21.",
        "Посмотреть историю участника", "Команда TrainingHub")]
    public void NegativeRecordAlert_LeavesTheDetailsInTheLinkedHistory(
        string language, string subject, string greeting, string singleEntry, string multipleEntries, string action, string signature)
    {
        var participantId = Guid.CreateVersion7();
        var history = $"https://web.test/participants/{participantId}/history";

        foreach (var (count, summary) in new[] { (1, singleEntry), (21, multipleEntries) })
        {
            var notification = _sut.NegativeRecordAlert(language, Recipient, "Ada Lovelace", count, participantId);

            notification.Subject.Should().Be(subject);
            notification.Body.Should().Be($"{greeting}\n\n{summary}\n\n{action}\n{history}\n\n{signature}");
        }
    }

    /// <summary>
    /// A seat given back, is told to the trainer, and a remote seat is counted among the remote
    /// participants, against no capacity: a remote room has none.
    /// </summary>
    [Fact]
    public void ParticipantWithdrewForTheTrainer_CountsTheSeatsOfItsKind()
    {
        var notification = _sut.ParticipantWithdrewForTheTrainer(
            "en", "Alan Turing", "Ada Lovelace", new SeatNotice(null, SessionStart, "Remote", 3, null));

        notification.Subject.Should().StartWith("A participant withdrew from your session on ");
        notification.Body.Should().Contain("Ada Lovelace has withdrawn from your session that begins on");
        notification.Body.Should().Contain("Participants following remotely: 3.");
        notification.Body.Should().NotContain("seats in the room");
    }

    /// <summary>
    /// A remote seat announced by a fact staged while a remote room still had a capacity, is still
    /// counted against none.
    /// </summary>
    [Fact]
    public void ParticipantEnrolledForTheTrainer_ARemoteSeatStagedWithACapacity_IsCountedAgainstNone()
    {
        var notification = _sut.ParticipantEnrolledForTheTrainer(
            "en", "Alan Turing", "Ada Lovelace", new SeatNotice(null, SessionStart, "Remote", 4, 20));

        notification.Body.Should().Contain("Participants following remotely: 4.");
        notification.Body.Should().NotContain("of the 20");
    }

    /// <summary>
    /// An enrollment, is confirmed to its member with the kind of seat, and how to withdraw.
    /// </summary>
    [Fact]
    public void EnrollmentConfirmed_SaysTheSeatAndHowToWithdraw()
    {
        var notification = _sut.EnrollmentConfirmed(
            "en",
            Recipient,
            new SeatNotice("Advanced C#", SessionStart, "Remote", 1, null),
            new AccessNotice(null, null, null, null, null, "https://meet.example.org/room", "Use the code shared by the trainer"), []);

        notification.Subject.Should().StartWith("Your enrollment in “Advanced C#” on ").And.EndWith(" is confirmed");
        notification.Body.Should().Contain("Your seat is in the remote room.");
        notification.Body.Should().Contain("Join the remote room at: https://meet.example.org/room");
        notification.Body.Should().Contain("Before you join: Use the code shared by the trainer");
        notification.Body.Should().Contain("You can withdraw until the session begins, from My enrollments.");
        notification.Body.Should().NotContain("Participants following remotely", "a member is not told how full the session is");
    }

    /// <summary>
    /// An enrollment on site, is confirmed with where to go and how to get in; with nothing to say,
    /// the confirmation says nothing of it (ADR 0138).
    /// </summary>
    [Fact]
    public void EnrollmentConfirmed_OnSite_SaysWhereToGo()
    {
        var seat = new SeatNotice(null, SessionStart, "Onsite", 1, 12);

        var named = _sut.EnrollmentConfirmed(
            "fr", Recipient, seat, new AccessNotice("Salle Ada", "Rue Royale 12", "1000", "Bruxelles", "3e étage", null, null), []);
        var unnamed = _sut.EnrollmentConfirmed(
            "en", Recipient, seat, new AccessNotice(null, "Rue Royale 12", "1000", "Brussels", null, null, null), []);
        var silent = _sut.EnrollmentConfirmed("en", Recipient, seat, null, []);

        named.Body.Should().Contain("Où : Salle Ada, Rue Royale 12, 1000 Bruxelles.").And.Contain("Pour entrer : 3e étage");
        unnamed.Body.Should().Contain("Where: Rue Royale 12, 1000 Brussels.").And.NotContain("Getting in");
        silent.Body.Should().NotContain("Where:").And.NotContain("remote room at");
    }

    /// <summary>
    /// A withdrawal, is confirmed to its member, even when the training is gone.
    /// </summary>
    [Fact]
    public void WithdrawalConfirmed_WithoutATitle_SaysTheSession()
    {
        var notification = _sut.WithdrawalConfirmed("ru", Recipient, new SeatNotice(null, SessionStart, "Onsite", 0, 12), null);

        notification.Subject.Should().StartWith("Ваш отказ от сессии ");
        notification.Body.Should().Contain("ваше место освобождено");
    }

    /// <summary>
    /// NOT-17. The confirmation of a withdrawal states the amount due, or that nothing is refunded, whether or
    /// not the training still has a title and the session a date. Told nothing of a refund, it says nothing.
    /// </summary>
    /// <param name="language">The member's language.</param>
    /// <param name="due">The sentence of a refund that is due.</param>
    /// <param name="none">The sentence of a withdrawal that gives nothing back.</param>
    [Theory]
    [InlineData("en", "You are owed a full refund of 544.50 € including VAT.", "Nothing is refunded for this withdrawal.")]
    [InlineData("fr", "Un remboursement intégral de 544,50 € TVAC vous est dû.", "Cette désinscription ne donne droit à aucun remboursement.")]
    [InlineData("ru", "Вам полагается полный возврат в размере 544,50 € с НДС.", "За этот отказ средства не возвращаются.")]
    public void WithdrawalConfirmed_StatesWhatIsRefunded_InTheRecipientsLanguage(string language, string due, string none)
    {
        SeatNotice[] seats =
        [
            new("Advanced C#", SessionStart, "Onsite", 0, 12), new(null, SessionStart, "Onsite", 0, 12),
            new("Advanced C#", null, "Onsite", 0, 12), new(null, null, "Onsite", 0, 12)
        ];

        foreach (var seat in seats)
        {
            var silent = _sut.WithdrawalConfirmed(language, Recipient, seat, null).Body;
            var refunded = _sut.WithdrawalConfirmed(language, Recipient, seat, new WithdrawalRefundNotice(544.50m)).Body;
            var notRefunded = _sut.WithdrawalConfirmed(language, Recipient, seat, new WithdrawalRefundNotice(null)).Body;

            refunded.Replace("\n\n" + due, string.Empty, StringComparison.Ordinal).Should().Be(silent).And.NotBe(refunded);
            notRefunded.Replace("\n\n" + none, string.Empty, StringComparison.Ordinal).Should().Be(silent).And.NotBe(notRefunded);
        }
    }

    /// <summary>
    /// While every occurrence awaits a new date there is no day to name: the trainer is told of a
    /// seat taken or given back in a session that awaits new dates, never on a former slot, in the
    /// trainer's language (NOT-15, ENR-53, #310).
    /// </summary>
    /// <param name="language">The trainer's language.</param>
    /// <param name="enrolledSubject">The subject of the notice of a seat taken.</param>
    /// <param name="enrolled">What the notice of a seat taken says happened.</param>
    /// <param name="withdrewSubject">The subject of the notice of a seat given back.</param>
    /// <param name="withdrew">What the notice of a seat given back says happened.</param>
    [Theory]
    [InlineData(
        "en",
        "New participant in “Advanced C#”",
        "Ada Lovelace has enrolled in your session of “Advanced C#”, which awaits new dates.",
        "A participant withdrew from “Advanced C#”",
        "Ada Lovelace has withdrawn from your session of “Advanced C#”, which awaits new dates.")]
    [InlineData(
        "fr",
        "Nouveau participant à « Advanced C# »",
        "Ada Lovelace s'est inscrit à votre session « Advanced C# », dont les nouvelles dates restent à convenir.",
        "Un participant s'est désinscrit de « Advanced C# »",
        "Ada Lovelace s'est désinscrit de votre session « Advanced C# », dont les nouvelles dates restent à convenir.")]
    [InlineData(
        "ru",
        "Новый участник сессии «Advanced C#»",
        "Ada Lovelace записывается на вашу сессию тренинга «Advanced C#», новые даты которой пока не назначены.",
        "Участник отказался от сессии «Advanced C#»",
        "Ada Lovelace отказывается от участия в вашей сессии тренинга «Advanced C#», новые даты которой пока не назначены.")]
    public void SeatNoticesForTheTrainer_WhileEveryOccurrenceAwaitsANewDate_NameNoDay(
        string language, string enrolledSubject, string enrolled, string withdrewSubject, string withdrew)
    {
        var seat = new SeatNotice("Advanced C#", null, "Onsite", 3, 12);

        var taken = _sut.ParticipantEnrolledForTheTrainer(language, "Alan Turing", "Ada Lovelace", seat);
        var givenBack = _sut.ParticipantWithdrewForTheTrainer(language, "Alan Turing", "Ada Lovelace", seat);

        taken.Subject.Should().Be(enrolledSubject);
        taken.Body.Should().Contain(enrolled);
        givenBack.Subject.Should().Be(withdrewSubject);
        givenBack.Body.Should().Contain(withdrew);
    }

    /// <summary>
    /// While every occurrence awaits a new date the member's confirmation says that the dates are
    /// pending and tells no way in, even when one is handed to it, and the confirmation of a
    /// withdrawal names no former slot either, in the member's language (NOT-16, NOT-17, ENR-53).
    /// </summary>
    /// <param name="language">The member's language.</param>
    /// <param name="confirmedSubject">The subject of the confirmation of enrollment.</param>
    /// <param name="confirmed">What the confirmation of enrollment says.</param>
    /// <param name="withdrawalSubject">The subject of the confirmation of withdrawal.</param>
    /// <param name="withdrawal">What the confirmation of withdrawal says.</param>
    [Theory]
    [InlineData(
        "en",
        "Your enrollment in “Advanced C#” is confirmed",
        "Your enrollment in the session of “Advanced C#” is confirmed. Its dates were postponed and new ones have yet to be set: we will write to you as soon as they are.",
        "Your withdrawal from “Advanced C#”",
        "Your withdrawal from the session of “Advanced C#”, which awaited new dates, is recorded, and your seat is given back.")]
    [InlineData(
        "fr",
        "Votre inscription à « Advanced C# » est confirmée",
        "Votre inscription à la session « Advanced C# » est confirmée. Ses dates ont été reportées et les nouvelles restent à convenir : nous vous écrirons dès qu'elles seront fixées.",
        "Votre désinscription de « Advanced C# »",
        "Votre désinscription de la session « Advanced C# », dont les nouvelles dates restaient à convenir, est enregistrée, et votre place est libérée.")]
    [InlineData(
        "ru",
        "Ваша запись на сессию «Advanced C#» подтверждена",
        "Ваша запись на сессию тренинга «Advanced C#» подтверждена. Её даты перенесены, новые пока не назначены: мы напишем вам, как только они будут определены.",
        "Ваш отказ от сессии «Advanced C#»",
        "Ваш отказ от сессии тренинга «Advanced C#», новые даты которой ещё не были назначены, принят, и ваше место освобождено.")]
    public void SeatNoticesForTheMember_WhileEveryOccurrenceAwaitsANewDate_NameNoDay_AndTellNoWayIn(
        string language, string confirmedSubject, string confirmed, string withdrawalSubject, string withdrawal)
    {
        var seat = new SeatNotice("Advanced C#", null, "Remote", 1, null);
        var room = new AccessNotice(null, null, null, null, null, "https://meet.example.org/room", "Use the code shared by the trainer");

        var enrollment = _sut.EnrollmentConfirmed(language, Recipient, seat, room, []);
        var givenBack = _sut.WithdrawalConfirmed(language, Recipient, seat, null);

        enrollment.Subject.Should().Be(confirmedSubject);
        enrollment.Body.Should().Contain(confirmed)
            .And.NotContain("https://meet.example.org/room", "nothing can be joined before a date is set")
            .And.NotContain("Use the code shared by the trainer");
        givenBack.Subject.Should().Be(withdrawalSubject);
        givenBack.Body.Should().Contain(withdrawal);
    }

    /// <summary>
    /// With its training gone as well, a session that awaits new dates is still named as one, to
    /// its trainer and to its member, in each language.
    /// </summary>
    /// <param name="language">The recipient's language.</param>
    /// <param name="enrolled">The notice of a seat taken, for the trainer: its subject, then what happened.</param>
    /// <param name="withdrew">The notice of a seat given back, for the trainer: its subject, then what happened.</param>
    /// <param name="confirmed">The member's confirmation of enrollment: its subject, then what it says.</param>
    /// <param name="withdrawal">The member's confirmation of withdrawal: its subject, then what it says.</param>
    [Theory]
    [InlineData(
        "en",
        new[] { "New participant in your session", "Ada Lovelace has enrolled in your session that awaits new dates." },
        new[] { "A participant withdrew from your session", "Ada Lovelace has withdrawn from your session that awaits new dates." },
        new[] { "Your enrollment is confirmed", "Your enrollment in the session is confirmed. Its dates were postponed and new ones have yet to be set: we will write to you as soon as they are." },
        new[] { "Your withdrawal from the session", "Your withdrawal from the session that awaited new dates is recorded, and your seat is given back." })]
    [InlineData(
        "fr",
        new[] { "Nouveau participant à votre session", "Ada Lovelace s'est inscrit à votre session dont les nouvelles dates restent à convenir." },
        new[] { "Un participant s'est désinscrit de votre session", "Ada Lovelace s'est désinscrit de votre session dont les nouvelles dates restent à convenir." },
        new[] { "Votre inscription est confirmée", "Votre inscription à la session est confirmée. Ses dates ont été reportées et les nouvelles restent à convenir : nous vous écrirons dès qu'elles seront fixées." },
        new[] { "Votre désinscription de la session", "Votre désinscription de la session dont les nouvelles dates restaient à convenir est enregistrée, et votre place est libérée." })]
    [InlineData(
        "ru",
        new[] { "Новый участник вашей сессии", "Ada Lovelace записывается на вашу сессию, новые даты которой пока не назначены." },
        new[] { "Участник отказался от вашей сессии", "Ada Lovelace отказывается от участия в вашей сессии, новые даты которой пока не назначены." },
        new[] { "Ваша запись на сессию подтверждена", "Ваша запись на сессию подтверждена. Её даты перенесены, новые пока не назначены: мы напишем вам, как только они будут определены." },
        new[] { "Ваш отказ от сессии", "Ваш отказ от сессии, новые даты которой ещё не были назначены, принят, и ваше место освобождено." })]
    public void SeatNotices_WhileDatesArePending_WithoutATitle_SayTheSession(
        string language, string[] enrolled, string[] withdrew, string[] confirmed, string[] withdrawal)
    {
        var seat = new SeatNotice(null, null, "Onsite", 2, 12);

        Notification[] notices =
        [
            _sut.ParticipantEnrolledForTheTrainer(language, "Alan Turing", "Ada Lovelace", seat),
            _sut.ParticipantWithdrewForTheTrainer(language, "Alan Turing", "Ada Lovelace", seat),
            _sut.EnrollmentConfirmed(language, Recipient, seat, null, []),
            _sut.WithdrawalConfirmed(language, Recipient, seat, null)
        ];

        notices.Select(notice => notice.Subject).Should().Equal(enrolled[0], withdrew[0], confirmed[0], withdrawal[0]);
        notices.Zip([enrolled[1], withdrew[1], confirmed[1], withdrawal[1]])
            .Should().AllSatisfy(pair => pair.First.Body.Should().Contain(pair.Second));
    }

    /// <summary>
    /// A seat offered in a session whose every occurrence awaits a new date says so instead of
    /// naming a former slot as the start, and keeps the price, the deadline and the private link
    /// (WAI-10, ENR-55).
    /// </summary>
    /// <param name="language">The member's language.</param>
    /// <param name="pending">What the offer says of the dates.</param>
    [Theory]
    [InlineData("en", "C# basics awaits new dates: the ones first announced were postponed.")]
    [InlineData("fr", "Les nouvelles dates de la session « C# basics » restent à convenir : celles annoncées d'abord ont été reportées.")]
    [InlineData("ru", "Новые даты сессии C# basics пока не назначены: объявленные ранее перенесены.")]
    public void SeatOffered_WhileEveryOccurrenceAwaitsANewDate_NamesNoStart(string language, string pending)
    {
        var session = Guid.CreateVersion7();
        var request = Guid.CreateVersion7();
        var deadline = new DateTimeOffset(2027, 4, 1, 8, 15, 30, TimeSpan.Zero);

        var notice = _sut.SeatOffered(language, Recipient, "C# basics", new SeatOfferDetails(session, request, null, 129.5m, deadline));

        notice.Body.Should().Contain(pending).And.Contain("129").And.Contain("10:15").And.NotContain("10:15:30")
            .And.Contain($"/waiting-list/{session}/{request}");
    }

    /// <summary>
    /// A changed remote room, gives its participant the new address and instructions, in their
    /// language, even when the training is gone (ADR 0139).
    /// </summary>
    [Fact]
    public void RemoteRoomChanged_GivesTheNewWayIn()
    {
        var room = new AccessNotice(null, null, null, null, null, "https://meet.example.org/room-2", "Code 4521");

        var titled = _sut.RemoteRoomChanged("fr", Recipient, "C# avancé", room);
        var untitled = _sut.RemoteRoomChanged("en", Recipient, null, room with { RemoteInstructions = null });

        titled.Subject.Should().Be("La salle à distance de « C# avancé » a changé");
        titled.Body.Should().Contain("https://meet.example.org/room-2").And.Contain("Code 4521");
        untitled.Subject.Should().Be("The remote room of your session has changed");
        untitled.Body.Should().Contain("Join the remote room at: https://meet.example.org/room-2")
            .And.NotContain("Before you join");
    }

    /// <summary>
    /// The trainer sees the participant, the occurrence in Brussels time, the new seat and
    /// the remaining room capacity (ADR 0143).
    /// </summary>
    [Fact]
    public void ParticipantChangedSeatForTheTrainer_SaysTheDayTheSeatAndTheRoomThatDay()
    {
        var change = new SeatChangeNotice("C# avancé", new NoticeSchedule(SessionStart, SessionStart.AddHours(3)), "Onsite", 7, 12);

        var notification = _sut.ParticipantChangedSeatForTheTrainer("fr", "Alan Turing", "Ada Lovelace", change);

        notification.Subject.Should().Be("Un participant a changé de place dans « C# avancé » le mercredi 31 mars 2027");
        notification.Body.Should().StartWith("Bonjour Alan Turing,")
            .And.Contain(
                "Ada Lovelace a changé de place pour la séance de « C# avancé » du mercredi 31 mars 2027, de 09:00 à 12:00, heure de Bruxelles.")
            .And.Contain("Cette personne suivra désormais cette séance en salle.")
            .And.Contain("7 des 12 places en salle sont désormais occupées pour cette séance.");
    }

    /// <summary>
    /// A seat changed to the remote room in a session whose training is gone, is told to the
    /// trainer without a title, and still with the occupancy for that occurrence.
    /// </summary>
    [Fact]
    public void ParticipantChangedSeatForTheTrainer_ToTheRemoteRoom_SaysSoWithoutATitle()
    {
        var change = new SeatChangeNotice(null, new NoticeSchedule(SessionStart, SessionStart.AddHours(3)), "Remote", 6, 12);

        var notification = _sut.ParticipantChangedSeatForTheTrainer("en", "Alan Turing", "Ada Lovelace", change);

        notification.Subject.Should().Be("A participant changed seat in your session on Wednesday, March 31, 2027");
        notification.Body.Should().Contain("Ada Lovelace changed seats for the occurrence on Wednesday, March 31, 2027, from")
            .And.Contain("They will now attend this occurrence remotely.")
            .And.Contain("6 of the 12 seats in the room are now taken for this occurrence.");
    }

    /// <summary>
    /// A participant sees their new seat, which occurrence changed and the deadline for
    /// another change. Room occupancy stays private (ADR 0143).
    /// </summary>
    [Fact]
    public void SeatChangeConfirmed_SaysTheDayTheSeatAndUntilWhenItMayChange()
    {
        var change = new SeatChangeNotice("Advanced C#", new NoticeSchedule(SessionStart, SessionStart.AddHours(3)), "Remote", 6, 12);

        var notification = _sut.SeatChangeConfirmed("en", Recipient, change, SessionStart.AddHours(-48), null);

        var nine = InBrussels(new DateTime(2027, 3, 29, 9, 0, 0), "t", "en");
        notification.Subject.Should().Be("Your seat for “Advanced C#” on Wednesday, March 31, 2027 has changed");
        notification.Body.Should().StartWith("Hello Grace Hopper,")
            .And.Contain("Your seat has changed for the occurrence of “Advanced C#” on Wednesday, March 31, 2027, from")
            .And.Contain("Your seat for other occurrences stays the same.")
            .And.Contain("Your seat for this occurrence is in the remote room.")
            .And.Contain($"You can change it again until Monday, March 29, 2027 at {nine}, Brussels time, from My enrollments.")
            .And.NotContain("seats in the room", "a participant is not told how full the room is");
    }

    /// <summary>
    /// A seat changed to the room in a session whose training is gone, is confirmed in the reader's
    /// language without a title.
    /// </summary>
    /// <param name="language">The language the participant reads in.</param>
    /// <param name="subject">The subject in that language, around the day as that language writes it.</param>
    /// <param name="seat">The sentence that says the seat in that language.</param>
    [Theory]
    [InlineData("fr", "Votre place pour la session le {0} a changé", "Pour cette séance, votre place est en salle.")]
    [InlineData("ru", "Ваше место на сессии {0} изменено", "На этом занятии ваше место — в аудитории.")]
    public void SeatChangeConfirmed_ToTheRoomWithoutATitle_SpeaksTheReadersLanguage(string language, string subject, string seat)
    {
        var change = new SeatChangeNotice(null, new NoticeSchedule(SessionStart, SessionStart.AddHours(3)), "Onsite", 7, 12);

        var notification = _sut.SeatChangeConfirmed(language, Recipient, change, SessionStart.AddHours(-48), null);

        notification.Subject.Should().Be(string.Format(
            CultureInfo.InvariantCulture, subject, InBrussels(new DateTime(2027, 3, 31), "D", language)));
        notification.Body.Should().Contain(seat);
    }

    /// <summary>
    /// A reminder identifies the occurrence by its number and Brussels schedule and
    /// gives access details and the trainer’s name (ADR 0140).
    /// </summary>
    [Fact]
    public void OccurrenceReminder_SaysWhenWhereAndWho()
    {
        var reminder = new OccurrenceReminderNotice(
            "Advanced C#", new NoticeSchedule(SessionStart, SessionStart.AddHours(3)), "Onsite", 2, 3, "Alan Turing");

        var notification = _sut.OccurrenceReminder(
            "en", Recipient, reminder, new AccessNotice("Ada Room", "Rue Royale 12", "1000", "Brussels", "Third floor", null, null));

        var nine = InBrussels(new DateTime(2027, 3, 31, 9, 0, 0), "t", "en");
        var noon = InBrussels(new DateTime(2027, 3, 31, 12, 0, 0), "t", "en");
        notification.Subject.Should().Be($"Reminder: “Advanced C#” on Wednesday, March 31, 2027 at {nine}");
        notification.Body.Should().StartWith("Hello Grace Hopper,")
            .And.Contain($"takes place on Wednesday, March 31, 2027, from {nine} to {noon}, Brussels time.")
            .And.Contain("This is occurrence 2 of 3 in this session.")
            .And.Contain("Your seat is in the room.")
            .And.Contain("Where: Ada Room, Rue Royale 12, 1000 Brussels.")
            .And.Contain("Getting in: Third floor")
            .And.Contain("Your trainer: Alan Turing.");
    }

    /// <summary>
    /// A reminder of a remote session with a single occurrence whose training and trainer are gone, says what is
    /// left to say, in the reader's language, and nothing of the rest.
    /// </summary>
    [Fact]
    public void OccurrenceReminder_WithLittleToSay_SaysNoMore()
    {
        var reminder = new OccurrenceReminderNotice(
            null, new NoticeSchedule(SessionStart, SessionStart.AddHours(3)), "Remote", 1, 1, null);

        var notification = _sut.OccurrenceReminder(
            "fr", Recipient, reminder, new AccessNotice(null, null, null, null, null, "https://meet.example.org/room", null));

        notification.Subject.Should().StartWith("Rappel : votre séance le mercredi 31 mars 2027");
        notification.Body.Should().Contain("de 09:00 à 12:00, heure de Bruxelles")
            .And.Contain("https://meet.example.org/room")
            .And.NotContain("séance 1")
            .And.NotContain("Votre formateur");
    }

    /// <summary>
    /// A reminder of an occurrence on the day the clocks go forward, reads the hour Brussels reads
    /// that day.
    /// </summary>
    [Fact]
    public void OccurrenceReminder_OnTheDayTheClocksChange_ReadsTheHourOfThatDay()
    {
        var start = new DateTimeOffset(2027, 3, 28, 7, 0, 0, TimeSpan.Zero);
        var reminder = new OccurrenceReminderNotice("Advanced C#", new NoticeSchedule(start, start.AddHours(3)), "Onsite", 1, 1, null);

        var notification = _sut.OccurrenceReminder("en", Recipient, reminder, null);

        notification.Subject.Should().EndWith(
            $"on Sunday, March 28, 2027 at {InBrussels(new DateTime(2027, 3, 28, 9, 0, 0), "t", "en")}",
            "07:00 UTC is 09:00 in Brussels once the clocks have gone forward");
    }

    /// <summary>
    /// Session canceled, links to the training's public page, where its other sessions are offered
    /// (ADR 0137), whatever the cause: a training withdrawn may be on offer again by then.
    /// </summary>
    /// <param name="cause">Why the session was called off.</param>
    [Theory]
    [InlineData("TrainerUnavailable")]
    [InlineData("TrainingWithdrawn")]
    public void SessionCanceled_LinksToTheTrainingsPage(string cause)
    {
        var notification = _sut.SessionCanceled("fr", "Grace", "C# avancé", TrainingId, SessionStart, cause);

        notification.Body.Should().Contain(
            $"D'autres sessions de cette formation sont peut-être disponibles : https://web.test/catalog/{TrainingId}");
    }

    /// <summary>
    /// Session canceled, of a training that is not on offer, links to the catalog instead, whatever the
    /// cause and even while the title is known, since the training's page answers nobody (NOT-18).
    /// </summary>
    /// <param name="title">The title, or none when the training is gone.</param>
    /// <param name="cause">Why the session was called off.</param>
    [Theory]
    [InlineData("Advanced C#", "TrainingWithdrawn")]
    [InlineData(null, "TrainerUnavailable")]
    [InlineData("Advanced C#", "TrainerUnavailable")]
    [InlineData("Advanced C#", "BelowMinimum")]
    [InlineData("Advanced C#", "TrainerWithdrawn")]
    public void SessionCanceled_OfATrainingNotOnOffer_LinksToTheCatalog(string? title, string cause)
    {
        var notification = _sut.SessionCanceled("en", "Grace", title, null, SessionStart, cause);

        notification.Body.Should().Contain("Other trainings may be waiting for you in the catalog: https://web.test/catalog")
            .And.NotContain("https://web.test/catalog/");
    }

    /// <summary>
    /// Session canceled, of a training the Catalog no longer holds, says your session rather than a title.
    /// </summary>
    [Fact]
    public void SessionCanceled_WithoutATitle_SaysYourSessionRatherThanATitle()
    {
        var notification = _sut.SessionCanceled("en", "Grace", null, TrainingId, SessionStart, "TrainingWithdrawn");

        notification.Subject.Should().StartWith("Your session on ");
        notification.Body.Should().Contain("We regret to inform you that your session, scheduled to begin on");
        notification.Body.Should().Contain("This training is no longer offered.");
        notification.Body.Should().NotContain("“");
    }

    /// <summary>
    /// Every cancellation cause, has its decided sentence, and one this list does not know reads as
    /// circumstances beyond our control.
    /// </summary>
    /// <remarks>
    /// The two causes of a missing minimum share one sentence, and a withdrawn trainer is no longer
    /// able to deliver the session: a suspension is never revealed (NOT-04).
    /// </remarks>
    [Theory]
    [InlineData("Other", "Cette annulation est due à des circonstances indépendantes de notre volonté.")]
    [InlineData("TrainerUnavailable", "Le formateur n'est malheureusement pas en mesure d'assurer cette session.")]
    [InlineData("VenueUnavailable", "Le lieu ou l'outil de visioconférence prévu pour cette session n'est plus disponible.")]
    [InlineData("InsufficientDemand", "Le nombre minimum de participants nécessaire à la tenue de cette session n'a pas été atteint.")]
    [InlineData("BelowMinimum", "Le nombre minimum de participants nécessaire à la tenue de cette session n'a pas été atteint.")]
    [InlineData("TrainingWithdrawn", "Cette formation n'est plus proposée.")]
    [InlineData("TrainerWithdrawn", "Le formateur n'est plus en mesure de dispenser cette session.")]
    [InlineData("ACauseNotYetTranslated", "Cette annulation est due à des circonstances indépendantes de notre volonté.")]
    public void EveryCancellationCause_HasItsDecidedSentence(string cause, string sentence) =>
        _sut.SessionCanceled("fr", "Grace", "C# avancé", TrainingId, SessionStart, cause)
            .Body.Should().Contain(sentence);

    /// <summary>
    /// Session canceled for its trainer, says the platform decided it, and says the participants are
    /// told only when there were any.
    /// </summary>
    [Theory]
    [InlineData("Advanced C#", "Your session of “Advanced C#” that was to begin on", true, "Its participants are told as well")]
    [InlineData(null, "One of your sessions, which was to begin on", false, "Nobody had enrolled")]
    public void SessionCanceledForItsTrainer_SaysThePlatformDecidedIt(
        string? title,
        string opening,
        bool hadParticipants,
        string aftermath)
    {
        var notification = _sut.SessionCanceledForItsTrainer(
            "en", Recipient, title, SessionStart, "TrainerWithdrawn", hadParticipants);

        notification.Subject.Should().Be("One of your sessions has been canceled");
        notification.Body.Should().Contain(opening);
        notification.Body.Should().Contain("has been canceled by the platform.");
        notification.Body.Should().Contain(aftermath);
        notification.Body.Should().Contain("Those time slots are free again in your calendar.");
        notification.Body.Should().NotContain("refund");
    }

    /// <summary>
    /// Occurrence rescheduled, writes both days and hours and the reason, with or without a title.
    /// </summary>
    [Theory]
    [InlineData("Advanced C#", "Planned", "The trainer planned this change.")]
    [InlineData(null, "Unforeseen", "Something unforeseen forced this change.")]
    public void OccurrenceRescheduled_WritesBothSchedulesAndTheReason(string? title, string reason, string because)
    {
        var previous = new NoticeSchedule(SessionStart, SessionStart.AddHours(3));
        var moved = new NoticeSchedule(SessionStart.AddDays(7).AddHours(1), SessionStart.AddDays(7).AddHours(4));

        var notification = _sut.OccurrenceRescheduled("en", Recipient, title, previous, moved, reason);

        notification.Subject.Should().Be("An occurrence of your training session has been rescheduled");
        notification.Body.Should().Contain(
            $"for {InBrussels(new DateTime(2027, 3, 31), "D", "en")} from {InBrussels(new DateTime(2027, 3, 31, 9, 0, 0), "t", "en")} " +
            $"to {InBrussels(new DateTime(2027, 3, 31, 12, 0, 0), "t", "en")}");
        notification.Body.Should().Contain(
            $"on {InBrussels(new DateTime(2027, 4, 7), "D", "en")} from {InBrussels(new DateTime(2027, 4, 7, 10, 0, 0), "t", "en")} " +
            $"to {InBrussels(new DateTime(2027, 4, 7, 13, 0, 0), "t", "en")}");
        notification.Body.Should().Contain(because);
        notification.Body.Should().Contain("Your enrollment is unchanged.");
        if (title is null)
        {
            notification.Body.Should().Contain("An occurrence of a session you enrolled in has been rescheduled.");
        }
        else
        {
            notification.Body.Should().Contain($"An occurrence of “{title}” has been rescheduled.");
        }
    }

    /// <summary>
    /// ENR-64, NOT-37. A move that may be declined says so, until when and at what consequence. Each
    /// side of a declined class then reads its own notice, with or without a title. A free session
    /// keeps the choice and promises no share of a price (FIN-02).
    /// </summary>
    [Theory]
    [InlineData("en", "you can decline this class", "Their seat for this class is free again", "even if this class moves again", "share of the price")]
    [InlineData("fr", "vous pouvez refuser cette séance", "Sa place", "définitif", "part du prix")]
    [InlineData("ru", "отказаться", "Место", "окончательн", "полагается возврат")]
    public void ADeclinableMove_SaysSo_AndBothSidesReadTheAnswer(
        string language, string choice, string trainerLine, string final, string share)
    {
        var previous = new NoticeSchedule(SessionStart, SessionStart.AddHours(3));
        var moved = new NoticeSchedule(SessionStart.AddDays(7), SessionStart.AddDays(7).AddHours(3));
        var day = InBrussels(new DateTime(2027, 4, 7), "D", language);

        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned", mayDecline: true, seatHasAPrice: true)
            .Body.Should().ContainEquivalentOf(choice).And.Contain(share);
        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned", mayDecline: true, seatHasAPrice: false)
            .Body.Should().ContainEquivalentOf(choice).And.NotContain(share);
        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned", seatHasAPrice: true)
            .Body.Should().NotContainEquivalentOf(choice).And.NotContain(share);
        foreach (var title in new[] { "Advanced C#", null })
        {
            var trainer = _sut.OccurrenceDeclinedForTheTrainer(language, Recipient, "Ada Lovelace", title, moved);
            var member = _sut.OccurrenceDeclineConfirmed(language, Recipient, title, moved, seatHasAPrice: true);
            _sut.OccurrenceDeclineConfirmed(language, Recipient, title, moved, seatHasAPrice: false)
                .Body.Should().ContainEquivalentOf(final).And.NotContain(share);
            member.Body.Should().Contain(share);
            trainer.Subject.Should().Contain(day);
            trainer.Body.Should().Contain("Ada Lovelace").And.Contain(day).And.ContainEquivalentOf(trainerLine);
            member.Subject.Should().Contain(day);
            member.Body.Should().Contain(Recipient).And.Contain(day).And.ContainEquivalentOf(final);
            (trainer.Body + member.Body).Contains("Advanced C#", StringComparison.Ordinal).Should().Be(title is not null);
        }
    }

    /// <summary>
    /// NOT-39. The three notices of a break give the classes and their dates in Brussels time, and the
    /// answer says what the break does and does not promise.
    /// </summary>
    [Theory]
    [InlineData("en", "Nothing changes until you answer", "Your seat stays yours", "you are expected at these classes", "no new date yet")]
    [InlineData("fr", "Rien ne change tant que", "Votre place reste la vôtre", "vous êtes attendu à ces séances", "pas encore de nouvelle date")]
    [InlineData("ru", "До вашего ответа ничего не меняется", "Место остаётся за вами", "вас ждут на этих занятиях", "Новая дата пока не назначена")]
    public void ABreak_IsAskedAnsweredAndEnded_InTheReadersLanguage(
        string language, string waiting, string kept, string expected, string undated)
    {
        var session = Guid.CreateVersion7();
        var missed = InBrussels(new DateTime(2027, 3, 31), "D", language);
        var back = InBrussels(new DateTime(2027, 4, 14), "D", language);
        foreach (var title in new[] { "Advanced C#", null })
        {
            var notice = new BreakNotice(title, 2, SessionStart, SessionStart.AddDays(14));
            var request = _sut.BreakRequestedForTheTrainer(language, Recipient, "Ada Lovelace", notice, session);
            var approval = _sut.BreakDecided(language, Recipient, notice, approved: true);
            var refusal = _sut.BreakDecided(language, Recipient, notice, approved: false);
            var comeback = _sut.ReturnedFromBreakForTheTrainer(language, Recipient, "Ada Lovelace", title, 1, SessionStart);
            var later = _sut.ReturnedFromBreakForTheTrainer(language, Recipient, "Ada Lovelace", title, 1, null);

            request.Body.Should().Contain("Ada Lovelace").And.Contain(waiting).And.Contain($"/sessions/{session}");
            approval.Body.Should().Contain(kept).And.NotContain(expected);
            refusal.Body.Should().Contain(expected).And.NotContain(kept);
            comeback.Body.Should().Contain("Ada Lovelace").And.Contain(missed);
            later.Body.Should().Contain(undated).And.NotContain(missed);
            new[] { request, approval, refusal, comeback }.Select(sent => sent.Subject).Should().OnlyHaveUniqueItems();
            foreach (var sent in new[] { request, approval, refusal })
            {
                sent.Body.Should().Contain(missed).And.Contain(back);
            }

            foreach (var sent in new[] { request, approval, refusal, comeback, later })
            {
                sent.Body.Should().Contain(Recipient);
                sent.Body.Contains("Advanced C#", StringComparison.Ordinal).Should().Be(title is not null);
            }
        }
    }

    /// <summary>
    /// NOT-41, NOT-42. Every step of a make-up gives the dates in Brussels time. A proposal says that a place is held,
    /// what refusing it costs, when that is free, and until when to confirm. A new date says that neither refusing it nor
    /// leaving it unanswered costs anything. The participant is sent to their enrollment and the trainer is told until when to answer.
    /// </summary>
    [Theory]
    [InlineData("en", "A place is held for you until you answer. Refusing it, or leaving it unanswered, uses one",
        "A place is held for you at the new date", "Refusing the new date, or leaving it unanswered, uses none of your three proposals",
        "unless the class proposed has no date or no trainer by then", "for that class only", "Confirm before")]
    [InlineData("fr", "Une place est réservée pour vous jusqu’à votre réponse. Refuser cette séance, ou ne pas répondre, ",
        "Une place est réservée pour vous à la nouvelle date", "Refuser la nouvelle date, ou ne pas répondre, ",
        "sauf si la séance proposée n’a alors plus de date ou de formateur", "pour cette seule séance", "Confirmez avant")]
    [InlineData("ru", "Место закреплено за вами до вашего ответа. Отказ или отсутствие ответа засчитывается как одно",
        "Место на новую дату закреплено за вами", "Отказ от новой даты или отсутствие ответа не расходует ни одного",
        "если только у предложенного занятия к тому моменту не окажется даты или преподавателя", "только на это занятие", "Подтвердите до")]
    public void AMakeUp_IsToldAtEveryStep_InTheReadersLanguage(
        string language, string proposed, string moved, string free, string lost, string held, string deadline)
    {
        var enrollment = Guid.CreateVersion7();
        var missed = InBrussels(new DateTime(2027, 3, 31), "D", language);
        var host = InBrussels(new DateTime(2027, 4, 6), "D", language);
        var last = InBrussels(new DateTime(2027, 6, 29), "D", language);
        static MakeUpNotice Notice(string step, string? title = "Advanced C#") => new(title, step, SessionStart,
            step is "Requested" or "Refused" ? null : SessionStart.AddDays(6),
            step is "Proposed" or "Moved" ? SessionStart.AddDays(2) : null, SessionStart.AddDays(90));
        var toParticipant = new[] { "Proposed", "Moved", "Booked", "Refused", "Reopened" }
            .ToDictionary(step => step, step => _sut.MakeUpChanged(language, Recipient, Notice(step), enrollment));
        var toTrainer = new[] { "Requested", "Reopened", "Booked", "Canceled" }
            .ToDictionary(step => step, step => _sut.MakeUpChangedForTheTrainer(language, Recipient, "Ada Lovelace", Notice(step)));

        toParticipant["Proposed"].Body.Should().Contain(proposed).And.Contain(lost).And.Contain(deadline).And.Contain(host);
        toParticipant["Moved"].Body.Should().Contain(moved).And.Contain(free).And.Contain(deadline);
        toParticipant["Booked"].Body.Should().Contain(held).And.NotContain(deadline);
        toParticipant["Refused"].Body.Should().NotContain(host);
        foreach (var (step, sent) in toTrainer)
        {
            sent.Body.Should().Contain("Ada Lovelace");
            sent.Body.Contains(last, StringComparison.Ordinal).Should().Be(step is "Requested" or "Reopened");
            sent.Body.Contains("/make-ups", StringComparison.Ordinal).Should().Be(step is "Requested" or "Reopened");
            sent.Body.Should().NotContain("/trainings");
        }

        toParticipant.Values.Should().OnlyContain(sent => sent.Body.Contains($"/account/enrollments/{enrollment}"));
        toParticipant.Values.Concat(toTrainer.Values).Should().OnlyContain(sent => sent.Body.Contains(missed)
            && sent.Body.Contains(Recipient) && sent.Body.Contains("Advanced C#") && !sent.Subject.StartsWith("MakeUp"));
        toParticipant.Values.Concat(toTrainer.Values).Select(sent => sent.Subject).Should().OnlyHaveUniqueItems();
        _sut.MakeUpChanged(language, Recipient, Notice("Booked", null), enrollment).Body.Should().Contain(missed).And.NotContain("Advanced C#");
    }

    /// <summary>
    /// NOT-41. While a place waits for an answer, at the first date or at a new one, the participant reads whether it is in
    /// the room or remote. A fact stored before the seat was told says nothing of it, nor does any other step.
    /// </summary>
    [Theory]
    [InlineData("en", "The place held for you is in the room.", "The place held for you is in the remote room.")]
    [InlineData("fr", "La place réservée pour vous est en salle.", "La place réservée pour vous est à distance.")]
    [InlineData("ru", "Место, закреплённое за вами, — в аудитории.", "Место, закреплённое за вами, — дистанционное.")]
    public void AMakeUp_SaysWhichSeatIsHeld_WhileItWaitsForAnAnswer(string language, string onsite, string remote)
    {
        foreach (var step in new[] { "Proposed", "Moved" })
        {
            Told(step, "Onsite").Should().Contain(onsite).And.NotContain(remote);
            Told(step, "Remote").Should().Contain(remote).And.NotContain(onsite);
            Told(step, null).Should().NotContain(onsite).And.NotContain(remote);
        }

        foreach (var step in new[] { "Booked", "Refused", "Reopened" })
        {
            Told(step, "Remote").Should().NotContain(remote);
        }

        string Told(string step, string? seat) => _sut.MakeUpChanged(language, Recipient,
            new MakeUpNotice("Advanced C#", step, SessionStart, SessionStart.AddDays(6), SessionStart.AddDays(2), SessionStart.AddDays(90), seat),
            Guid.CreateVersion7()).Body;
    }

    /// <summary>
    /// NOT-38. Both messages name the class and both days, link to where the date is set, and say that
    /// nothing is canceled automatically.
    /// </summary>
    [Theory]
    [InlineData("en", "Nothing is canceled automatically")]
    [InlineData("fr", "rien n’est annulé automatiquement")]
    [InlineData("ru", "автоматически ничего не отменяется")]
    public void APendingDate_IsAskedOfTheTrainer_ThenToldToTheAdministration(string language, string promise)
    {
        var session = Guid.CreateVersion7();
        var postponed = SessionStart.AddDays(-14);
        foreach (var title in new[] { "Advanced C#", null })
        {
            var reminder = _sut.NewDateReminder(language, Recipient, title, SessionStart, postponed, session);
            var escalation = _sut.NewDateEscalation(language, title, SessionStart, postponed);

            reminder.Body.Should().Contain(Recipient).And.Contain($"/sessions/{session}");
            escalation.Body.Should().Contain("/administration/replacements");
            escalation.Subject.Should().NotBe(reminder.Subject);
            foreach (var notice in new[] { reminder, escalation })
            {
                notice.Body.Should().Contain(InBrussels(new DateTime(2027, 3, 31), "D", language))
                    .And.Contain(InBrussels(new DateTime(2027, 3, 17), "D", language)).And.ContainEquivalentOf(promise);
                notice.Body.Contains("Advanced C#", StringComparison.Ordinal).Should().Be(title is not null);
            }
        }
    }

    /// <summary>NOT-51. A trainer reads which of their classes are in a closed room, and that nothing was moved for them.</summary>
    [Theory]
    [InlineData("en", "Nothing was moved or canceled")]
    [InlineData("fr", "Rien n’a été déplacé ni annulé")]
    [InlineData("ru", "Ничего не перенесено и не отменено")]
    public void AClosedRoom_IsToldToTheTrainer_WithTheirClasses(string language, string promise)
    {
        var session = Guid.CreateVersion7();
        foreach (var title in new[] { "Advanced C#", null })
        {
            var notice = _sut.RoomClosedForTheTrainer(language, Recipient, new RoomClosureNotice(
                title, session, new DateOnly(2027, 3, 30), new DateOnly(2027, 4, 2), [new ClassInClosedRoom("BRU-1", SessionStart)]));

            notice.Subject.Should().NotBeNullOrWhiteSpace();
            notice.Body.Should().Contain(Recipient).And.Contain("BRU-1").And.Contain(promise).And.Contain($"/sessions/{session}")
                .And.Contain(InBrussels(new DateTime(2027, 3, 30), "D", language))
                .And.Contain(InBrussels(new DateTime(2027, 3, 31), "D", language))
                .And.Contain(InBrussels(new DateTime(2027, 4, 2), "D", language));
            notice.Body.Contains("Advanced C#", StringComparison.Ordinal).Should().Be(title is not null);
        }
    }

    /// <summary>Only the affected member receives the trip, in the language they read.</summary>
    [Theory]
    [InlineData("en", "Check your travel time")]
    [InlineData("fr", "Vérifiez votre temps de trajet")]
    [InlineData("ru", "Проверьте время на дорогу")]
    public void OccurrenceRescheduled_ExplainsTravelPrivately(string language, string warning)
    {
        var previous = new NoticeSchedule(SessionStart, SessionStart.AddHours(3));
        var moved = new NoticeSchedule(SessionStart.AddDays(7), SessionStart.AddDays(7).AddHours(3));

        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned", travel: "15/60 min")
            .Body.Should().Contain(warning).And.Contain("15/60 min");
        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned")
            .Body.Should().NotContain(warning);
    }

    /// <summary>The conflict warning belongs only in the affected participant's message.</summary>
    [Theory]
    [InlineData("en", "overlaps another class")]
    [InlineData("fr", "chevauche un autre cours")]
    [InlineData("ru", "совпадает с другим занятием")]
    public void OccurrenceRescheduled_WarnsOnlyAboutTheRecipientsOwnConflict(string language, string warning)
    {
        var previous = new NoticeSchedule(SessionStart, SessionStart.AddHours(3));
        var moved = new NoticeSchedule(SessionStart.AddDays(7), SessionStart.AddDays(7).AddHours(3));

        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned", true)
            .Body.Should().Contain(warning);
        _sut.OccurrenceRescheduled(language, Recipient, null, previous, moved, "Planned")
            .Body.Should().NotContain(warning);
    }

    /// <summary>
    /// The participant receives the trainer's contact page and the refund entitlement, which a free
    /// session does not have (FIN-02).
    /// </summary>
    [Theory]
    [InlineData("en", "Your enrollment was refused", "full refund")]
    [InlineData("fr", "Votre inscription a été refusée", "remboursement intégral")]
    [InlineData("ru", "Ваша запись отклонена", "полный возврат")]
    public void RefusalNamesTheTrainingAndLinksTheTrainer(string language, string subject, string refund)
    {
        var trainerId = Guid.CreateVersion7();
        var notification = _sut.EnrollmentRefused(language, Recipient, "C# basics", trainerId, seatHasAPrice: true);
        var free = _sut.EnrollmentRefused(language, Recipient, "C# basics", trainerId, seatHasAPrice: false);

        notification.Subject.Should().Be(subject);
        notification.Body.Should().Contain(Recipient).And.Contain("C# basics")
            .And.Contain(refund).And.Contain($"/catalog/trainers/{trainerId}");
        free.Body.Should().Contain($"/catalog/trainers/{trainerId}").And.NotContain(refund);
    }

    /// <summary>
    /// With no trainer to write to, the notice still says that the trainer refused, and the refund owed
    /// if any. It holds neither a link nor the sentence that introduced one (ENR-107, ADR 0208).
    /// </summary>
    [Theory]
    [InlineData("en", true, "The trainer refused your enrollment in “C# basics”.", "You are entitled to a full refund of the agreed price.", "write to the trainer")]
    [InlineData("en", false, "The trainer refused your enrollment in “C# basics”.", "You are entitled to a full refund of the agreed price.", "write to the trainer")]
    [InlineData("fr", true, "Le formateur a refusé votre inscription à « C# basics ».", "Vous avez droit au remboursement intégral du prix convenu.", "écrire au formateur")]
    [InlineData("fr", false, "Le formateur a refusé votre inscription à « C# basics ».", "Vous avez droit au remboursement intégral du prix convenu.", "écrire au formateur")]
    [InlineData("ru", true, "Преподаватель отклонил вашу запись на тренинг «C# basics».", "Вам полагается полный возврат согласованной стоимости тренинга.", "Написать преподавателю")]
    [InlineData("ru", false, "Преподаватель отклонил вашу запись на тренинг «C# basics».", "Вам полагается полный возврат согласованной стоимости тренинга.", "Написать преподавателю")]
    public void ARefusalWithoutATrainerToWriteTo_LeavesOutTheLinkAndItsSentence(
        string language, bool seatHasAPrice, string refusal, string refund, string contact)
    {
        var body = _sut.EnrollmentRefused(language, Recipient, "C# basics", trainerId: null, seatHasAPrice).Body;

        body.Should().Contain(Recipient).And.Contain(refusal);
        body.Contains(refund, StringComparison.Ordinal).Should().Be(seatHasAPrice);
        body.Should().NotContain("/catalog").And.NotContain("http").And.NotContain(contact);
        body.Split("\n\n").Should().HaveCount(seatHasAPrice ? 4 : 3, "leaving the sentence out leaves no gap");
    }

    /// <summary>Only the member receives the price, local deadline and private link.</summary>
    [Theory]
    [InlineData("en", "An onsite seat is reserved for you", "Brussels time")]
    [InlineData("fr", "Une place en présentiel vous est réservée", "heure de Bruxelles")]
    [InlineData("ru", "Для вас зарезервировано очное место", "брюссельское время")]
    [InlineData("en", "An invitation to attend remotely", "Brussels time", true)]
    [InlineData("fr", "Une invitation à participer à distance", "heure de Bruxelles", true)]
    [InlineData("ru", "Приглашение участвовать дистанционно", "брюссельское время", true)]
    public void SeatOfferedNamesTheDeadlineAndLinksOnlyTheRequest(string language, string subject, string zone, bool remote = false)
    {
        var session = Guid.CreateVersion7();
        var request = Guid.CreateVersion7();
        var deadline = new DateTimeOffset(2027, 4, 1, 8, 15, 30, TimeSpan.Zero);

        var notice = _sut.SeatOffered(language, Recipient, "C# basics",
            new SeatOfferDetails(session, request, deadline.AddDays(1), 129.5m, deadline) { Remote = remote });

        notice.Subject.Should().Be(subject);
        notice.Body.Should().Contain(Recipient).And.Contain("C# basics").And.Contain("129")
            .And.Contain("10:15").And.NotContain("10:15:30").And.Contain(zone).And.Contain($"/waiting-list/{session}/{request}");
    }

    /// <summary>
    /// A seat offered, writes its start and its price in the member's format, whatever culture the
    /// server runs in, onsite, remotely and while the dates are pending. So does the deadline, whose
    /// seconds are left out so that it never reads later than it is (WAI-10).
    /// </summary>
    /// <param name="language">The member's language, or none when the account never chose one.</param>
    /// <param name="server">The culture the server formats in.</param>
    /// <param name="start">The day and the time of the start, as Brussels reads them.</param>
    /// <param name="price">The price as that language writes it.</param>
    /// <param name="deadline">The deadline as Brussels reads it.</param>
    [Theory]
    [InlineData("en", "ru", "Saturday, May 1, 2027 at 12:30 AM", "€1,210.00", "Accept before Thursday, April 1, 2027 at 10:15 AM (Brussels time)")]
    [InlineData("fr", "en", "samedi 1 mai 2027 à 00:30", "1 210,00 €", "Acceptez avant le jeudi 1 avril 2027 à 10:15 (heure de Bruxelles)")]
    [InlineData("ru", "en", "суббота, 1 мая 2027 г. в 00:30", "1 210,00 €", "Крайний срок ответа: четверг, 1 апреля 2027 г. в 10:15 (брюссельское время)")]
    [InlineData(null, "fr", "Saturday, May 1, 2027 at 12:30 AM", "€1,210.00", "Accept before Thursday, April 1, 2027 at 10:15 AM (Brussels time)")]
    public void SeatOffered_WritesTheStartAndThePriceInTheMembersLanguage(
        string? language, string server, string start, string price, string deadline)
    {
        // 22:30 UTC on April 30 is already May 1 in Brussels.
        var offer = new SeatOfferDetails(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateTimeOffset(2027, 4, 30, 22, 30, 0, TimeSpan.Zero),
            1210m, new DateTimeOffset(2027, 4, 1, 8, 15, 30, TimeSpan.Zero));
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(server);

        try
        {
            var onsite = Body(offer);
            var remote = Body(offer with { Remote = true });
            var pending = Body(offer with { StartsAt = null });

            onsite.Should().Contain(start);
            remote.Should().Contain(start);
            new[] { onsite, remote, pending }.Should().AllSatisfy(body =>
                body.Should().Contain(price).And.Contain(deadline));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        // The cultures separate thousands and the parts of a time with spaces that do not break.
        string Body(SeatOfferDetails details) => _sut.SeatOffered(language, Recipient, "C# basics", details)
            .Body.Replace('\u202f', ' ').Replace('\u00a0', ' ');
    }

    /// <summary>
    /// A seat held before the opening reads as a priority: the training, the first start, the price, the
    /// exact deadline, that nothing is taken yet, when enrollment opens to everybody and what silence
    /// costs, in the member's language (WAI-13).
    /// </summary>
    /// <param name="language">The member's language.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="sentences">What the body says besides the greeting, the link and the signature.</param>
    [Theory]
    [InlineData("en", "A seat is held for you before enrollment opens to everybody",
        "You asked for an onsite seat in C# basics. A new session starts on Friday, June 4, 2027 at 9:00 AM. The full session costs €1,210.00 including VAT.",
        "The seat is held for you until Friday, May 7, 2027 at 10:00 AM (Brussels time). You are not enrolled yet: read the dates and enroll on the page below.",
        "Enrollment opens to everybody on Monday, May 10, 2027 at 10:00 AM. If you decline or do not answer in time, all your waiting list requests end, for every session of this training. To wait again, you must join a new waiting list.")]
    [InlineData("fr", "Une place vous est réservée avant l’ouverture des inscriptions à tout le monde",
        "Vous avez demandé une place en présentiel pour « C# basics ». Une nouvelle session commence le vendredi 4 juin 2027 à 09:00. Le tarif pour toute la session est de 1 210,00 € TVAC.",
        "La place vous est réservée jusqu’au vendredi 7 mai 2027 à 10:00 (heure de Bruxelles). Votre inscription n’est pas encore faite : consultez les dates et inscrivez-vous sur la page ci-dessous.",
        "Les inscriptions ouvrent à tout le monde le lundi 10 mai 2027 à 10:00. Si vous déclinez ou ne répondez pas à temps, toutes vos demandes en liste d’attente prennent fin, pour toutes les sessions de cette formation. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", "Для вас зарезервировано место до открытия записи для всех",
        "Вы просили очное место на тренинге C# basics. Начало новой сессии: пятница, 4 июня 2027 г. в 09:00. Стоимость всей сессии — 1 210,00 € с НДС.",
        "Место зарезервировано для вас. Крайний срок ответа: пятница, 7 мая 2027 г. в 10:00 (брюссельское время). Вы ещё не записаны: посмотрите даты и запишитесь на странице ниже.",
        "Открытие записи для всех: понедельник, 10 мая 2027 г. в 10:00. Если вы откажетесь или не ответите вовремя, все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    public void SeatOffered_BeforeTheOpening_SaysWhatThePriorityGivesAndWhatSilenceCosts(
        string language, string subject, params string[] sentences)
    {
        var offer = PriorityOffer();

        var notice = _sut.SeatOffered(language, Recipient, "C# basics", offer);

        notice.Subject.Should().Be(subject);
        var body = notice.Body.Replace('\u202f', ' ').Replace('\u00a0', ' ');
        body.Should().ContainAll(sentences).And.Contain($"/waiting-list/{offer.SessionId}/{offer.EntryId}");
    }

    /// <summary>
    /// A seat held before the opening of a session whose dates are all pending names no start, and still says
    /// when enrollment opens to everybody and what silence costs.
    /// </summary>
    [Theory]
    [InlineData("en", "A new session is offered, but its dates are pending", "Enrollment opens to everybody on Monday, May 10, 2027 at", "all your waiting list requests end")]
    [InlineData("fr", "Une nouvelle session est proposée, mais ses dates restent à convenir", "Les inscriptions ouvrent à tout le monde le lundi 10 mai 2027 à 10:00", "toutes vos demandes en liste d’attente prennent fin")]
    [InlineData("ru", "Предлагается новая сессия, но её даты пока не назначены", "Открытие записи для всех: понедельник, 10 мая 2027 г. в 10:00", "все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу")]
    public void SeatOffered_BeforeTheOpening_WhileTheDatesArePending_NamesNoStart(
        string language, string pending, string opening, string cost) =>
        _sut.SeatOffered(language, Recipient, "C# basics", PriorityOffer() with { StartsAt = null })
            .Body.Replace('\u202f', ' ').Replace('\u00a0', ' ').Should().Contain(pending).And.NotContain("2027 г. в 09:00").And.NotContain("June 4").And.NotContain("4 juin")
            .And.Contain("210").And.Contain("10:00").And.NotContain("+02:00").And.Contain(opening).And.Contain(cost);

    /// <summary>
    /// An offer made once enrollment is open says that declining or three days of silence end every request of
    /// the member for the training, whether or not its dates are set, and nothing of an opening. An offer cut
    /// short by the close keeps them (WAI-07, WAI-14, WAI-15).
    /// </summary>
    /// <param name="language">The member's language.</param>
    /// <param name="cost">How the end of the requests is worded.</param>
    [Theory]
    [InlineData("en", "If you decline, all your waiting list requests end, for every session of this training. To wait again, you must join a new waiting list. Three days without an answer have the same effect, unless enrollment closes first.")]
    [InlineData("fr", "Si vous déclinez, toutes vos demandes en liste d’attente prennent fin, pour toutes les sessions de cette formation. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente. Trois jours sans réponse ont le même effet, sauf si les inscriptions ferment avant.")]
    [InlineData("ru", "Если вы откажетесь, все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания. Три дня без ответа приведут к тому же, если запись не закроется раньше.")]
    public void SeatOffered_OnceOpen_SaysWhatSilenceCosts(string language, string cost)
    {
        var offer = PriorityOffer() with { OpensToEverybodyAt = null };

        foreach (var ordinary in new[] { offer, offer with { StartsAt = null } })
        {
            _sut.SeatOffered(language, Recipient, "C# basics", ordinary).Body.Split("\n\n").Should().Contain(cost)
                .And.HaveCount(5, "the greeting, the offer, the link, the cost and the signature");
        }
    }

    /// <summary>
    /// An onsite invitation after the close costs a member who was waiting for the training all their requests,
    /// and may reach one who never waited: the email says both, whether or not the dates are set (ENR-61, WAI-14).
    /// </summary>
    /// <param name="language">The member's language.</param>
    /// <param name="cost">What declining or silence costs.</param>
    [Theory]
    [InlineData("en", "If you decline or do not answer in time, you lose this invitation. If you were waiting for a seat in this training, all your waiting list requests end too, for every session of it. To wait again, you must join a new waiting list.")]
    [InlineData("fr", "Si vous déclinez ou ne répondez pas à temps, vous perdez cette invitation. Si vous attendiez une place dans cette formation, toutes vos demandes en liste d’attente prennent fin aussi, pour toutes ses sessions. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", "Если вы откажетесь или не ответите вовремя, вы потеряете это приглашение. Если вы ждали место на этом тренинге, все ваши заявки в списках ожидания всех его сессий тоже утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    public void SeatOffered_AfterTheClose_SaysWhatItCostsWhoeverWasWaiting(string language, string cost)
    {
        var offer = PriorityOffer() with { OpensToEverybodyAt = null, LateInvitation = true };

        foreach (var late in new[] { offer, offer with { StartsAt = null } })
        {
            _sut.SeatOffered(language, Recipient, "C# basics", late).Body.Split("\n\n").Should().Contain(cost)
                .And.HaveCount(5, "the greeting, the offer, the link, the cost and the signature");
        }
    }

    /// <summary>When the clocks go back, 02:30 happens twice, so the deadline says which one it is.</summary>
    /// <param name="hour">The hour of the deadline, in UTC.</param>
    /// <param name="time">The time the member reads.</param>
    [Theory]
    [InlineData(0, "à 02:30 +02:00 (")]
    [InlineData(1, "à 02:30 +01:00 (")]
    [InlineData(2, "à 03:30 (")]
    public void SeatOffered_ADeadlineInTheHourThatHappensTwice_SaysWhichOne(int hour, string time) =>
        _sut.SeatOffered("fr", Recipient, "C# basics", PriorityOffer() with { Deadline = new DateTimeOffset(2027, 10, 31, hour, 30, 33, TimeSpan.Zero) })
            .Body.Should().Contain(time);

    /// <summary>
    /// A remote seat is on no waiting list, and is never offered to a member who waits for the room, so it says
    /// nothing of a request (ENR-61, WAI-01).
    /// </summary>
    /// <param name="late">Whether the trainer invited the member after the close.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SeatOffered_Remote_SaysNothingOfARequest(bool late) =>
        _sut.SeatOffered("en", Recipient, "C# basics",
                PriorityOffer() with { OpensToEverybodyAt = null, LateInvitation = late, Remote = true })
            .Body.Should().NotContain("priority").And.NotContain("waiting list request").And.NotContain("If you");

    private static SeatOfferDetails PriorityOffer() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), new DateTimeOffset(2027, 6, 4, 7, 0, 0, TimeSpan.Zero),
            1210m, new DateTimeOffset(2027, 5, 7, 8, 0, 0, TimeSpan.Zero))
        {
            OpensToEverybodyAt = new DateTimeOffset(2027, 5, 10, 8, 0, 0, TimeSpan.Zero)
        };

    /// <summary>The participant reads how to reply and what silence means.</summary>
    [Theory]
    [InlineData("en", "My enrollments", "keep your seat")]
    [InlineData("fr", "Mes inscriptions", "gardez votre place")]
    [InlineData("ru", "Мои записи", "Место сохранится")]
    public void Reconfirmation_ExplainsHowToReplyInTheRecipientsLanguage(string language, string action, string silence)
    {
        var message = _sut.ReconfirmationInvitation(language, Recipient, "Advanced C#", DateTimeOffset.UnixEpoch);
        message.Body.Should().Contain("Advanced C#").And.Contain(action).And.Contain(silence);
    }
}
