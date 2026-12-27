namespace TrainingHub.Shared.Application.Notifications;

/// <summary>
/// The finished words of one notice: what a mail client shows in its list, and what it shows when
/// the message is opened.
/// </summary>
/// <param name="Subject">The subject line.</param>
/// <param name="Body">The plain-text body.</param>
public sealed record Notification(string Subject, string Body);

/// <summary>
/// Writes this application's outbound prose, in the language its reader asked for.
/// </summary>
/// <remarks>
/// The presenter half of the email mechanics whose gateway half is <see cref="IEmailSender"/>: a
/// consumer hands over facts — a language, a name, a link, a reason — and receives finished prose
/// it never inspects. The application layer knows no language, exactly as it knows no URL and no
/// SMTP host (ADR 0090, generalized to every notice by ADR 0091).
/// <para>
/// Every consumer that sends an email uses this port to compose the subject and body.
/// </para>
/// <para>
/// Every method takes the language first, and every caller passes the language it read where it
/// read the recipient's address. <see langword="null"/> is a legitimate answer — an account that
/// never chose — and means the same as a code no culture matches: the implementation falls back to
/// the application's default rather than refusing, because a message would rather arrive in
/// English than poison an outbox row for days.
/// </para>
/// </remarks>
public interface INotificationComposer
{
    /// <summary>Summarizes a schedule change without personal details or access instructions.</summary>
    string RescheduleText(string? language, DateTimeOffset previousStart, DateTimeOffset newStart);

    /// <summary>Warns a participant that an occurrence is postponed with no new date yet.</summary>
    Notification OccurrencePostponed(string? language, string recipient, string? title, DateTimeOffset startsAt);

    /// <summary>Summarizes the undated postponement for a simulated text, without the recipient's name.</summary>
    string OccurrencePostponedText(string? language, string? title, DateTimeOffset startsAt);

    /// <summary>
    /// Tells a participant that one class is canceled, why, that the other classes go on and, unless
    /// the session is free, that its share of the price is owed to them.
    /// </summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, when it is known.</param>
    /// <param name="startsAt">When the class was to start.</param>
    /// <param name="cause">The name of the cancellation cause.</param>
    /// <param name="seatHasAPrice">Whether they agreed to a price, and are therefore owed a share of it (FIN-02).</param>
    Notification OccurrenceCanceled(
        string? language, string recipient, string? title, DateTimeOffset startsAt, string cause, bool seatHasAPrice);

    /// <summary>Summarizes the canceled class for a simulated text, without the recipient's name.</summary>
    string OccurrenceCanceledText(string? language, string? title, DateTimeOffset startsAt);

    /// <summary>Tells a trainer that a class they were to teach, or are responsible for, is canceled.</summary>
    /// <param name="language">The language the trainer reads.</param>
    /// <param name="recipient">The trainer's name.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="startsAt">When the class was to begin.</param>
    /// <param name="cause">The name of the cancellation cause.</param>
    /// <param name="wasAskedBack">Whether the cancellation ended a request to this trainer to give the class back.</param>
    Notification OccurrenceCanceledForItsTrainer(
        string? language, string recipient, string? title, DateTimeOffset startsAt, string cause, bool wasAskedBack);

    /// <summary>Tells a participant expected in the room that one class is held in another place.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, when it is known.</param>
    /// <param name="moved">The class and where it is held now.</param>
    /// <param name="mayFollowRemotely">Whether they may follow it remotely instead.</param>
    /// <param name="travel">The short journeys the new place leaves them, or <see langword="null"/>.</param>
    Notification OccurrenceVenueChanged(
        string? language, string recipient, string? title, MovedClassNotice moved, bool mayFollowRemotely, string? travel);

    /// <summary>Tells a trainer that a class they teach, or are responsible for, is held in another place.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, when it is known.</param>
    /// <param name="moved">The class and where it is held now.</param>
    /// <param name="requestsToCheck">
    /// Whether a participant's request has to be checked in the new place. The letter says that much
    /// and sends the trainer to the site: what is asked, and by whom, never enters a mailbox (ADR 0202).
    /// </param>
    Notification OccurrenceVenueChangedForItsTrainer(
        string? language, string recipient, string? title, MovedClassNotice moved, bool requestsToCheck);

    /// <summary>Reassures a confirmed participant whose session continues after a training leaves the catalog.</summary>
    Notification SessionMaintained(string? language, string recipient, string? title, DateTimeOffset startsAt);

    /// <summary>
    /// Thanks a member for their enrollment after the session ends and, for whoever is invited to its survey,
    /// asks for their opinion in the same notice (ADR 0220).
    /// </summary>
    Notification SessionCompleted(string? language, string recipient, FeedbackNotice? feedback);

    /// <summary>
    /// Reminds a participant who has not answered the survey of their session that it closes within a day (ADR 0221).
    /// </summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when the catalog no longer has it.</param>
    /// <param name="feedback">Where they answer, and until when.</param>
    Notification FeedbackReminder(string? language, string recipient, string? title, FeedbackNotice feedback);

    /// <summary>
    /// Tells a member that the administration removed their answer to a survey, and what the removal costs them (ADR 0225).
    /// </summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The member's name, as the greeting should say it.</param>
    /// <param name="warning">The comment that led to it, and what counts against them since that decision.</param>
    Notification CommentRemoved(string? language, string recipient, CommentWarningNotice warning);

    /// <summary>Welcomes a trainer whose account has just been created.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    Notification Welcome(string? language, string recipient);

    /// <summary>Invites an account to prove the address it registered with.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="username">The account's username, for the greeting.</param>
    /// <param name="link">The absolute address of the verification page.</param>
    Notification VerificationLink(string? language, string username, string link);

    /// <summary>Warns the address a trainer's profile just moved away from.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="newContactEmail">The address the profile now publishes.</param>
    Notification ContactEmailChanged(string? language, string newContactEmail);

    /// <summary>Confirms that an account, and everything it held, is gone.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="username">The username the account had, for the greeting.</param>
    /// <param name="wasTrainer">
    /// Whether the account was somebody's trainer, which decides whether the farewell speaks of
    /// trainings and teaching (ADR 0158).
    /// </param>
    Notification AccountErased(string? language, string username, bool wasTrainer);

    /// <summary>Tells an account its password has just changed.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="username">The account's username, for the greeting.</param>
    Notification PasswordChanged(string? language, string username);

    /// <summary>Carries the link that lets a forgotten password be replaced.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="username">The account's username, for the greeting.</param>
    /// <param name="link">The absolute address of the reset page.</param>
    /// <param name="lifetime">How long the link stays valid, as the store stamped it.</param>
    Notification PasswordResetLink(string? language, string username, string link, TimeSpan lifetime);

    /// <summary>Tells a trainer they have been suspended, and why.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="reason">The reason the administrator wrote.</param>
    Notification Suspension(string? language, string recipient, string reason);

    /// <summary>Tells a trainer their suspension has been lifted.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    Notification Reinstatement(string? language, string recipient);

    /// <summary>Tells a trainer one of their trainings has been withheld, and why.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="title">The title of the training that was withheld.</param>
    /// <param name="reason">The reason the administrator wrote.</param>
    Notification Withholding(string? language, string recipient, string title, string reason);

    /// <summary>Tells a trainer that a training they gave away now belongs to a colleague.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The former owner's name, as the greeting should say it.</param>
    /// <param name="title">The title of the training that changed hands.</param>
    /// <param name="newOwner">
    /// The name of the trainer who now owns it, or <see langword="null"/> when their account is gone.
    /// </param>
    Notification TrainingHandedOver(string? language, string recipient, string title, string? newOwner);

    /// <summary>Tells a trainer that a colleague handed them a training.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The new owner's name, as the greeting should say it.</param>
    /// <param name="title">The title of the training that changed hands.</param>
    /// <param name="formerOwner">
    /// The name of the trainer who gave it, or <see langword="null"/> when their account is gone.
    /// </param>
    Notification TrainingReceived(string? language, string recipient, string title, string? formerOwner);

    /// <summary>Carries a visitor's message to the trainer they wrote to.</summary>
    /// <remarks>
    /// The one notice that forwards somebody else's words. <paramref name="message"/> is passed
    /// through untouched and never translated: it is the visitor's, in whatever language they
    /// chose to write it, and the words around it are the trainer's.
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="sender">The visitor's name, as they gave it.</param>
    /// <param name="senderEmailAddress">The address an answer goes to.</param>
    /// <param name="message">What the visitor wrote.</param>
    /// <param name="about">
    /// The title of the training they were reading, or <see langword="null"/> when they wrote from
    /// the trainer's own page.
    /// </param>
    Notification ContactMessage(
        string? language,
        string recipient,
        string sender,
        string senderEmailAddress,
        string message,
        string? about);

    /// <summary>Tells a participant that a session they enrolled in has been called off, and why.</summary>
    /// <remarks>
    /// It follows the text decided for this notice (OPEN-20): one neutral sentence per cause, which
    /// never reveals a sanction, and never the note a trainer may have written (ADR 0132). The time
    /// is written as the clocks in Brussels read it, where every session of this product takes place.
    /// It confirms the enrollment ended with the session (ADR 0135) and states the full refund
    /// due when known, without announcing a payment. It links to the training's public page,
    /// or to the catalog when the training is not on offer (ADR 0137, NOT-18).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="firstName">The participant's first name, or null for a greeting without a name.</param>
    /// <param name="title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
    /// <param name="offeredTrainingId">The session's training, whose public page the notice links to, or
    /// <see langword="null"/> when it is not on offer and has no page to show.</param>
    /// <param name="startsAt">When the session's first day was to begin.</param>
    /// <param name="cause">The name of the cancellation cause, such as <c>TrainerUnavailable</c>.</param>
    /// <param name="delivery">How the session was to be delivered, if known.</param>
    /// <param name="fullRefundDue">The amount owed in euros including VAT, or null if no full refund is established.</param>
    /// <param name="partialRefundDue">Prorated amount in euros including VAT when only part of the teaching was delivered.</param>
    Notification SessionCanceled(
        string? language,
        string? firstName,
        string? title,
        Guid? offeredTrainingId,
        DateTimeOffset startsAt,
        string cause,
        SessionCancellationDelivery? delivery = null,
        decimal? fullRefundDue = null,
        decimal? partialRefundDue = null);

    /// <summary>Tells a trainer that the system has called off one of their sessions, and why.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
    /// <param name="startsAt">When the session's first day was to begin.</param>
    /// <param name="cause">The name of the cancellation cause, one the system records.</param>
    /// <param name="hadParticipants">
    /// Whether anybody held a seat, and is therefore told as well: a notice says so only when it is
    /// true, which a session canceled for its minimum often is not.
    /// </param>
    Notification SessionCanceledForItsTrainer(
        string? language,
        string recipient,
        string? title,
        DateTimeOffset startsAt,
        string cause,
        bool hadParticipants);

    /// <summary>Tells a participant that one day of a session they enrolled in has been moved.</summary>
    /// <remarks>
    /// Both schedules are written, as the clocks in Brussels read them, with the category of the
    /// move and never its note (ADR 0132).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
    /// <param name="previous">When the day was to take place.</param>
    /// <param name="moved">When it takes place instead.</param>
    /// <param name="reason">The name of the reschedule reason, <c>Planned</c> or <c>Unforeseen</c>.</param>
    /// <param name="overlaps">The new time conflicts with another commitment of this recipient.</param>
    /// <param name="travel">The short trips for this recipient alone.</param>
    /// <param name="mayDecline">This recipient may decline the new time until it starts (ADR 0196).</param>
    /// <param name="seatHasAPrice">Whether declining would leave them owed a share of a price (FIN-02).</param>
    Notification OccurrenceRescheduled(
        string? language,
        string recipient,
        string? title,
        NoticeSchedule previous,
        NoticeSchedule moved,
        string reason,
        bool overlaps = false,
        string? travel = null,
        bool mayDecline = false,
        bool seatHasAPrice = false);

    /// <summary>Tells a trainer that a member took a seat in one of their sessions.</summary>
    /// <remarks>
    /// It names the participant and says how many seats of that kind are now taken: what the
    /// trainer already reads in the list of participants, delivered when it changes (ADR 0136).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="seat">The session, the kind of seat and the seats as the change left them.</param>
    Notification ParticipantEnrolledForTheTrainer(string? language, string recipient, string participant, SeatNotice seat);

    /// <summary>Alerts the session trainer to a new participant's negative record in other sessions.</summary>
    /// <param name="language">The trainer's correspondence language.</param>
    /// <param name="recipient">The session trainer's name for the greeting.</param>
    /// <param name="participant">The participant's name.</param>
    /// <param name="count">The number of negative entries, without their details.</param>
    /// <param name="participantId">The participant's account ID for the history link.</param>
    Notification NegativeRecordAlert(string? language, string recipient, string participant, int count, Guid participantId);

    /// <summary>Tells a trainer about a permanent departure from an ongoing session.</summary>
    Notification ParticipantLeftForTheTrainer(
        string? language, string recipient, string participant, string? title, DateTimeOffset leftAt);

    /// <summary>Tells a trainer that rooms their session is booked in are closed, and which classes that concerns (ADR 0205).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="closure">The days, the session and its classes.</param>
    Notification RoomClosedForTheTrainer(string? language, string recipient, RoomClosureNotice closure);

    /// <summary>Reminds a trainer that a class they postponed still has no new date (ADR 0197).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="startsAt">When the class was to start.</param>
    /// <param name="postponedAt">When it was postponed.</param>
    /// <param name="trainingSessionId">The session, whose page sets the new date.</param>
    Notification NewDateReminder(
        string? language, string recipient, string? title, DateTimeOffset startsAt, DateTimeOffset postponedAt, Guid trainingSessionId);

    /// <summary>Tells the administration that a class still has no new date after its trainer was reminded (ADR 0197).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="startsAt">When the class was to start.</param>
    /// <param name="postponedAt">When it was postponed.</param>
    Notification NewDateEscalation(string? language, string? title, DateTimeOffset startsAt, DateTimeOffset postponedAt);

    /// <summary>Tells a trainer that a participant declined one class moved since they enrolled (ADR 0196).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="declined">The class as it was to take place when they declined it.</param>
    Notification OccurrenceDeclinedForTheTrainer(
        string? language, string recipient, string participant, string? title, NoticeSchedule declined);

    /// <summary>Confirms to a participant that they declined one class and keep the others (ADR 0196).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="declined">The class as it was to take place when they declined it.</param>
    /// <param name="seatHasAPrice">Whether they agreed to a price, and are therefore owed a share of it (FIN-02).</param>
    Notification OccurrenceDeclineConfirmed(
        string? language, string recipient, string? title, NoticeSchedule declined, bool seatHasAPrice);

    /// <summary>Asks a trainer to answer a participant's request for a break (ADR 0199).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="requested">The break asked for.</param>
    /// <param name="trainingSessionId">The session, whose page answers the request.</param>
    Notification BreakRequestedForTheTrainer(
        string? language, string recipient, string participant, BreakNotice requested, Guid trainingSessionId);

    /// <summary>Tells a participant whether their break was approved, and what it means for them (ADR 0199).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="decided">The break they asked for.</param>
    /// <param name="approved">Whether it was approved.</param>
    Notification BreakDecided(string? language, string recipient, BreakNotice decided, bool approved);

    /// <summary>Tells a trainer that a participant came back before the end of their break (ADR 0199).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="restoredClasses">How many classes they will attend after all.</param>
    /// <param name="nextStart">The start of the first one, or <see langword="null"/> when none has a date.</param>
    Notification ReturnedFromBreakForTheTrainer(
        string? language, string recipient, string participant, string? title, int restoredClasses, DateTimeOffset? nextStart);

    /// <summary>Tells a participant what became of the class they asked to make up (ADR 0200).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="changed">The step, among Proposed, Refused, Booked, Moved and Reopened.</param>
    /// <param name="enrollmentId">Their enrollment, whose page answers a proposal and gives the way in.</param>
    Notification MakeUpChanged(string? language, string recipient, MakeUpNotice changed, Guid enrollmentId);

    /// <summary>Tells a trainer that a participant asks to make up a class, or what became of it (ADR 0200).</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="changed">The step, among Requested, Booked, Canceled and Reopened.</param>
    Notification MakeUpChangedForTheTrainer(string? language, string recipient, string participant, MakeUpNotice changed);

    /// <summary>Tells a trainer that a participant gave their seat in one of their sessions back.</summary>
    /// <remarks>
    /// Only for a participant's own choice: a seat given back for an erased account is not announced
    /// (ADR 0136).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="seat">The session, the kind of seat and the seats as the change left them.</param>
    Notification ParticipantWithdrewForTheTrainer(string? language, string recipient, string participant, SeatNotice seat);

    /// <summary>Confirms to a member that they hold a seat in a session, and how to get in.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The member's name, as the greeting should say it.</param>
    /// <param name="seat">The session and the kind of seat they took.</param>
    /// <param name="access">
    /// How to get in from that seat, or <see langword="null"/> when there is nothing to say: the
    /// place, or the remote room (ADR 0138).
    /// </param>
    /// <param name="moved">The classes held elsewhere than the usual place, when the seat is in the room (ADR 0195).</param>
    Notification EnrollmentConfirmed(
        string? language, string recipient, SeatNotice seat, AccessNotice? access, IReadOnlyList<MovedClassNotice> moved);

    /// <summary>Tells a participant in the remote room that the room changed, and how to join it now.</summary>
    /// <remarks>
    /// It gives the new address and instructions rather than sending the reader to the screen: the
    /// change often comes at the last minute, a link broken during a day (ADR 0139).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
    /// <param name="room">The remote room as it is now.</param>
    Notification RemoteRoomChanged(string? language, string recipient, string? title, AccessNotice room);

    /// <summary>Reminds a participant of an occurrence that starts within a day.</summary>
    /// <remarks>
    /// It says when the occurrence takes place, in Brussels time, which day of the session it is,
    /// the kind of seat held and the way in from it, and who gives it (ADR 0140).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="reminder">The occurrence, as it stands when the reminder is written.</param>
    /// <param name="access">How to get in from the participant's seat, or <see langword="null"/> when the session says nothing of it.</param>
    Notification OccurrenceReminder(string? language, string recipient, OccurrenceReminderNotice reminder, AccessNotice? access);

    /// <summary>Invites the holder to reconfirm the first class in My enrollments.</summary>
    Notification ReconfirmationInvitation(string? language, string recipient, string? title, DateTimeOffset startsAt);

    /// <summary>
    /// Tells the participant that the trainer refused them, and gives them a way to write to that
    /// trainer when there is one (ADR 0208).
    /// </summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="trainerId">
    /// The trainer whose public page the notice links to, or <see langword="null"/> when they have
    /// none: the notice then leaves out the link and the sentence that introduces it.
    /// </param>
    /// <param name="seatHasAPrice">Whether they agreed to a price, and are therefore owed all of it (FIN-02).</param>
    Notification EnrollmentRefused(string? language, string recipient, string? title, Guid? trainerId, bool seatHasAPrice);

    /// <summary>Invites the member to accept a reserved place, without revealing access details.</summary>
    Notification SeatOffered(string? language, string recipient, string? title, SeatOfferDetails offer);

    /// <summary>A proposed or confirmed assignment, a refusal, expiry or postponement, or a class its colleague gave up.</summary>
    Notification TrainerReplacement(string? language, string recipient, string? title, string outcome, DateTimeOffset firstStart);

    /// <summary>
    /// Tells a colleague that the class they agreed to teach is postponed and that they are free, without a word
    /// about its trainer (NOT-54).
    /// </summary>
    /// <param name="language">The language the colleague reads.</param>
    /// <param name="recipient">The colleague's name.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="startsAt">When the class was to begin.</param>
    /// <param name="wasAskedBack">Whether the postponement ended a request to give the class back.</param>
    Notification HeldClassPostponed(string? language, string recipient, string? title, DateTimeOffset startsAt, bool wasAskedBack);

    /// <summary>
    /// Tells a colleague that the whole session is canceled, which of its classes they no longer have to teach and
    /// that they are free, without a word about its trainer (NOT-55).
    /// </summary>
    /// <param name="language">The language the colleague reads.</param>
    /// <param name="recipient">The colleague's name.</param>
    /// <param name="title">The training's title, or <see langword="null"/> when none was found.</param>
    /// <param name="starts">When each of their classes was to begin, soonest first.</param>
    /// <param name="wasAskedBack">Whether the cancellation ended a request to give one of them back.</param>
    Notification HeldClassesCanceled(
        string? language, string recipient, string? title, IReadOnlyList<DateTimeOffset> starts, bool wasAskedBack);

    /// <summary>Confirms to a member that the seat they gave back is given back.</summary>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The member's name, as the greeting should say it.</param>
    /// <param name="seat">The session they withdrew from.</param>
    /// <param name="refund">What they are owed, or <see langword="null"/> to say nothing of a refund.</param>
    Notification WithdrawalConfirmed(string? language, string recipient, SeatNotice seat, WithdrawalRefundNotice? refund);

    /// <summary>
    /// Tells a trainer that a participant changed the seat they hold for one day of one of their
    /// sessions.
    /// </summary>
    /// <remarks>
    /// It names the participant, says which seat they hold that day now, and how full the room is
    /// on it: what the trainer already reads in the list of participants, delivered when it
    /// changes (ADR 0143).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The trainer's name, as the greeting should say it.</param>
    /// <param name="participant">The participant's name, or their address when the account states none.</param>
    /// <param name="change">The day, the seat held on it now and the room as the change left it.</param>
    Notification ParticipantChangedSeatForTheTrainer(string? language, string recipient, string participant, SeatChangeNotice change);

    /// <summary>Confirms to a participant the seat they now hold for one day of a session.</summary>
    /// <remarks>
    /// It says that the other days keep their seat, and until when the seat of that day may change
    /// again (ADR 0143).
    /// </remarks>
    /// <param name="language">The language its reader reads in.</param>
    /// <param name="recipient">The participant's name, as the greeting should say it.</param>
    /// <param name="change">The day and the seat held on it now.</param>
    /// <param name="changesUntil">
    /// Until when the seat of that day may still change, or <see langword="null"/> when it no longer may.
    /// </param>
    /// <param name="movedTo">
    /// Where the class is held, for a seat in the room of a class moved to another place, or
    /// <see langword="null"/> otherwise (ADR 0195).
    /// </param>
    Notification SeatChangeConfirmed(
        string? language, string recipient, SeatChangeNotice change, DateTimeOffset? changesUntil, AccessNotice? movedTo);
}

/// <summary>
/// When one day of a session begins and ends, as a notice writes it.
/// </summary>
/// <param name="StartsAt">When it begins.</param>
/// <param name="EndsAt">When it ends.</param>
public sealed record NoticeSchedule(DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>
/// What a reminder says of an occurrence about to start (ADR 0140).
/// </summary>
/// <param name="Title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
/// <param name="Schedule">When the occurrence starts and ends.</param>
/// <param name="Seat">The kind of seat the participant holds, by name.</param>
/// <param name="Day">The occurrence's rank among the session's days, from one.</param>
/// <param name="Days">How many days the session has.</param>
/// <param name="Trainer">The name of the trainer who gives the session, or <see langword="null"/> when their account is gone.</param>
public sealed record OccurrenceReminderNotice(
    string? Title,
    NoticeSchedule Schedule,
    string Seat,
    int Day,
    int Days,
    string? Trainer);

/// <summary>
/// A seat in a session, as a notice about taking it or giving it back writes it.
/// </summary>
/// <param name="Title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
/// <param name="StartsAt">
/// When the session's first scheduled occurrence begins, or <see langword="null"/> while every
/// occurrence awaits a new date: the notice then says so instead of a date.
/// </param>
/// <param name="Seat">The kind of seat, <c>Onsite</c> or <c>Remote</c>.</param>
/// <param name="SeatsTaken">How many seats of that kind are taken once the change was made.</param>
/// <param name="Seats">
/// How many seats the room offers, or <see langword="null"/> for a remote seat, which no capacity
/// bounds.
/// </param>
public sealed record SeatNotice(string? Title, DateTimeOffset? StartsAt, string Seat, int SeatsTaken, int? Seats);

/// <summary>What the confirmation of a withdrawal says the member is owed (ADR 0227).</summary>
/// <param name="AmountDue">The full refund in euros including VAT, or <see langword="null"/> when nothing is refunded.</param>
public sealed record WithdrawalRefundNotice(decimal? AmountDue);

/// <summary>
/// A seat changed for one day of a session, as a notice about the change writes it (ADR 0143).
/// </summary>
/// <param name="Title">The title of the session's training, or <see langword="null"/> when the training is gone.</param>
/// <param name="Day">When that day begins and ends.</param>
/// <param name="Seat">The kind of seat held that day since the change, <c>Onsite</c> or <c>Remote</c>.</param>
/// <param name="RoomSeatsTaken">How many seats of the room are taken that day once the change was made.</param>
/// <param name="RoomSeats">How many seats the room offers.</param>
public sealed record SeatChangeNotice(string? Title, NoticeSchedule Day, string Seat, int RoomSeatsTaken, int RoomSeats);

/// <summary>
/// How a participant gets into a session from their seat, as a notice writes it (ADR 0138).
/// </summary>
/// <param name="VenueName">What the place is called, when it has a name.</param>
/// <param name="Street">The place's street and number.</param>
/// <param name="PostalCode">The place's postal code.</param>
/// <param name="City">The place's city.</param>
/// <param name="OnsiteInstructions">What to know to get into the place.</param>
/// <param name="RemoteUrl">The remote room's address; when present, the seat is in the remote room.</param>
/// <param name="RemoteInstructions">What to know before opening the remote room.</param>
public sealed record AccessNotice(
    string? VenueName,
    string? Street,
    string? PostalCode,
    string? City,
    string? OnsiteInstructions,
    string? RemoteUrl,
    string? RemoteInstructions);

/// <summary>
/// A class held elsewhere than its session's usual place (ADR 0195).
/// </summary>
/// <param name="Schedule">When it takes place.</param>
/// <param name="Access">Where it is held, and how to get in.</param>
public sealed record MovedClassNotice(NoticeSchedule Schedule, AccessNotice Access);

/// <summary>
/// Where a participant answers the survey of their session, and until when (ADR 0220).
/// </summary>
/// <param name="EnrollmentId">The enrollment whose page asks for the two reviews.</param>
/// <param name="ClosesAt">The first instant at which an answer is refused.</param>
public sealed record FeedbackNotice(Guid EnrollmentId, DateTimeOffset ClosesAt);

/// <summary>
/// A comment the administration removed with the answer it belonged to, as its author is warned about it (ADR 0222).
/// </summary>
/// <param name="Title">The training's title, when it is known.</param>
/// <param name="AboutTheTrainer">Whether the comment was about the trainer rather than the training.</param>
/// <param name="ActiveWarnings">How many warnings counted at the decision, this one included.</param>
/// <param name="Limit">How many active warnings suspend the right to answer.</param>
/// <param name="WarningEndsAt">When the warning of this removal ends, or <see langword="null"/> when it gave none.</param>
/// <param name="SuspendedUntil">
/// When the suspension this removal started, or met, ends. <see langword="null"/> without one.
/// </param>
public sealed record CommentWarningNotice(
    string? Title,
    bool AboutTheTrainer,
    int ActiveWarnings,
    int Limit,
    DateTimeOffset? WarningEndsAt,
    DateTimeOffset? SuspendedUntil);
