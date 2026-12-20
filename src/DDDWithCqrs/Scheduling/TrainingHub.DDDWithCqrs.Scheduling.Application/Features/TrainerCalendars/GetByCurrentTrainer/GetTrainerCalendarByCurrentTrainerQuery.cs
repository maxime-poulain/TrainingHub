using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.GetByCurrentTrainer;

/// <summary>Reads the signed-in trainer's private calendar.</summary>
public sealed class GetTrainerCalendarByCurrentTrainerQuery : IQuery<TrainerCalendarDto>;
