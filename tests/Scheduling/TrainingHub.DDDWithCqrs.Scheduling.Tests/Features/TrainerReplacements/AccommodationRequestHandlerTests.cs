using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeleteAccommodations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestAccommodations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GetAccommodations;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainerReplacements.GetAccommodations;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Features.TrainerReplacements;

/// <summary>Practical needs through the two commands and the query (ADR 0202).</summary>
public sealed class AccommodationRequestHandlerTests : AccommodationRequestChangeTests
{
    /// <summary>Every message names the enrollment or the session it is about.</summary>
    /// <param name="named">Whether the identifier is given.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEmptyIdentifier_IsRefusedBeforeTheHandler(bool named)
    {
        var id = named ? Guid.CreateVersion7() : Guid.Empty;

        new RequestAccommodationsCommandValidator().Validate(new RequestAccommodationsCommand(id, ["LargePrint"], true))
            .IsValid.Should().Be(named);
        new DeleteAccommodationRequestCommandValidator().Validate(new DeleteAccommodationRequestCommand(id)).IsValid.Should().Be(named);
        new GetAccommodationRequestsBySessionQueryValidator()
            .Validate(new GetAccommodationRequestsBySessionQuery(id, false, new PageRequest())).IsValid.Should().Be(named);
    }

    /// <inheritdoc />
    protected override Task<Result> RequestAsync(
        SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork, Guid enrollmentId, IReadOnlyList<string> needs, bool consent)
        => new RequestAccommodationsCommandHandler(new TrainingSessionRepository(context), new EnrollmentRepository(context),
                Accounts, Caller, Clock, unitOfWork)
            .Handle(new RequestAccommodationsCommand(enrollmentId, needs, consent), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> DeleteAsync(SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork, Guid enrollmentId)
        => new DeleteAccommodationRequestCommandHandler(new TrainingSessionRepository(context), new EnrollmentRepository(context),
                Caller, unitOfWork)
            .Handle(new DeleteAccommodationRequestCommand(enrollmentId), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<PagedResult<AccommodationRequestDto>?> ReadAsync(
        SchedulingDbContext context, Guid sessionId, bool administration)
        => new GetAccommodationRequestsBySessionQueryHandler(context, Caller, Accounts, Clock)
            .Handle(new GetAccommodationRequestsBySessionQuery(sessionId, administration, new PageRequest()), CancellationToken.None)
            .AsTask();
}
