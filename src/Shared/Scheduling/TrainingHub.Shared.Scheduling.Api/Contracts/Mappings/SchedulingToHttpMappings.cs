using TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>
/// Translates what Scheduling's application layer answers into what the API publishes.
/// </summary>
/// <remarks>
/// One translation for both hosts: two hosts advertised as serving the same REST API cannot be
/// allowed to describe the same session differently.
/// </remarks>
public static class SchedulingToHttpMappings
{
    /// <summary>
    /// Publishes the attendance sheet of a day.
    /// </summary>
    /// <param name="sheet">The read model.</param>
    /// <returns>The contract.</returns>
    public static AttendanceSheetHttpResponse ToHttp(this AttendanceSheetDto sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        return new AttendanceSheetHttpResponse
        {
            TrainingSessionId = sheet.TrainingSessionId,
            TrainingOccurrenceId = sheet.TrainingOccurrenceId,
            StartsAt = sheet.StartsAt,
            EndsAt = sheet.EndsAt,
            CanRecord = sheet.CanRecord,
            RecordingClosesAt = sheet.RecordingClosesAt,
            OnBreak = [.. sheet.OnBreak.Select(participant => new ParticipantOnBreakHttpResponse
            {
                EnrollmentId = participant.EnrollmentId,
                Firstname = participant.Firstname,
                Lastname = participant.Lastname
            })],
            Entries =
            [
                .. sheet.Entries.Select(entry => new AttendanceEntryHttpResponse
                {
                    EnrollmentId = entry.EnrollmentId,
                    Firstname = entry.Firstname,
                    Lastname = entry.Lastname,
                    Seat = entry.Seat,
                    IsGuest = entry.IsGuest,
                    OfferSupport = entry.OfferSupport,
                    Mark = entry.Mark,
                    AttendedMinutes = entry.AttendedMinutes,
                    Times = entry.Times.ConvertAll(ToTime),
                    IsMarkLocked = entry.IsMarkLocked,
                    Corrections = [.. entry.Corrections.Select(change => new AttendanceCorrectionHttpResponse
                    {
                        PreviousMark = change.PreviousMark,
                        NewMark = change.NewMark,
                        AuthorRole = change.IsAdministrative ? "Administrator" : "Trainer",
                        CorrectedAt = change.CorrectedAt
                    })],
                    Observations = [.. entry.Observations.Select(note => new AttendanceObservationHttpResponse
                    {
                        Text = note.Text,
                        RecordedAt = note.RecordedAt
                    })]
                })
            ],
            Outcome = sheet.Outcome is null
                ? null
                : new DayOutcomeHttpResponse
                {
                    Kind = sheet.Outcome.Kind,
                    TaughtMinutes = sheet.Outcome.TaughtMinutes,
                    RecordedAt = sheet.Outcome.RecordedAt,
                    Cause = sheet.Outcome.Cause,
                    Note = sheet.Outcome.Note
                }
        };
    }

    /// <summary>
    /// Publishes a training session read model.
    /// </summary>
    /// <param name="trainingSession">The read model.</param>
    /// <returns>The contract.</returns>
    public static TrainingSessionHttpResponse ToHttp(this TrainingSessionDto trainingSession)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);

        return new TrainingSessionHttpResponse
        {
            Id = trainingSession.Id,
            TrainingId = trainingSession.TrainingId,
            Status = trainingSession.Status,
            Occurrences =
            [
                .. trainingSession.Occurrences.Select(occurrence => new TrainingOccurrenceHttpResponse
                {
                    Id = occurrence.Id,
                    AssignedToOwner = occurrence.AssignedToOwner,
                    Postponed = occurrence.Postponed,
                    PostponedAt = occurrence.PostponedAt,
                    StartsAt = occurrence.StartsAt,
                    EndsAt = occurrence.EndsAt,
                    OnsiteSeatsTaken = occurrence.OnsiteSeatsTaken,
                    RemoteSeatsTaken = occurrence.RemoteSeatsTaken,
                    Reschedules =
                    [
                        .. occurrence.Reschedules.Select(reschedule => new OccurrenceRescheduleHttpResponse
                        {
                            PreviousStartsAt = reschedule.PreviousStartsAt,
                            PreviousEndsAt = reschedule.PreviousEndsAt,
                            StartsAt = reschedule.StartsAt,
                            EndsAt = reschedule.EndsAt,
                            Reason = reschedule.Reason,
                            RescheduledAt = reschedule.RescheduledAt,
                            PostponedAt = reschedule.PostponedAt,
                            Note = reschedule.Note
                        })
                    ],
                    VenueChanges = occurrence.VenueChanges.ToHttp()
                })
            ],
            Delivery = trainingSession.Delivery?.ToHttp(),
            EnrollmentOpensAt = trainingSession.EnrollmentOpensAt,
            EnrollmentClosesAt = trainingSession.EnrollmentClosesAt,
            MinimumParticipants = trainingSession.MinimumParticipants,
            Price = trainingSession.Price?.ToHttp(),
            OnsiteSeatsTaken = trainingSession.OnsiteSeatsTaken,
            PrioritySeatsHeld = trainingSession.PrioritySeatsHeld,
            HeldByAReplacement = trainingSession.HeldByAReplacement,
            ReconfirmedCount = trainingSession.ReconfirmedCount,
            PendingCount = trainingSession.PendingCount,
            RemoteSeatsTaken = trainingSession.RemoteSeatsTaken,
            EnrollmentHasBegun = trainingSession.HasEverHadAnEnrollment,
            EnrollmentSettled = trainingSession.EnrollmentSettled,
            KeptForItsParticipants = trainingSession.KeptForItsParticipants,
            CanceledOccurrences = trainingSession.CanceledOccurrences.ToHttp(),
            Cancellation = trainingSession.Cancellation is null ? null : new TrainingSessionCancellationHttpResponse
            {
                Cause = trainingSession.Cancellation.Cause,
                CanceledAt = trainingSession.Cancellation.CanceledAt,
                ByTheSystem = trainingSession.Cancellation.ByTheSystem,
                Note = trainingSession.Cancellation.Note
            }
        };
    }

    /// <summary>
    /// Maps the occurrences a session called off to their contract.
    /// </summary>
    /// <param name="occurrences">The read models.</param>
    /// <returns>The contracts, in the same order.</returns>
    public static List<CanceledOccurrenceHttpResponse> ToHttp(this IEnumerable<CanceledOccurrenceDto> occurrences) =>
    [
        .. occurrences.Select(occurrence => new CanceledOccurrenceHttpResponse
        {
            Id = occurrence.Id,
            StartsAt = occurrence.StartsAt,
            EndsAt = occurrence.EndsAt,
            Cause = occurrence.Cause,
            CanceledAt = occurrence.CanceledAt,
            Note = occurrence.Note
        })
    ];

    /// <summary>
    /// Publishes where one class is held onsite.
    /// </summary>
    /// <param name="venue">The read model.</param>
    /// <returns>The contract.</returns>
    public static OccurrenceVenueHttpResponse ToHttp(this OccurrenceVenueDto venue)
    {
        ArgumentNullException.ThrowIfNull(venue);

        return new OccurrenceVenueHttpResponse { Place = venue.Place.ToHttp(), OnsiteCapacity = venue.OnsiteCapacity };
    }

    /// <summary>
    /// Publishes the places one class was moved to, in the order they were read.
    /// </summary>
    /// <param name="changes">The read models.</param>
    /// <returns>The contracts.</returns>
    public static List<VenueChangeHttpResponse> ToHttp(this IEnumerable<VenueChangeDto> changes) =>
    [
        .. changes.Select(change => new VenueChangeHttpResponse
        {
            PreviousVenue = change.PreviousVenue.ToHttp(),
            NewVenue = change.NewVenue.ToHttp(),
            Reason = change.Reason,
            ChangedAt = change.ChangedAt,
            ChangedBy = change.ChangedBy
        })
    ];

    private static TrainingSessionPlaceHttpResponse ToHttp(this TrainingSessionPlaceDto place) => new()
    {
        VenueName = place.VenueName,
        RoomCode = place.RoomCode,
        Street = place.Street,
        PostalCode = place.PostalCode,
        City = place.City,
        AccessInstructions = place.AccessInstructions
    };

    internal static SessionAccessHttpResponse ToHttp(this SessionAccessDto access) => new()
    {
        VenueName = access.VenueName,
        Street = access.Street,
        PostalCode = access.PostalCode,
        City = access.City,
        OnsiteInstructions = access.OnsiteInstructions,
        RemoteUrl = access.RemoteUrl,
        RemoteInstructions = access.RemoteInstructions
    };

    private static TrainingSessionDeliveryHttpResponse ToHttp(this TrainingSessionDeliveryDto delivery)
        => new()
        {
            Mode = delivery.Mode,
            Place = delivery.Place?.ToHttp(),
            OnsiteCapacity = delivery.OnsiteCapacity,
            RemoteRoom = delivery.RemoteRoom is null ? null : new TrainingSessionRemoteRoomHttpResponse
            {
                Url = delivery.RemoteRoom.Url,
                Instructions = delivery.RemoteRoom.Instructions
            }
        };
    /// <summary>
    /// Publishes an enrollment read model, as its participant reads it.
    /// </summary>
    /// <param name="enrollment">The read model.</param>
    /// <returns>The contract.</returns>
    public static EnrollmentHttpResponse ToHttp(this EnrollmentDto enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return new EnrollmentHttpResponse
        {
            Id = enrollment.Id,
            TrainingSessionId = enrollment.TrainingSessionId,
            Seat = enrollment.Seat,
            SeatChanges =
            [
                .. enrollment.SeatChanges.Select(change => new EnrollmentSeatChangeHttpResponse
                {
                    TrainingOccurrenceId = change.TrainingOccurrenceId,
                    PreviousSeat = change.PreviousSeat,
                    NewSeat = change.NewSeat,
                    ChangedAt = change.ChangedAt
                })
            ],
            AgreedPrice = enrollment.AgreedPrice.ToHttp(),
            AgreedTitle = enrollment.AgreedTitle,
            ConfirmedPrerequisites = enrollment.ConfirmedPrerequisites,
            PrerequisitesConfirmedAt = enrollment.PrerequisitesConfirmedAt,
            IncomingTransferId = enrollment.IncomingTransferId,
            OutgoingTransferId = enrollment.OutgoingTransferId,
            AttendanceReviews = [.. enrollment.AttendanceReviews.Select(item => new AttendanceReceiptHttpResponse(
                item.TrainingOccurrenceId, item.StartsAt, item.CurrentMark, item.RequestedMark, item.RequestedAt,
                item.ReviewedAt, item.Accepted, item.Appeal, item.CanRequest))],
            Participation = enrollment.Participation is { } summary
                ? new EnrollmentParticipationSummaryHttpResponse
                {
                    AttendedMinutes = summary.AttendedMinutes,
                    Present = summary.Present,
                    Late = summary.Late,
                    Absent = summary.Absent,
                    MadeUp = summary.MadeUp,
                    Unknown = summary.Unknown,
                    Undelivered = summary.Undelivered,
                    Pending = summary.Pending,
                    Interrupted = summary.Interrupted,
                    OnBreak = summary.OnBreak
                }
                : null,
            Statement = enrollment.Statement is { } statement
                ? new AttendanceStatementHttpResponse
                {
                    ParticipantName = statement.ParticipantName,
                    TrainingTitle = statement.TrainingTitle,
                    IssuedAt = statement.IssuedAt,
                    Revision = statement.Revision,
                    Occurrences =
                    [
                        .. statement.Occurrences.Select(day => new AttestedOccurrenceHttpResponse
                        {
                            StartsAt = day.StartsAt,
                            AttendedMinutes = day.AttendedMinutes,
                            Mark = day.Mark
                        })
                    ]
                }
                : null,
            Feedback = enrollment.Feedback?.ToHttp(),
            FullRefundDue = enrollment.FullRefundDue,
            WithdrawalRefund = enrollment.WithdrawalRefund is { } withdrawal
                ? new WithdrawalRefundHttpResponse
                {
                    AmountDue = withdrawal.AmountDue,
                    Deadline = withdrawal.Deadline,
                    LostByTransfer = withdrawal.LostByTransfer
                }
                : null,
            PartialRefundDue = enrollment.PartialRefundDue,
            RefundPending = enrollment.RefundPending,
            EnrolledAt = enrollment.EnrolledAt,
            Status = enrollment.Status,
            IsActive = enrollment.IsActive,
            AwaitsNewDates = enrollment.AwaitsNewDates,
            WithdrawnAt = enrollment.WithdrawnAt,
            LeftAt = enrollment.LeftAt,
            CanLeave = enrollment.CanLeave,
            CanTransfer = enrollment.CanTransfer,
            ParticipationBreak = enrollment.ParticipationBreak?.ToHttp(),
            MakeUps = enrollment.MakeUps.ToHttp(),
            MakeUpOpportunities = [.. enrollment.MakeUpOpportunities.Select(absence => new MakeUpOpportunityHttpResponse
            {
                TrainingOccurrenceId = absence.TrainingOccurrenceId,
                StartsAt = absence.StartsAt,
                ClosesAt = absence.ClosesAt
            })],
            CanRequestBreak = enrollment.CanRequestBreak,
            CanReturnFromBreak = enrollment.CanReturnFromBreak,
            Reconfirmed = enrollment.Reconfirmed,
            ReconfirmationScheduleId = enrollment.ReconfirmationScheduleId,
            CanceledAt = enrollment.CanceledAt,
            ExcludedAt = enrollment.ExcludedAt,
            ExclusionRefundDue = enrollment.ExclusionRefundDue,
            CanPayExclusionRefund = enrollment.CanPayExclusionRefund && enrollment.ExclusionRefundDue.HasValue,
            SignatureDeadline = enrollment.SignatureDeadline,
            RefusedAt = enrollment.RefusedAt,
            RefusedByTrainerId = enrollment.RefusedByTrainerId,
            Accommodations = enrollment.Accommodations is { } shared
                ? new OwnAccommodationsHttpResponse { Needs = [.. shared.Needs], ConsentedAt = shared.ConsentedAt }
                : null,
            Session = enrollment.Session is null ? null : new EnrollmentSessionHttpResponse
            {
                Id = enrollment.Session.Id,
                TrainingId = enrollment.Session.TrainingId,
                TrainingTitle = enrollment.Session.TrainingTitle,
                TrainingIsOnOffer = enrollment.Session.TrainingIsOnOffer,
                TrainingIsWithheld = enrollment.Session.TrainingIsWithheld,
                Status = enrollment.Session.Status,
                CancellationCause = enrollment.Session.CancellationCause,
                CanceledOccurrences =
                [
                    .. enrollment.Session.CanceledOccurrences.Select(occurrence => new EnrollmentCanceledOccurrenceHttpResponse
                    {
                        Id = occurrence.Id,
                        StartsAt = occurrence.StartsAt,
                        EndsAt = occurrence.EndsAt,
                        Cause = occurrence.Cause,
                        CanceledAt = occurrence.CanceledAt
                    })
                ],
                Mode = enrollment.Session.Mode,
                City = enrollment.Session.City,
                Occurrences =
                [
                    .. enrollment.Session.Occurrences.Select(occurrence => new EnrollmentOccurrenceHttpResponse
                    {
                        Id = occurrence.Id,
                        StartsAt = occurrence.StartsAt,
                        EndsAt = occurrence.EndsAt,
                        Postponed = occurrence.Postponed,
                        AffectedByDeparture = occurrence.AffectedByDeparture,
                        InterruptedStart = occurrence.InterruptedStart,
                        Seat = occurrence.Seat ?? enrollment.Seat,
                        AbsenceStatus = occurrence.AbsenceStatus,
                        SeatChangesUntil = occurrence.SeatChangesUntil,
                        VenueChanged = occurrence.VenueChanged,
                        AgreedStart = occurrence.AgreedStart,
                        AgreedEnd = occurrence.AgreedEnd,
                        CanDecline = occurrence.CanDecline,
                        DeclinedAt = occurrence.DeclinedAt,
                        OnBreak = occurrence.OnBreak,
                        CanTakeBreak = occurrence.CanTakeBreak,
                        Access = occurrence.Access?.ToHttp()
                    })
                ],
                Access = enrollment.Session.Access?.ToHttp()
            }
        };
    }

    /// <summary>
    /// Publishes one page's worth of training session read models, in the order they were read.
    /// </summary>
    /// <param name="trainingSessions">The read models.</param>
    /// <returns>The contracts.</returns>
    public static List<TrainingSessionHttpResponse> ToHttp(this IEnumerable<TrainingSessionDto> trainingSessions)
    {
        ArgumentNullException.ThrowIfNull(trainingSessions);

        return [.. trainingSessions.Select(ToHttp)];
    }

    /// <summary>
    /// Publishes one page's worth of enrollment read models, in the order they were read.
    /// </summary>
    /// <param name="enrollments">The read models.</param>
    /// <returns>The contracts.</returns>
    public static List<EnrollmentHttpResponse> ToHttp(this IEnumerable<EnrollmentDto> enrollments)
    {
        ArgumentNullException.ThrowIfNull(enrollments);

        return [.. enrollments.Select(ToHttp)];
    }

    /// <summary>
    /// Publishes one page's worth of a session's roster, in the order it was read.
    /// </summary>
    /// <param name="participants">The read models.</param>
    /// <returns>The contracts.</returns>
    public static List<SessionParticipantHttpResponse> ToHttp(this IEnumerable<SessionParticipantDto> participants)
    {
        ArgumentNullException.ThrowIfNull(participants);

        return
        [
            .. participants.Select(participant => new SessionParticipantHttpResponse
            {
                EnrollmentId = participant.EnrollmentId,
                Firstname = participant.Firstname,
                Lastname = participant.Lastname,
                Seat = participant.Seat,
                ChangedSeats =
                [
                    .. participant.ChangedSeats.Select(changed => new ParticipantSeatHttpResponse
                    {
                        TrainingOccurrenceId = changed.TrainingOccurrenceId,
                        Seat = changed.Seat
                    })
                ],
                DeclinedOccurrences = participant.DeclinedOccurrences,
                OnBreakOccurrences = participant.OnBreakOccurrences,
                ParticipationBreak = participant.ParticipationBreak?.ToHttp(),
                CanDecideBreak = participant.CanDecideBreak,
                CanRefuse = participant.CanRefuse,
                Discipline = participant.Discipline?.ToHttp(),
                EnrolledAt = participant.EnrolledAt
            })
        ];
    }

    /// <summary>Publishes a break as its participant and their trainer read it.</summary>
    /// <param name="taken">The read model.</param>
    /// <returns>The contract.</returns>
    public static ParticipationBreakHttpResponse ToHttp(this ParticipationBreakDto taken)
    {
        ArgumentNullException.ThrowIfNull(taken);

        return new ParticipationBreakHttpResponse
        {
            BreakStatus = taken.BreakStatus,
            RequestedAt = taken.RequestedAt,
            Occurrences = [.. taken.Occurrences.Select(ToHttp)],
            ReturnOccurrence = taken.ReturnOccurrence.ToHttp(),
            ResumesAt = taken.ResumesAt,
            DecidedAt = taken.DecidedAt,
            EndedAt = taken.EndedAt
        };
    }

    private static BreakOccurrenceHttpResponse ToHttp(this BreakOccurrenceDto occurrence)
        => new() { TrainingOccurrenceId = occurrence.TrainingOccurrenceId, StartsAt = occurrence.StartsAt };

    /// <summary>The decision facts for one participant.</summary>
    public static DisciplineCaseHttpResponse ToHttp(this DisciplineCaseDto item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new DisciplineCaseHttpResponse
        {
            TrainingSessionId = item.TrainingSessionId,
            EnrollmentId = item.EnrollmentId,
            TrainingTitle = item.TrainingTitle,
            StartsAt = item.StartsAt,
            InProgress = item.InProgress,
            ExcludedAt = item.ExcludedAt,
            ThresholdMet = item.ThresholdMet,
            MinorReprimands = item.MinorReprimands,
            Motive = item.Motive,
            Explanation = item.Explanation,
            DeliveredAt = item.DeliveredAt,
            MeetingMode = item.MeetingMode,
            SignatureDeadline = item.SignatureDeadline,
            SignatureMethod = item.SignatureMethod,
            SignedAt = item.SignedAt,
            RefusedAt = item.RefusedAt,
            RefundDue = item.RefundDue,
            CanPay = item.CanPay,
            Reprimands = [.. item.Reprimands.Select(entry => new ReprimandHttpResponse
            {
                Status = entry.CorrectedAt.HasValue ? "Corrected" : "Active",
                Index = entry.Index,
                Severity = entry.Severity,
                Justification = entry.Justification,
                RecordedAt = entry.RecordedAt,
                CorrectedAt = entry.CorrectedAt,
                CorrectionReason = entry.CorrectionReason
            })],
            SeriousReprimands = item.SeriousReprimands
        };
    }

    /// <summary>
    /// Publishes one page's worth of offered sessions, in the order they were read.
    /// </summary>
    /// <param name="sessions">The read models.</param>
    /// <returns>The contracts.</returns>
    public static List<OfferedSessionHttpResponse> ToHttp(this IEnumerable<OfferedSessionDto> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        return
        [
            .. sessions.Select(session => new OfferedSessionHttpResponse
            {
                Id = session.Id,
                OfferRevision = session.OfferRevision,
                Occurrences = [.. session.Occurrences.Select(ToHttp)],
                Mode = session.Mode,
                VenueName = session.VenueName,
                City = session.City,
                Price = session.Price.ToHttp(),
                EnrollmentOpensAt = session.EnrollmentOpensAt,
                EnrollmentClosesAt = session.EnrollmentClosesAt,
                OnsiteSeatsLeft = session.OnsiteSeatsLeft
            })
        ];
    }

    // An occurrence's times, as a visitor reads them on an offered session, and whether they are
    // a former slot awaiting a new date.
    private static SessionOccurrenceHttpResponse ToHttp(this SessionOccurrenceDto occurrence)
        => new()
        {
            StartsAt = occurrence.StartsAt,
            EndsAt = occurrence.EndsAt,
            Postponed = occurrence.Postponed,
            MovedToCity = occurrence.MovedToCity,
            MovedToVenue = occurrence.MovedToVenue
        };

    // One translation of a price, for the session's, an offered session's and an enrollment's.
    private static TrainingSessionPriceHttpResponse ToHttp(this TrainingSessionPriceDto price)
        => new()
        {
            AmountExcludingVat = price.AmountExcludingVat,
            VatRate = price.VatRate,
            Vat = price.Vat,
            AmountIncludingVat = price.AmountIncludingVat
        };

    /// <summary>Expose only the latest revision and the computed average to the session trainer.</summary>
    public static SessionEvaluationsHttpResponse ToHttp(this SessionEvaluationsDto evaluations)
    {
        ArgumentNullException.ThrowIfNull(evaluations);
        return new SessionEvaluationsHttpResponse
        {
            Entries =
            [
                .. evaluations.Entries.Select(entry => new ParticipantEvaluationHttpResponse
                {
                    TrainingOccurrenceId = entry.TrainingOccurrenceId,
                    StartsAt = entry.StartsAt,
                    Deadline = entry.Deadline,
                    EnrollmentId = entry.EnrollmentId,
                    Firstname = entry.Firstname,
                    Lastname = entry.Lastname,
                    CanEvaluate = entry.CanEvaluate,
                    IsProvisional = entry.IsProvisional,
                    Score = entry.Score,
                    Comment = entry.Comment,
                    Motives = entry.Motives,
                    IsNegative = entry.IsNegative,
                    Average = entry.Average,
                    GradeCount = entry.GradeCount
                })
            ]
        };
    }

    /// <summary>Publish only the fields needed for administrative attendance correction.</summary>
    public static List<AttendanceParticipantHttpResponse> ToHttp(this IEnumerable<AttendanceParticipantDto> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Select(item => new AttendanceParticipantHttpResponse
        {
            ParticipantId = item.ParticipantId,
            Firstname = item.Firstname,
            Lastname = item.Lastname,
            Email = item.Email
        })];
    }

    /// <summary>Publish only the fields needed for administrative attendance correction.</summary>
    public static List<ParticipantMarkHttpResponse> ToHttp(this IEnumerable<ParticipantMarkDto> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Select(item => new ParticipantMarkHttpResponse
        {
            TrainingOccurrenceId = item.TrainingOccurrenceId,
            EnrollmentId = item.EnrollmentId,
            TrainingTitle = item.TrainingTitle,
            StartsAt = item.StartsAt,
            EndsAt = item.EndsAt,
            Mark = item.Mark,
            AttendedMinutes = item.AttendedMinutes,
            Times = item.Times.ConvertAll(ToTime),
            CanCorrect = item.CanCorrect
        })];
    }

    /// <summary>Publish the enrolled participant’s name and identifier without contact details.</summary>
    public static List<EnrolledParticipantHttpResponse> ToHttp(this IEnumerable<EnrolledParticipantDto> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Select(item => new EnrolledParticipantHttpResponse
        {
            ParticipantId = item.ParticipantId,
            Firstname = item.Firstname,
            Lastname = item.Lastname
        })];
    }

    /// <summary>Publish history entries without attendance data or private observations.</summary>
    public static List<ParticipantHistoryEntryHttpResponse> ToHttp(this IEnumerable<ParticipantHistoryEntryDto> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Select(item => new ParticipantHistoryEntryHttpResponse
        {
            ParticipantFirstname = item.Participant.Firstname,
            ParticipantLastname = item.Participant.Lastname,
            TrainerFirstname = item.Author?.Firstname,
            TrainerLastname = item.Author?.Lastname,
            TrainingTitle = item.TrainingTitle,
            RecordedAt = item.RecordedAt,
            Score = item.Score,
            IsProvisional = item.IsProvisional,
            Comment = item.Comment,
            Motives = item.Motives,
            IsExclusion = item.IsExclusion,
            RefusalMotive = item.RefusalMotive,
            RefusalExplanation = item.RefusalExplanation
        })];
    }

    /// <summary>Maps what a member confirms before taking a seat.</summary>
    public static SessionPrerequisitesHttpResponse ToHttp(this SessionPrerequisitesDto prerequisites)
    {
        ArgumentNullException.ThrowIfNull(prerequisites);
        return new SessionPrerequisitesHttpResponse { Text = prerequisites.Text, Reference = prerequisites.Reference };
    }

    /// <summary>Maps the member's private waiting request.</summary>
    public static WaitingEntryHttpResponse ToHttp(this WaitingEntryDto entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new WaitingEntryHttpResponse
        {
            Id = entry.Id,
            TrainingId = entry.TrainingId,
            ExpiresAt = entry.ExpiresAt,
            OpensToEverybodyAt = entry.OpensToEverybodyAt,
            PriorityUntil = entry.PriorityUntil,
            LateInvitation = entry.LateInvitation,
            OfferRevision = entry.OfferRevision,
            Remote = entry.Remote,
            VenueName = entry.VenueName,
            City = entry.City,
            AmountIncludingVat = entry.AmountIncludingVat,
            Occurrences = [.. entry.Occurrences.Select(occurrence => occurrence.ToHttp())]
        };
    }

    /// <summary>Maps the member's own priority in a training.</summary>
    public static WaitingPriorityHttpResponse ToHttp(this WaitingPriorityDto priority)
    {
        ArgumentNullException.ThrowIfNull(priority);
        return new WaitingPriorityHttpResponse
        {
            TrainingSessionId = priority.TrainingSessionId,
            WaitingEntryId = priority.WaitingEntryId,
            ExpiresAt = priority.ExpiresAt,
            PriorityUntil = priority.PriorityUntil
        };
    }

    /// <summary>Only the information needed to identify the occurrence and review teaching time.</summary>
    public static List<TeachingTimeHttpResponse> ToHttp(this IEnumerable<TeachingTimeDto> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Select(item => new TeachingTimeHttpResponse
        {
            TrainingOccurrenceId = item.TrainingOccurrenceId,
            TrainingSessionId = item.TrainingSessionId,
            TrainingTitle = item.TrainingTitle,
            StartsAt = item.StartsAt,
            EndsAt = item.EndsAt,
            Kind = item.Kind,
            TaughtMinutes = item.TaughtMinutes
        })];
    }

    /// <summary>Expose only the details needed for an absence review.</summary>
    public static AbsenceReportHttpResponse ToHttp(this AbsenceReportDto report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new AbsenceReportHttpResponse
        {
            TrainingSessionId = report.TrainingSessionId,
            TrainingOccurrenceId = report.TrainingOccurrenceId,
            StartsAt = report.StartsAt,
            EndsAt = report.EndsAt,
            EnrollmentId = report.EnrollmentId,
            Firstname = report.Firstname,
            Lastname = report.Lastname,
            AbsenceStatus = report.AbsenceStatus,
            ReportedAt = report.ReportedAt,
            CanReview = report.CanReview
        };
    }

    /// <summary>Only administrators read pending requests.</summary>
    public static PendingReviewHttpResponse ToHttp(this PendingReviewDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new PendingReviewHttpResponse(item.TrainingOccurrenceId, item.StartsAt, item.EnrollmentId,
            item.Firstname, item.Lastname, item.OriginalMark, item.CurrentMark, item.RequestedMark, item.RequestedAt,
            item.Appeal, item.CanApprove, item.MarkRevision);
    }

    private static AttendanceTimeHttpResponse ToTime(AttendanceTimeDto time)
        => new()
        {
            Visits = time.Visits.ConvertAll(ToInterval),
            Breaks = time.Breaks?.ConvertAll(ToInterval),
            ActualEnd = time.ActualEnd,
            ScheduledStart = time.ScheduledStart,
            RecordedAt = time.RecordedAt,
            IsAdministrative = time.IsAdministrative
        };

    private static AttendanceIntervalHttpResponse ToInterval(AttendanceIntervalDto interval)
        => new() { From = interval.From, Until = interval.Until };
}
