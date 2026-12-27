using System.Globalization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Translations;

namespace TrainingHub.Shared.Infrastructure.Email;

/// <summary>
/// Composes every notice this application sends from <see cref="NotificationResources"/>, in the
/// language its recipient reads.
/// </summary>
/// <remarks>
/// The presenter half of the email mechanics whose gateway half is <see cref="SmtpEmailSender"/>.
/// This namespace is the one place in the infrastructure allowed to name
/// <c>TrainingHub.Translations</c>, and a rule fences it here: prose for humans is composed beside
/// the adapter that delivers it, never in a repository or an interceptor, because a persisted fact
/// does not vary with a language (ADR 0088, ADR 0090).
/// <para>
/// The localizer reads <see cref="CultureInfo.CurrentUICulture"/> and nothing else, so the culture
/// is pinned around every composition and restored whatever happens — the outbox worker's thread
/// serves every consumer in turn and must not keep a language a previous message chose. That is
/// what <see cref="Compose"/> exists for, and it is why no method here reads the localizer
/// directly.
/// </para>
/// <para>
/// Every body is a list of paragraphs joined by a blank line. Each paragraph is one key, which is
/// what keeps a translation reviewable — a translator reads a sentence, not a page — and what lets
/// <c>EveryCultureResource_CarriesExactlyTheDefaultsKeys</c> report a missing one by name.
/// </para>
/// </remarks>
public sealed class NotificationComposer(
    IStringLocalizer<NotificationResources> localizer,
    IOptions<PublicSiteOptions> publicSite)
    : INotificationComposer
{
    /// <summary>What separates two paragraphs of a plain-text body.</summary>
    private const string Break = "\n\n";

    // The name the domain gives the seat in the remote room, as a fact carries it.
    private const string Remote = "Remote";

    private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");

    /// <inheritdoc />
    public string RescheduleText(string? language, DateTimeOffset previousStart, DateTimeOffset newStart)
    {
        var culture = Resolve(language);
        return Compose(language, () => localizer["RescheduleText",
            TimeZoneInfo.ConvertTime(previousStart, Brussels).ToString("g", culture),
            TimeZoneInfo.ConvertTime(newStart, Brussels).ToString("g", culture)].Value);
    }

    /// <inheritdoc />
    public Notification OccurrencePostponed(string? language, string recipient, string? title, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        return Compose(language, () => new Notification(
            localizer["OccurrencePostponedSubject"],
            Paragraphs(
                localizer["OccurrenceRescheduledGreeting", recipient],
                Postponement(title, startsAt, Resolve(language)),
                localizer["OccurrencePostponedInstructions"])));
    }

    /// <inheritdoc />
    public string OccurrencePostponedText(string? language, string? title, DateTimeOffset startsAt)
        => Compose(language, () => localizer["OccurrencePostponedText", Postponement(title, startsAt, Resolve(language))].Value);

    /// <inheritdoc />
    public Notification OccurrenceCanceled(
        string? language, string recipient, string? title, DateTimeOffset startsAt, string cause, bool seatHasAPrice)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        return Compose(language, () => new Notification(
            localizer["OccurrenceCanceledSubject"],
            Paragraphs(
            [
                localizer["OccurrenceRescheduledGreeting", recipient],
                CanceledClass(title, startsAt, Resolve(language)),
                ClassCanceledBecause(cause),
                localizer["OccurrenceCanceledEnrollment"],
                .. seatHasAPrice ? [localizer["OccurrenceCanceledRefund"]] : Array.Empty<string>(),
                localizer["SessionCanceledApology"],
                localizer["SessionCanceledSignature"]
            ])));
    }

    /// <inheritdoc />
    public string OccurrenceCanceledText(string? language, string? title, DateTimeOffset startsAt)
        => Compose(language, () => localizer["OccurrenceCanceledText", CanceledClass(title, startsAt, Resolve(language))].Value);

    /// <inheritdoc />
    public Notification OccurrenceCanceledForItsTrainer(
        string? language, string recipient, string? title, DateTimeOffset startsAt, string cause, bool wasAskedBack)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        return Compose(language, () => new Notification(
            localizer["OccurrenceCanceledForItsTrainerSubject"],
            Paragraphs(
            [
                localizer["OccurrenceRescheduledGreeting", recipient],
                CanceledClass(title, startsAt, Resolve(language)),
                ClassCanceledBecause(cause),
                localizer["OccurrenceCanceledForItsTrainerCalendar"],
                .. wasAskedBack ? [localizer["HeldClassPostponedAnswer"]] : Array.Empty<string>()
            ])));
    }

    /// <inheritdoc />
    public Notification OccurrenceVenueChanged(
        string? language, string recipient, string? title, MovedClassNotice moved, bool mayFollowRemotely, string? travel)
        => OfAMovedClass(language, recipient, title, moved,
        [
            .. mayFollowRemotely ? ["OccurrenceVenueChangedRemote"] : Array.Empty<string>(),
            "OccurrenceVenueChangedEnrollment"
        ], travel);

    /// <inheritdoc />
    public Notification OccurrenceVenueChangedForItsTrainer(
        string? language, string recipient, string? title, MovedClassNotice moved, bool requestsToCheck)
        => OfAMovedClass(language, recipient, title, moved,
        [
            .. requestsToCheck ? ["OccurrenceVenueChangedRequestsToCheck"] : Array.Empty<string>(),
            "OccurrenceVenueChangedForItsTrainerCalendar"
        ], null);

    private Notification OfAMovedClass(
        string? language, string recipient, string? title, MovedClassNotice moved, string[] next, string? travel)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(moved);

        var culture = Resolve(language);
        return Compose(language, () =>
        {
            var day = Day(moved.Schedule.StartsAt, culture);
            var from = Time(moved.Schedule.StartsAt, culture);
            var to = Time(moved.Schedule.EndsAt, culture);
            return new Notification(
                localizer["OccurrenceVenueChangedSubject", day],
                Paragraphs(
                [
                    localizer["OccurrenceRescheduledGreeting", recipient],
                    string.IsNullOrWhiteSpace(title)
                        ? localizer["OccurrenceVenueChangedBodyUntitled", day, from, to]
                        : localizer["OccurrenceVenueChangedBody", title, day, from, to],
                    .. AccessOf(moved.Access),
                    .. travel is null ? Array.Empty<string>() : [localizer["OccurrenceRescheduledTravel", travel]],
                    .. next.Select(key => localizer[key].Value),
                    localizer["SessionCanceledSignature"]
                ]));
        });
    }

    // Whoever enrolls after a class moved is told at once that it is not held where the others are.
    private IEnumerable<string> MovedClasses(IReadOnlyList<MovedClassNotice> moved, string? language)
    {
        var culture = Resolve(language);
        return moved.SelectMany(item => (string[])
        [
            localizer["EnrollmentConfirmedMovedClass", Day(item.Schedule.StartsAt, culture), Time(item.Schedule.StartsAt, culture)],
            .. AccessOf(item.Access)
        ]);
    }

    private string CanceledClass(string? title, DateTimeOffset startsAt, CultureInfo culture)
        => string.IsNullOrWhiteSpace(title)
            ? localizer["OccurrenceCanceledBodyUntitled", Day(startsAt, culture), Time(startsAt, culture)]
            : localizer["OccurrenceCanceledBody", title, Day(startsAt, culture), Time(startsAt, culture)];

    // The cause as the trainer or the administration chose it. The session's own sentences speak
    // of the whole session, so a class has its own.
    private string ClassCanceledBecause(string cause) => cause switch
    {
        "TrainerUnavailable" => localizer["OccurrenceCanceledBecauseTrainerUnavailable"],
        "VenueUnavailable" => localizer["OccurrenceCanceledBecauseVenueUnavailable"],
        "InsufficientDemand" => localizer["OccurrenceCanceledBecauseTooFewParticipants"],
        _ => localizer["SessionCanceledBecauseOther"]
    };

    private string Postponement(string? title, DateTimeOffset startsAt, CultureInfo culture)
    {
        var start = TimeZoneInfo.ConvertTime(startsAt, Brussels).ToString("g", culture);
        return string.IsNullOrWhiteSpace(title)
            ? localizer["OccurrencePostponedBodyUntitled", start]
            : localizer["OccurrencePostponedBody", title, start];
    }

    /// <inheritdoc />
    public Notification SessionMaintained(string? language, string recipient, string? title, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer["SessionMaintainedSubject"],
            Paragraphs(
                localizer["SessionCompletedGreeting", recipient],
                string.IsNullOrWhiteSpace(title)
                    ? localizer["SessionMaintainedBodyUntitled"]
                    : localizer["SessionMaintainedBody", title],
                localizer["SessionMaintainedDetails", Day(startsAt, culture), Time(startsAt, culture)])));
    }

    /// <inheritdoc />
    public Notification SessionCompleted(string? language, string recipient, FeedbackNotice? feedback)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer["SessionCompletedSubject"],
            Paragraphs(
            [
                localizer["SessionCompletedGreeting", recipient],
                localizer["SessionCompletedThanks"],
                .. feedback is null ? Array.Empty<string>() :
                [
                    localizer["SessionCompletedFeedback", Day(feedback.ClosesAt, culture), Time(feedback.ClosesAt, culture)],
                    localizer["SessionCompletedFeedbackLink",
                        publicSite.Value.LinkTo($"/account/enrollments/{feedback.EnrollmentId}/feedback")]
                ],
                localizer["SessionCompletedNext", publicSite.Value.LinkTo("/catalog")]
            ])));
    }

    /// <inheritdoc />
    public Notification FeedbackReminder(string? language, string recipient, string? title, FeedbackNotice feedback)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(feedback);

        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            title is null
                ? localizer["FeedbackReminderSubjectUntitled"]
                : localizer["FeedbackReminderSubject", title],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                title is null
                    ? localizer["FeedbackReminderBodyUntitled"]
                    : localizer["FeedbackReminderBody", title],
                localizer["FeedbackReminderDeadline", Day(feedback.ClosesAt, culture), Time(feedback.ClosesAt, culture)],
                localizer["SessionCompletedFeedbackLink",
                    publicSite.Value.LinkTo($"/account/enrollments/{feedback.EnrollmentId}/feedback")],
                localizer["FeedbackReminderNext"],
                localizer["EnrollmentNoticeSignature"])));
    }

    /// <inheritdoc />
    public Notification CommentRemoved(string? language, string recipient, CommentWarningNotice warning)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(warning);

        var culture = Resolve(language);
        var subject = warning.AboutTheTrainer ? "Trainer" : "Training";
        return Compose(language, () => new Notification(
            localizer["CommentRemovedSubject"],
            Paragraphs(
            [
                localizer["SessionCompletedGreeting", recipient],
                warning.Title is null
                    ? localizer[$"CommentRemovedAbout{subject}Untitled"]
                    : localizer[$"CommentRemovedAbout{subject}", warning.Title],
                localizer["CommentRemovedAnswer"],
                .. CostOfTheRemoval(warning, culture),
                localizer["SessionCanceledSignature"]
            ])));
    }

    /// <inheritdoc />
    public Notification Welcome(string? language, string recipient)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        return Compose(language, () => new Notification(
            localizer["WelcomeSubject"],
            Paragraphs(
                localizer["WelcomeGreeting", recipient],
                localizer["WelcomeBody"])));
    }

    /// <inheritdoc />
    public Notification VerificationLink(string? language, string username, string link)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(link);

        return Compose(language, () => new Notification(
            localizer["VerifyEmailSubject"],
            Paragraphs(
                localizer["VerifyEmailGreeting", username],
                localizer["VerifyEmailIntro"],
                link,
                localizer["VerifyEmailLatestOnly"],
                localizer["VerifyEmailIgnore"])));
    }

    /// <inheritdoc />
    public Notification ContactEmailChanged(string? language, string newContactEmail)
    {
        ArgumentNullException.ThrowIfNull(newContactEmail);

        return Compose(language, () => new Notification(
            localizer["ContactEmailChangedSubject"],
            Paragraphs(
                localizer["ContactEmailChangedBody", newContactEmail],
                localizer["ContactEmailChangedWarning"])));
    }

    /// <inheritdoc />
    public Notification AccountErased(string? language, string username, bool wasTrainer)
    {
        ArgumentNullException.ThrowIfNull(username);

        // A member who never offered a training is not thanked for having taught (ADR 0158).
        return Compose(language, () => new Notification(
            localizer["AccountErasedSubject"],
            Paragraphs(
                localizer["AccountErasedGreeting", username],
                wasTrainer ? localizer["AccountErasedBody"] : localizer["AccountErasedMemberBody"],
                wasTrainer ? localizer["AccountErasedFarewell"] : localizer["AccountErasedMemberFarewell"],
                localizer["AccountErasedIntrusion"])));
    }

    /// <inheritdoc />
    public Notification PasswordChanged(string? language, string username)
    {
        ArgumentNullException.ThrowIfNull(username);

        return Compose(language, () => new Notification(
            localizer["PasswordChangedSubject"],
            Paragraphs(
                localizer["PasswordChangedGreeting", username],
                localizer["PasswordChangedBody"],
                localizer["PasswordChangedReassurance"],
                localizer["PasswordChangedIntrusion"])));
    }

    /// <inheritdoc />
    public Notification PasswordResetLink(string? language, string username, string link, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(link);

        // Whole minutes, computed before the culture is pinned and passed as a number: the store
        // stamps the expiry, so the email announces the window the database enforces (ADR 0084).
        var minutes = (int)lifetime.TotalMinutes;

        return Compose(language, () => new Notification(
            localizer["PasswordResetSubject"],
            Paragraphs(
                localizer["PasswordResetGreeting", username],
                localizer["PasswordResetIntro"],
                link,
                localizer["PasswordResetLifetime", minutes],
                localizer["PasswordResetIgnore"])));
    }

    /// <inheritdoc />
    public Notification Suspension(string? language, string recipient, string reason)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(reason);

        return Compose(language, () => new Notification(
            localizer["SuspensionSubject"],
            Paragraphs(
                localizer["SuspensionGreeting", recipient],
                localizer["SuspensionReason", reason],
                localizer["SuspensionConsequence"],
                localizer["SuspensionRecourse"])));
    }

    /// <inheritdoc />
    public Notification Reinstatement(string? language, string recipient)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        return Compose(language, () => new Notification(
            localizer["ReinstatementSubject"],
            Paragraphs(
                localizer["ReinstatementGreeting", recipient],
                localizer["ReinstatementBody"])));
    }

    /// <inheritdoc />
    public Notification Withholding(string? language, string recipient, string title, string reason)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(reason);

        return Compose(language, () => new Notification(
            localizer["WithholdingSubject"],
            Paragraphs(
                localizer["WithholdingGreeting", recipient],
                localizer["WithholdingReason", title, reason],
                localizer["WithholdingConsequence"],
                localizer["WithholdingRecourse"])));
    }

    /// <inheritdoc />
    public Notification TrainingHandedOver(string? language, string recipient, string title, string? newOwner)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(title);

        return Compose(language, () => new Notification(
            localizer["HandedOverSubject", title],
            Paragraphs(
                localizer["HandedOverGreeting", recipient],
                newOwner is null
                    ? localizer["HandedOverBodyUnnamed", title]
                    : localizer["HandedOverBody", title, newOwner],
                localizer["HandedOverRecourse"])));
    }

    /// <inheritdoc />
    public Notification TrainingReceived(string? language, string recipient, string title, string? formerOwner)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(title);

        return Compose(language, () => new Notification(
            localizer["ReceivedSubject", title],
            Paragraphs(
                localizer["ReceivedGreeting", recipient],
                formerOwner is null
                    ? localizer["ReceivedBodyUnnamed", title]
                    : localizer["ReceivedBody", formerOwner, title],
                localizer["ReceivedNextStep"])));
    }

    /// <inheritdoc />
    public Notification ContactMessage(
        string? language,
        string recipient,
        string sender,
        string senderEmailAddress,
        string message,
        string? about)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(senderEmailAddress);
        ArgumentNullException.ThrowIfNull(message);

        return Compose(language, () => new Notification(
            about is null
                ? localizer["ContactMessageSubject", sender]
                : localizer["ContactMessageSubjectAbout", sender, about],
            Paragraphs(
                localizer["ContactMessageGreeting", recipient],
                about is null
                    ? localizer["ContactMessageIntro", sender, senderEmailAddress]
                    : localizer["ContactMessageIntroAbout", sender, senderEmailAddress, about],
                message,
                localizer["ContactMessageReply"])));
    }

    /// <inheritdoc />
    public Notification SessionCanceled(
        string? language,
        string? firstName,
        string? title,
        Guid? offeredTrainingId,
        DateTimeOffset startsAt,
        string cause,
        SessionCancellationDelivery? delivery = null,
        decimal? fullRefundDue = null,
        decimal? partialRefundDue = null)
    {
        ArgumentNullException.ThrowIfNull(cause);

        var culture = Resolve(language);

        return Compose(language, () => new Notification(
            title is null
                ? localizer["SessionCanceledSubjectUntitled", Day(startsAt, culture)]
                : localizer["SessionCanceledSubject", title, Day(startsAt, culture)],
            Paragraphs(
            [
                string.IsNullOrWhiteSpace(firstName)
                    ? localizer["SessionCanceledGreetingWithoutName"]
                    : localizer["SessionCanceledGreeting", firstName],
                CancellationOpening(title, startsAt, culture, delivery),
                BecauseOf(cause),
                localizer["SessionCanceledEnrollment"],
                .. CancellationRefund(fullRefundDue, partialRefundDue, culture),
                // The training's own page, where its other sessions are offered; the catalog when
                // the training is not on offer, whose page answers nobody (ADR 0137, NOT-18).
                offeredTrainingId is null
                    ? localizer["SessionCanceledNextCatalog", publicSite.Value.LinkTo("/catalog")]
                    : localizer["SessionCanceledNext", publicSite.Value.LinkTo($"/catalog/{offeredTrainingId}")],
                localizer["SessionCanceledApology"],
                localizer["SessionCanceledSignature"]
            ])));
    }

    /// <inheritdoc />
    public Notification SessionCanceledForItsTrainer(
        string? language,
        string recipient,
        string? title,
        DateTimeOffset startsAt,
        string cause,
        bool hadParticipants)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(cause);

        var culture = Resolve(language);

        return Compose(language, () => new Notification(
            localizer["SessionCanceledForItsTrainerSubject"],
            Paragraphs(
                localizer["SessionCanceledForItsTrainerGreeting", recipient],
                title is null
                    ? localizer["SessionCanceledForItsTrainerBodyUntitled", Day(startsAt, culture), Time(startsAt, culture)]
                    : localizer["SessionCanceledForItsTrainerBody", title, Day(startsAt, culture), Time(startsAt, culture)],
                BecauseOf(cause),
                hadParticipants
                    ? localizer["SessionCanceledForItsTrainerParticipants"]
                    : localizer["SessionCanceledForItsTrainerCalendar"])));
    }

    /// <inheritdoc />
    public Notification ParticipantEnrolledForTheTrainer(string? language, string recipient, string participant, SeatNotice seat)
        => ForTheTrainer(
            language,
            recipient,
            seat,
            (day, time) => seat.Title is null
                ? (localizer["EnrolledForTheTrainerSubjectUntitled", day],
                   localizer["EnrolledForTheTrainerBodyUntitled", participant, day, time])
                : (localizer["EnrolledForTheTrainerSubject", seat.Title, day],
                   localizer["EnrolledForTheTrainerBody", participant, seat.Title, day, time]),
            () => seat.Title is null
                ? (localizer["EnrolledForTheTrainerSubjectPendingUntitled"],
                   localizer["EnrolledForTheTrainerBodyPendingUntitled", participant])
                : (localizer["EnrolledForTheTrainerSubjectPending", seat.Title],
                   localizer["EnrolledForTheTrainerBodyPending", participant, seat.Title]));

    /// <inheritdoc />
    public Notification NegativeRecordAlert(string? language, string recipient, string participant, int count, Guid participantId)
        => Compose(language, () => new Notification(
            localizer["NegativeRecordAlertSubject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                count == 1
                    ? localizer["NegativeRecordAlertSingleEntry", participant, count]
                    : localizer["NegativeRecordAlertMultipleEntries", participant, count],
                localizer["NegativeRecordAlertHistory", publicSite.Value.LinkTo($"/participants/{participantId}/history")],
                localizer["EnrollmentNoticeSignature"])));

    /// <inheritdoc />
    public Notification ParticipantLeftForTheTrainer(
        string? language, string recipient, string participant, string? title, DateTimeOffset leftAt)
    {
        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer["ParticipantLeftSubject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                title is null
                    ? localizer["ParticipantLeftBodyUntitled", participant, Day(leftAt, culture), Time(leftAt, culture)]
                    : localizer["ParticipantLeftBody", participant, title, Day(leftAt, culture), Time(leftAt, culture)],
                localizer["EnrollmentNoticeSignature"])));
    }

    /// <inheritdoc />
    public Notification RoomClosedForTheTrainer(string? language, string recipient, RoomClosureNotice closure)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(closure);
        var culture = Resolve(language);
        var first = closure.FirstDay.ToString("D", culture);
        var last = closure.LastDay.ToString("D", culture);

        return Compose(language, () => new Notification(
            localizer["RoomClosedSubject"],
            Paragraphs(
            [
                localizer["EnrollmentNoticeGreeting", recipient],
                string.IsNullOrWhiteSpace(closure.Title)
                    ? localizer["RoomClosedBodyUntitled", first, last]
                    : localizer["RoomClosedBody", closure.Title, first, last],
                .. closure.Classes.Select(booked => localizer["RoomClosedClass",
                    booked.RoomCode, Day(booked.StartsAt, culture), Time(booked.StartsAt, culture)].Value),
                localizer["RoomClosedNothingMoved"],
                localizer["RoomClosedAction", publicSite.Value.LinkTo($"/sessions/{closure.TrainingSessionId}")],
                localizer["EnrollmentNoticeSignature"]
            ])));
    }

    /// <inheritdoc />
    public Notification NewDateReminder(
        string? language, string recipient, string? title, DateTimeOffset startsAt, DateTimeOffset postponedAt, Guid trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        return Compose(language, () => new Notification(
            localizer["NewDateReminderSubject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                PendingClass(title, startsAt, postponedAt, Resolve(language)),
                localizer["NewDateReminderAction", publicSite.Value.LinkTo($"/sessions/{trainingSessionId}")],
                localizer["NewDateReminderNext"],
                localizer["EnrollmentNoticeSignature"])));
    }

    /// <inheritdoc />
    public Notification NewDateEscalation(string? language, string? title, DateTimeOffset startsAt, DateTimeOffset postponedAt)
        => Compose(language, () => new Notification(
            localizer["NewDateEscalationSubject"],
            Paragraphs(
                PendingClass(title, startsAt, postponedAt, Resolve(language)),
                localizer["NewDateEscalationReminded"],
                localizer["NewDateEscalationAction", publicSite.Value.LinkTo("/administration/replacements")],
                localizer["EnrollmentNoticeSignature"])));

    private string PendingClass(string? title, DateTimeOffset startsAt, DateTimeOffset postponedAt, CultureInfo culture)
        => string.IsNullOrWhiteSpace(title)
            ? localizer["NewDatePendingUntitled", Day(startsAt, culture), Time(startsAt, culture), Day(postponedAt, culture)]
            : localizer["NewDatePending", title, Day(startsAt, culture), Time(startsAt, culture), Day(postponedAt, culture)];

    /// <inheritdoc />
    public Notification OccurrenceDeclinedForTheTrainer(
        string? language, string recipient, string participant, string? title, NoticeSchedule declined)
        => OfADeclinedClass(language, recipient, declined, (day, from, to) => (
            localizer["OccurrenceDeclinedForTheTrainerSubject", day],
            [
                title is null
                    ? localizer["OccurrenceDeclinedForTheTrainerBodyUntitled", participant, day, from, to]
                    : localizer["OccurrenceDeclinedForTheTrainerBody", participant, title, day, from, to],
                localizer["OccurrenceDeclinedForTheTrainerOthers"]
            ]));

    /// <inheritdoc />
    public Notification OccurrenceDeclineConfirmed(
        string? language, string recipient, string? title, NoticeSchedule declined, bool seatHasAPrice)
        => OfADeclinedClass(language, recipient, declined, (day, from, to) => (
            localizer["OccurrenceDeclineConfirmedSubject", day],
            [
                title is null
                    ? localizer["OccurrenceDeclineConfirmedBodyUntitled", day, from, to]
                    : localizer["OccurrenceDeclineConfirmedBody", title, day, from, to],
                localizer["OccurrenceDeclineConfirmedOthers"],
                .. seatHasAPrice ? [localizer["OccurrenceDeclineConfirmedRefund"]] : Array.Empty<string>()
            ]));

    private Notification OfADeclinedClass(
        string? language,
        string recipient,
        NoticeSchedule declined,
        Func<string, string, string, (string Subject, string[] Body)> words)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(declined);

        var culture = Resolve(language);
        return Compose(language, () =>
        {
            var (subject, body) = words(
                Day(declined.StartsAt, culture), Time(declined.StartsAt, culture), Time(declined.EndsAt, culture));
            return new Notification(subject, Paragraphs(
            [
                localizer["EnrollmentNoticeGreeting", recipient],
                .. body,
                localizer["EnrollmentNoticeSignature"]
            ]));
        });
    }

    /// <inheritdoc />
    public Notification BreakRequestedForTheTrainer(
        string? language, string recipient, string participant, BreakNotice requested, Guid trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(requested);

        return Compose(language, () => new Notification(
            localizer["BreakRequestedSubject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                requested.Title is null
                    ? localizer["BreakRequestedBodyUntitled", participant]
                    : localizer["BreakRequestedBody", participant, requested.Title],
                ClassesOf(requested, Resolve(language)),
                localizer["BreakRequestedAction", publicSite.Value.LinkTo($"/sessions/{trainingSessionId}")],
                localizer["EnrollmentNoticeSignature"])));
    }

    /// <inheritdoc />
    public Notification BreakDecided(string? language, string recipient, BreakNotice decided, bool approved)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(decided);

        var answer = approved ? "BreakApproved" : "BreakRefused";
        return Compose(language, () => new Notification(
            localizer[$"{answer}Subject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                decided.Title is null ? localizer[$"{answer}BodyUntitled"] : localizer[$"{answer}Body", decided.Title],
                ClassesOf(decided, Resolve(language)),
                localizer[$"{answer}Next"],
                localizer["EnrollmentNoticeSignature"])));
    }

    /// <inheritdoc />
    public Notification ReturnedFromBreakForTheTrainer(
        string? language, string recipient, string participant, string? title, int restoredClasses, DateTimeOffset? nextStart)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer["ReturnedFromBreakSubject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                title is null
                    ? localizer["ReturnedFromBreakBodyUntitled", participant]
                    : localizer["ReturnedFromBreakBody", participant, title],
                nextStart is { } start
                    ? localizer["ReturnedFromBreakClasses", restoredClasses, Day(start, culture), Time(start, culture)]
                    : localizer["ReturnedFromBreakClassesUndated", restoredClasses],
                localizer["EnrollmentNoticeSignature"])));
    }

    private string ClassesOf(BreakNotice notice, CultureInfo culture)
        => localizer["BreakClasses", notice.MissedClasses,
            Day(notice.FirstMissedStart, culture), Time(notice.FirstMissedStart, culture),
            Day(notice.ReturnStart, culture), Time(notice.ReturnStart, culture)];

    /// <inheritdoc />
    public Notification MakeUpChanged(string? language, string recipient, MakeUpNotice changed, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(changed);

        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer[$"MakeUp{changed.Step}Subject"],
            Paragraphs(
            [
                localizer["EnrollmentNoticeGreeting", recipient],
                localizer[$"MakeUp{changed.Step}Body"],
                ClassesOf(changed, culture),
                // Only while the place waits for an answer: whoever confirmed chose their seat.
                .. changed is { Step: "Proposed" or "Moved", Seat: { } seat }
                    ? new string[] { localizer[seat == Remote ? "MakeUpHeldSeatRemote" : "MakeUpHeldSeatOnsite"] }
                    : [],
                .. changed.ConfirmBy is { } deadline
                    ? new string[] { localizer["MakeUpConfirmBy", Day(deadline, culture), Time(deadline, culture)] }
                    : [],
                localizer["MakeUpEnrollmentLink", publicSite.Value.LinkTo($"/account/enrollments/{enrollmentId}")],
                localizer["EnrollmentNoticeSignature"]
            ])));
    }

    /// <inheritdoc />
    public Notification MakeUpChangedForTheTrainer(string? language, string recipient, string participant, MakeUpNotice changed)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(changed);

        var culture = Resolve(language);
        var asksForAnAnswer = changed.Step is "Requested" or "Reopened";
        return Compose(language, () => new Notification(
            localizer[$"MakeUpTrainer{changed.Step}Subject"],
            Paragraphs(
            [
                localizer["EnrollmentNoticeGreeting", recipient],
                localizer[$"MakeUpTrainer{changed.Step}Body", participant],
                ClassesOf(changed, culture),
                .. asksForAnAnswer
                    ? new string[] { localizer["MakeUpTrainerAction", Day(changed.ClosesAt, culture), publicSite.Value.LinkTo("/make-ups")] }
                    : [],
                localizer["EnrollmentNoticeSignature"]
            ])));
    }

    private string ClassesOf(MakeUpNotice notice, CultureInfo culture)
    {
        var title = notice.Title is null ? string.Empty : $"{localizer["MakeUpTraining", notice.Title]}\n";
        var missed = localizer["MakeUpMissedClass", Day(notice.MissedStart, culture), Time(notice.MissedStart, culture)];
        var host = notice.HostStart is { } start
            ? $"\n{localizer["MakeUpHostClass", Day(start, culture), Time(start, culture)]}"
            : string.Empty;

        return $"{title}{missed}{host}";
    }

    /// <inheritdoc />
    public Notification ParticipantWithdrewForTheTrainer(string? language, string recipient, string participant, SeatNotice seat)
        => ForTheTrainer(
            language,
            recipient,
            seat,
            (day, time) => seat.Title is null
                ? (localizer["WithdrewForTheTrainerSubjectUntitled", day],
                   localizer["WithdrewForTheTrainerBodyUntitled", participant, day, time])
                : (localizer["WithdrewForTheTrainerSubject", seat.Title, day],
                   localizer["WithdrewForTheTrainerBody", participant, seat.Title, day, time]),
            () => seat.Title is null
                ? (localizer["WithdrewForTheTrainerSubjectPendingUntitled"],
                   localizer["WithdrewForTheTrainerBodyPendingUntitled", participant])
                : (localizer["WithdrewForTheTrainerSubjectPending", seat.Title],
                   localizer["WithdrewForTheTrainerBodyPending", participant, seat.Title]));

    /// <inheritdoc />
    public Notification EnrollmentConfirmed(string? language, string recipient, SeatNotice seat, AccessNotice? access, IReadOnlyList<MovedClassNotice> moved)
        => ForTheMember(
            language,
            recipient,
            seat,
            (day, time) => seat.Title is null
                ? (localizer["EnrollmentConfirmedSubjectUntitled", day],
                   [localizer["EnrollmentConfirmedBodyUntitled", day, time], SeatOf(seat.Seat), .. AccessOf(access), .. MovedClasses(moved, language), localizer["EnrollmentConfirmedNext"]])
                : (localizer["EnrollmentConfirmedSubject", seat.Title, day],
                   [localizer["EnrollmentConfirmedBody", seat.Title, day, time], SeatOf(seat.Seat), .. AccessOf(access), .. MovedClasses(moved, language), localizer["EnrollmentConfirmedNext"]]),
            // With no date set there is nothing to join yet, so the way in waits for the notice of
            // the new date (ADR 0186).
            () => seat.Title is null
                ? (localizer["EnrollmentConfirmedSubjectPendingUntitled"],
                   [localizer["EnrollmentConfirmedBodyPendingUntitled"], SeatOf(seat.Seat), localizer["EnrollmentConfirmedNext"]])
                : (localizer["EnrollmentConfirmedSubjectPending", seat.Title],
                   [localizer["EnrollmentConfirmedBodyPending", seat.Title], SeatOf(seat.Seat), localizer["EnrollmentConfirmedNext"]]));

    /// <inheritdoc />
    public Notification TrainerReplacement(string? language, string recipient, string? title, string outcome, DateTimeOffset firstStart)
    {
        return Compose(language, () =>
        {
            var culture = CultureInfo.CurrentUICulture;
            var dates = $"{Day(firstStart, culture)} {Time(firstStart, culture)}";
            var subject = outcome switch
            {
                "Pending" => localizer["ReplacementPending"],
                "Accepted" => localizer["ReplacementAccepted"],
                "Declined" => localizer["ReplacementDeclined"],
                "Unavailable" => localizer["ReplacementUnavailable"],
                "Expired" => localizer["ReplacementExpired"],
                "Postponed" => localizer["ReplacementPostponed"],
                "Withdrawn" => localizer["ReplacementWithdrawn"],
                "TakenBack" => localizer["ReplacementTakenBack"],
                "ReturnRequested" => localizer["ReplacementReturnRequested"],
                "ReturnAccepted" => localizer["ReplacementReturnAccepted"],
                "ReturnDeclined" => localizer["ReplacementReturnDeclined"],
                "ReturnExpired" => localizer["ReplacementReturnExpired"],
                "ReturnUnavailable" => localizer["ReplacementReturnUnavailable"],
                "ReturnWithdrawn" => localizer["ReplacementReturnWithdrawn"],
                "GivenUp" => localizer["ReplacementGivenUp"],
                _ => throw new ArgumentOutOfRangeException(nameof(outcome))
            };
            return new Notification(subject, Paragraphs(localizer["SessionCanceledGreeting", recipient],
                title ?? string.Empty, subject, dates,
                outcome is "GivenUp" ? localizer["ReplacementGivenUpNext"] : string.Empty,
                outcome is "Pending" or "ReturnRequested" or "GivenUp" ? publicSite.Value.LinkTo("/replacements").ToString() : string.Empty,
                localizer["SessionCanceledSignature"]));
        });
    }

    /// <inheritdoc />
    public Notification HeldClassPostponed(
        string? language, string recipient, string? title, DateTimeOffset startsAt, bool wasAskedBack)
    {
        return Compose(language, () =>
        {
            var culture = CultureInfo.CurrentUICulture;
            var subject = localizer["HeldClassPostponed"];
            return new Notification(subject, Paragraphs(localizer["SessionCanceledGreeting", recipient],
                title ?? string.Empty, subject, $"{Day(startsAt, culture)} {Time(startsAt, culture)}",
                localizer["HeldClassPostponedBody"],
                wasAskedBack ? localizer["HeldClassPostponedAnswer"] : string.Empty,
                localizer["SessionCanceledSignature"]));
        });
    }

    /// <inheritdoc />
    public Notification HeldClassesCanceled(
        string? language, string recipient, string? title, IReadOnlyList<DateTimeOffset> starts, bool wasAskedBack)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(starts);
        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer["HeldClassesCanceledSubject"],
            Paragraphs(
            [
                localizer["SessionCanceledGreeting", recipient],
                string.IsNullOrWhiteSpace(title)
                    ? localizer["HeldClassesCanceledBodyUntitled"]
                    : localizer["HeldClassesCanceledBody", title],
                .. starts.Select(startsAt =>
                    localizer["HeldClassesCanceledClass", Day(startsAt, culture), Time(startsAt, culture)].Value),
                localizer["HeldClassesCanceledFree"],
                .. wasAskedBack ? [localizer["HeldClassesCanceledAnswer"]] : Array.Empty<string>(),
                localizer["SessionCanceledSignature"]
            ])));
    }

    /// <inheritdoc />
    public Notification EnrollmentRefused(
        string? language, string recipient, string? title, Guid? trainerId, bool seatHasAPrice)
        => Compose(language, () => new Notification(
            localizer["EnrollmentRefusedSubject"],
            Paragraphs(
            [
                localizer["SessionCanceledGreeting", recipient],
                title is null ? localizer["EnrollmentRefusedUntitled"] : localizer["EnrollmentRefusedBody", title],
                .. seatHasAPrice ? [localizer["EnrollmentRefusedRefund"]] : Array.Empty<string>(),
                .. trainerId is { } reachable
                    ? [localizer["EnrollmentRefusedContact", publicSite.Value.LinkTo($"/catalog/trainers/{reachable}")]]
                    : Array.Empty<string>(),
                localizer["SessionCanceledSignature"]
            ])));

    /// <inheritdoc />
    public Notification WithdrawalConfirmed(
        string? language, string recipient, SeatNotice seat, WithdrawalRefundNotice? refund)
    {
        var culture = Resolve(language);

        return ForTheMember(
            language,
            recipient,
            seat,
            (day, time) => seat.Title is null
                ? (localizer["WithdrawalConfirmedSubjectUntitled", day],
                   [localizer["WithdrawalConfirmedBodyUntitled", day, time], .. Refund(), localizer["WithdrawalConfirmedNext"]])
                : (localizer["WithdrawalConfirmedSubject", seat.Title, day],
                   [localizer["WithdrawalConfirmedBody", seat.Title, day, time], .. Refund(), localizer["WithdrawalConfirmedNext"]]),
            () => seat.Title is null
                ? (localizer["WithdrawalConfirmedSubjectPendingUntitled"],
                   [localizer["WithdrawalConfirmedBodyPendingUntitled"], .. Refund(), localizer["WithdrawalConfirmedNext"]])
                : (localizer["WithdrawalConfirmedSubjectPending", seat.Title],
                   [localizer["WithdrawalConfirmedBodyPending", seat.Title], .. Refund(), localizer["WithdrawalConfirmedNext"]]));

        // Read once the reader's language is in force, as every sentence around it is.
        string[] Refund() => refund switch
        {
            null => [],
            { AmountDue: { } amount } => [localizer["WithdrawalConfirmedRefundDue", amount.ToString("N2", culture)]],
            _ => [localizer["WithdrawalConfirmedNoRefund"]]
        };
    }

    /// <inheritdoc />
    public Notification ParticipantChangedSeatForTheTrainer(string? language, string recipient, string participant, SeatChangeNotice change)
        => OfASeatChange(language, recipient, change, (day, from, to) => (
            change.Title is null
                ? localizer["SeatChangedForTheTrainerSubjectUntitled", day]
                : localizer["SeatChangedForTheTrainerSubject", change.Title, day],
            [
                change.Title is null
                    ? localizer["SeatChangedForTheTrainerBodyUntitled", participant, day, from, to]
                    : localizer["SeatChangedForTheTrainerBody", participant, change.Title, day, from, to],
                change.Seat == Remote
                    ? localizer["SeatChangedForTheTrainerNowRemote"]
                    : localizer["SeatChangedForTheTrainerNowOnsite"],
                localizer["SeatChangedForTheTrainerRoom", change.RoomSeatsTaken, change.RoomSeats]
            ]));

    /// <inheritdoc />
    public Notification SeatChangeConfirmed(string? language, string recipient, SeatChangeNotice change, DateTimeOffset? changesUntil, AccessNotice? movedTo)
    {
        var culture = Resolve(language);

        return OfASeatChange(language, recipient, change, (day, from, to) => (
            change.Title is null
                ? localizer["SeatChangeConfirmedSubjectUntitled", day]
                : localizer["SeatChangeConfirmedSubject", change.Title, day],
            [
                change.Title is null
                    ? localizer["SeatChangeConfirmedBodyUntitled", day, from, to]
                    : localizer["SeatChangeConfirmedBody", change.Title, day, from, to],
                change.Seat == Remote
                    ? localizer["SeatChangeConfirmedSeatRemote"]
                    : localizer["SeatChangeConfirmedSeatOnsite"],
                .. movedTo is null ? Array.Empty<string>() : [localizer["SeatChangeConfirmedMoved"], .. AccessOf(movedTo)],
                .. changesUntil is { } until
                    ? [localizer["SeatChangeConfirmedNext", Day(until, culture), Time(until, culture)]]
                    : Array.Empty<string>()
            ]));
    }

    /// <inheritdoc />
    public Notification RemoteRoomChanged(string? language, string recipient, string? title, AccessNotice room)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(room);

        return Compose(language, () => new Notification(
            title is null
                ? localizer["RemoteRoomChangedSubjectUntitled"]
                : localizer["RemoteRoomChangedSubject", title],
            Paragraphs(
            [
                localizer["EnrollmentNoticeGreeting", recipient],
                title is null
                    ? localizer["RemoteRoomChangedBodyUntitled"]
                    : localizer["RemoteRoomChangedBody", title],
                .. AccessOf(room),
                localizer["EnrollmentNoticeSignature"]
            ])));
    }

    /// <inheritdoc />
    public Notification OccurrenceReminder(string? language, string recipient, OccurrenceReminderNotice reminder, AccessNotice? access)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(reminder);

        var culture = Resolve(language);

        return Compose(language, () =>
        {
            var day = Day(reminder.Schedule.StartsAt, culture);
            var from = Time(reminder.Schedule.StartsAt, culture);
            var to = Time(reminder.Schedule.EndsAt, culture);

            return new Notification(
                reminder.Title is null
                    ? localizer["OccurrenceReminderSubjectUntitled", day, from]
                    : localizer["OccurrenceReminderSubject", reminder.Title, day, from],
                Paragraphs(
                [
                    localizer["EnrollmentNoticeGreeting", recipient],
                    reminder.Title is null
                        ? localizer["OccurrenceReminderBodyUntitled", day, from, to]
                        : localizer["OccurrenceReminderBody", reminder.Title, day, from, to],
                    .. reminder.Days > 1 ? [localizer["OccurrenceReminderDay", reminder.Day, reminder.Days]] : Array.Empty<string>(),
                    SeatOf(reminder.Seat),
                    .. AccessOf(access),
                    .. reminder.Trainer is { } trainer ? [localizer["OccurrenceReminderTrainer", trainer]] : Array.Empty<string>(),
                    localizer["OccurrenceReminderNext"],
                    localizer["EnrollmentNoticeSignature"]
                ]));
        });
    }

    // The trainer's two notices share their frame: the greeting, what happened, then the seats of
    // that kind as the change left them (ADR 0136). Each names its own words at the call, so every
    // key stays a literal the localization rule checks.
    private Notification ForTheTrainer(
        string? language,
        string recipient,
        SeatNotice seat,
        Func<string, string, (string Subject, string WhatHappened)> words,
        Func<(string Subject, string WhatHappened)> wordsWhileDatesArePending)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(seat);

        var culture = Resolve(language);

        return Compose(language, () =>
        {
            // A session whose every occurrence awaits a new date has no day to name (ADR 0186).
            var (subject, whatHappened) = seat.StartsAt is { } startsAt
                ? words(Day(startsAt, culture), Time(startsAt, culture))
                : wordsWhileDatesArePending();

            return new Notification(
                subject,
                Paragraphs(
                    localizer["EnrollmentNoticeGreeting", recipient],
                    whatHappened,
                    // A remote seat is counted against no capacity (ADR 0141), even in a fact staged
                    // while a remote room still had one.
                    seat.Seat != Remote && seat.Seats is { } seats
                        ? localizer["EnrollmentNoticeSeatsOnsite", seat.SeatsTaken, seats]
                        : localizer["EnrollmentNoticeSeatsRemote", seat.SeatsTaken],
                    localizer["EnrollmentNoticeSignature"]));
        });
    }

    // The member's two confirmations share theirs: the greeting, what was recorded and what to
    // know next, and the signature.
    private Notification ForTheMember(
        string? language,
        string recipient,
        SeatNotice seat,
        Func<string, string, (string Subject, string[] WhatWasRecorded)> words,
        Func<(string Subject, string[] WhatWasRecorded)> wordsWhileDatesArePending)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(seat);

        var culture = Resolve(language);

        return Compose(language, () =>
        {
            // A session whose every occurrence awaits a new date has no day to name (ADR 0186).
            var (subject, whatWasRecorded) = seat.StartsAt is { } startsAt
                ? words(Day(startsAt, culture), Time(startsAt, culture))
                : wordsWhileDatesArePending();

            return new Notification(
                subject,
                Paragraphs(
                [
                    localizer["EnrollmentNoticeGreeting", recipient],
                    .. whatWasRecorded,
                    localizer["EnrollmentNoticeSignature"]
                ]));
        });
    }

    // The two notices of a seat changed for one day share their frame: the greeting, what changed
    // on the day the words are handed, and the signature (ADR 0143). Each names its own words at
    // the call, so every key stays a literal the localization rule checks.
    private Notification OfASeatChange(
        string? language,
        string recipient,
        SeatChangeNotice change,
        Func<string, string, string, (string Subject, string[] WhatChanged)> words)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(change);

        var culture = Resolve(language);

        return Compose(language, () =>
        {
            var (subject, whatChanged) = words(
                Day(change.Day.StartsAt, culture), Time(change.Day.StartsAt, culture), Time(change.Day.EndsAt, culture));

            return new Notification(
                subject,
                Paragraphs(
                [
                    localizer["EnrollmentNoticeGreeting", recipient],
                    .. whatChanged,
                    localizer["EnrollmentNoticeSignature"]
                ]));
        });
    }

    // How to get in from the seat: the remote room when the seat is there, the place otherwise,
    // each with what to know first (ADR 0138).
    private string[] AccessOf(AccessNotice? access) => access switch
    {
        null or { RemoteUrl: null, Street: null } => [],
        { RemoteUrl: { } url } =>
        [
            localizer["EnrollmentConfirmedRemoteRoom", url],
            .. access.RemoteInstructions is { } before ? [localizer["EnrollmentConfirmedBeforeJoining", before]] : Array.Empty<string>()
        ],
        _ =>
        [
            access.VenueName is { } venue
                ? localizer["EnrollmentConfirmedPlace", venue, access.Street ?? string.Empty, access.PostalCode ?? string.Empty, access.City ?? string.Empty]
                : localizer["EnrollmentConfirmedPlaceUnnamed", access.Street ?? string.Empty, access.PostalCode ?? string.Empty, access.City ?? string.Empty],
            .. access.OnsiteInstructions is { } getIn ? [localizer["EnrollmentConfirmedGettingIn", getIn]] : Array.Empty<string>()
        ]
    };

    private string SeatOf(string seat) =>
        seat == Remote
            ? localizer["EnrollmentConfirmedSeatRemote"]
            : localizer["EnrollmentConfirmedSeatOnsite"];

    /// <inheritdoc />
    public Notification OccurrenceRescheduled(
        string? language,
        string recipient,
        string? title,
        NoticeSchedule previous,
        NoticeSchedule moved,
        string reason,
        bool overlaps = false,
        string? travel = null,
        bool mayDecline = false,
        bool seatHasAPrice = false)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(moved);
        ArgumentNullException.ThrowIfNull(reason);

        var blanks = Moves(previous, moved, Resolve(language));

        return Compose(language, () => new Notification(
            localizer["OccurrenceRescheduledSubject"],
            Paragraphs(
            [
                localizer["OccurrenceRescheduledGreeting", recipient],
                title is null
                    ? localizer["OccurrenceRescheduledBodyUntitled", [.. blanks]]
                    : localizer["OccurrenceRescheduledBody", [title, .. blanks]],
                reason == "Unforeseen"
                    ? localizer["OccurrenceRescheduledUnforeseen"]
                    : localizer["OccurrenceRescheduledPlanned"],
                overlaps
                    ? localizer["OccurrenceRescheduledConflict"]
                    : travel is null
                        ? localizer["OccurrenceRescheduledEnrollment"]
                        : localizer["OccurrenceRescheduledTravel", travel],
                .. mayDecline
                    ? [localizer[seatHasAPrice ? "OccurrenceRescheduledDecline" : "OccurrenceRescheduledDeclineFree"]]
                    : Array.Empty<string>()
            ])));
    }

    // The six blanks of a moved day: its old date and hours, then its new ones.
    private static string[] Moves(NoticeSchedule previous, NoticeSchedule moved, CultureInfo culture) =>
    [
        Day(previous.StartsAt, culture),
        Time(previous.StartsAt, culture),
        Time(previous.EndsAt, culture),
        Day(moved.StartsAt, culture),
        Time(moved.StartsAt, culture),
        Time(moved.EndsAt, culture)
    ];

    // The one sentence of a cancellation notice that depends on its cause, as the decided text
    // words it (OPEN-20): a whole sentence per cause, neutral by design, so that a trainer's
    // suspension reads as "no longer able to deliver this session" and is never revealed. A
    // closed list of the domain's seven causes, so each key is written where the translation rules
    // can read it; a name this list does not know yet reads as circumstances beyond our control
    // rather than failing the notice.
    private string BecauseOf(string cause) => cause switch
    {
        "TrainerUnavailable" => localizer["SessionCanceledBecauseTrainerUnavailable"],
        "VenueUnavailable" => localizer["SessionCanceledBecauseVenueUnavailable"],
        "InsufficientDemand" or "BelowMinimum" => localizer["SessionCanceledBecauseTooFewParticipants"],
        "TrainingWithdrawn" => localizer["SessionCanceledBecauseTrainingWithdrawn"],
        "TrainerWithdrawn" => localizer["SessionCanceledBecauseTrainerWithdrawn"],
        _ => localizer["SessionCanceledBecauseOther"]
    };

    // A day and a time as the clocks in Brussels read them, where every session takes place,
    // written the way the reader's language writes them: the culture the words are read in.
    private static string Day(DateTimeOffset instant, CultureInfo culture) =>
        TimeZoneInfo.ConvertTime(instant, Brussels).ToString("D", culture);

    private static string Time(DateTimeOffset instant, CultureInfo culture) =>
        TimeZoneInfo.ConvertTime(instant, Brussels).ToString("t", culture);

    // A removal costs a warning, a warning that starts a suspension, or nothing more during one. When everything had
    // already ended as the email left, there is nothing to say (ADR 0225).
    private IEnumerable<string> CostOfTheRemoval(CommentWarningNotice warning, CultureInfo culture)
    {
        if (warning.SuspendedUntil is { } suspendedUntil)
        {
            var end = NextWholeMinute(suspendedUntil);
            yield return warning.WarningEndsAt is null
                ? localizer["CommentRemovedDuringSuspension", Day(end, culture), DeadlineTime(end, culture)]
                : localizer["CommentRemovedSuspension", warning.ActiveWarnings, Day(end, culture), DeadlineTime(end, culture)];
        }
        else if (warning.WarningEndsAt is { } warningEndsAt)
        {
            var end = NextWholeMinute(warningEndsAt);
            yield return localizer["CommentRemovedWarning",
                warning.ActiveWarnings, warning.Limit, Day(end, culture), DeadlineTime(end, culture)];
        }
    }

    // An end between two minutes reads as the next one, so nobody is refused at the time they read.
    private static DateTimeOffset NextWholeMinute(DateTimeOffset instant)
        => instant.Ticks % TimeSpan.TicksPerMinute is var beyond and > 0
            ? instant.AddTicks(TimeSpan.TicksPerMinute - beyond)
            : instant;

    // The seconds are left out, so a deadline never reads later than it is. In the hour that happens twice when
    // the clocks go back, the offset says which one is meant.
    private static string DeadlineTime(DateTimeOffset instant, CultureInfo culture) =>
        Brussels.IsAmbiguousTime(instant)
            ? $"{Time(instant, culture)} {TimeZoneInfo.ConvertTime(instant, Brussels).ToString("zzz", culture)}"
            : Time(instant, culture);

    /// <summary>Describes the canceled session in the first paragraph of its notice.</summary>
    private string CancellationOpening(
        string? title, DateTimeOffset startsAt, CultureInfo culture, SessionCancellationDelivery? delivery)
    {
        var online = localizer["SessionCanceledOnline"].Value;
        var suffix = delivery switch
        {
            { Venue: { } venue, Online: true } => $" ({venue} / {online})",
            { Venue: { } venue } => $" ({venue})",
            { Online: true } => $" ({online})",
            _ => string.Empty
        };

        return title is null
            ? localizer["SessionCanceledBodyUntitled", Day(startsAt, culture), Time(startsAt, culture), suffix]
            : localizer["SessionCanceledBody", title, Day(startsAt, culture), Time(startsAt, culture), suffix];
    }

    private string[] CancellationRefund(decimal? fullRefundDue, decimal? partialRefundDue, CultureInfo culture) => fullRefundDue switch
    {
        null when partialRefundDue is { } partial => [localizer["SessionCanceledPartialRefundDue", partial.ToString("N2", culture)]],
        null => [],
        0 => [localizer["SessionCanceledFree"]],
        { } amount => [localizer["SessionCanceledRefundDue", amount.ToString("N2", culture)]]
    };

    /// <summary>Joins the paragraphs of a plain-text body.</summary>
    private static string Paragraphs(params string[] paragraphs) =>
        string.Join(Break, paragraphs);

    /// <summary>
    /// Runs a composition with the reader's culture pinned, and puts back whatever was there.
    /// </summary>
    private static T Compose<T>(string? language, Func<T> compose)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = Resolve(language);

        try
        {
            return compose();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    /// <summary>
    /// The culture to compose in, or the default when the account named none this framework knows.
    /// </summary>
    /// <remarks>
    /// Two silences arrive here and both mean the same thing: an account that never chose a
    /// language, and a code the framework cannot parse. An outbox row is retried for days, and a
    /// message that would rather arrive in English than poison the delivery falls back instead of
    /// throwing. This is the one place in the application that names the default, which is why the
    /// read port passes its <see langword="null"/> through rather than filling it (ADR 0091).
    /// </remarks>
    private static CultureInfo Resolve(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return CultureInfo.GetCultureInfo(SupportedLanguages.Default);
        }

        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.GetCultureInfo(SupportedLanguages.Default);
        }
    }

    /// <inheritdoc />
    public Notification SeatOffered(string? language, string recipient, string? title, SeatOfferDetails offer)
    {
        ArgumentNullException.ThrowIfNull(offer);

        var culture = Resolve(language);
        return Compose(language, () =>
        {
            if (offer.OpensToEverybodyAt is { } opensAt)
            {
                return PrioritySeatOffered(recipient, title, offer, opensAt, culture);
            }

            // A late invitation may reach a member who never waited, so it names what is lost only if they were
            // waiting (ENR-61). A remote seat costs nothing: it is on no waiting list (WAI-01).
            string[] cost = offer switch
            {
                { Remote: true } => [],
                { LateInvitation: true } => [localizer["LateSeatOfferedConsequence"]],
                _ => [localizer["SeatOfferedConsequence"]]
            };

            return new Notification(
                localizer[offer.Remote ? "RemoteSeatOfferedSubject" : "SeatOfferedSubject"],
                Paragraphs(
                [
                    localizer["SessionCanceledGreeting", recipient],
                    offer.StartsAt is { } startsAt
                        ? localizer[offer.Remote ? "RemoteSeatOfferedBody" : "SeatOfferedBody", title ?? offer.SessionId.ToString(), Day(startsAt, culture),
                            Time(startsAt, culture), offer.AmountIncludingVat.ToString("N2", culture),
                            Day(offer.Deadline, culture), DeadlineTime(offer.Deadline, culture)]
                        : localizer["SeatOfferedBodyPending", title ?? offer.SessionId.ToString(),
                            offer.AmountIncludingVat.ToString("N2", culture),
                            Day(offer.Deadline, culture), DeadlineTime(offer.Deadline, culture)],
                    publicSite.Value.LinkTo($"/waiting-list/{offer.SessionId}/{offer.EntryId}").ToString(),
                    .. cost,
                    localizer["SessionCanceledSignature"]
                ]));
        });
    }

    // A seat held before the opening is always in the room, and refusing it ends all their requests for the training.
    private Notification PrioritySeatOffered(
        string recipient, string? title, SeatOfferDetails offer, DateTimeOffset opensAt, CultureInfo culture)
    {
        var training = title ?? offer.SessionId.ToString();
        var price = offer.AmountIncludingVat.ToString("N2", culture);

        return new Notification(
            localizer["PrioritySeatOfferedSubject"],
            Paragraphs(
                localizer["SessionCanceledGreeting", recipient],
                offer.StartsAt is { } startsAt
                    ? localizer["PrioritySeatOfferedBody", training, Day(startsAt, culture), Time(startsAt, culture), price]
                    : localizer["PrioritySeatOfferedBodyPending", training, price],
                localizer["PrioritySeatOfferedDeadline", Day(offer.Deadline, culture), DeadlineTime(offer.Deadline, culture)],
                publicSite.Value.LinkTo($"/waiting-list/{offer.SessionId}/{offer.EntryId}").ToString(),
                localizer["PrioritySeatOfferedConsequence", Day(opensAt, culture), Time(opensAt, culture)],
                localizer["SessionCanceledSignature"]));
    }

    /// <inheritdoc />
    public Notification ReconfirmationInvitation(string? language, string recipient, string? title, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        var culture = Resolve(language);
        return Compose(language, () => new Notification(
            localizer["ReconfirmationSubject"],
            Paragraphs(
                localizer["EnrollmentNoticeGreeting", recipient],
                localizer["ReconfirmationClass", title ?? localizer["ReconfirmationUntitled"].Value, Day(startsAt, culture), Time(startsAt, culture)],
                localizer["ReconfirmationAction"],
                localizer["EnrollmentNoticeSignature"])));
    }
}
