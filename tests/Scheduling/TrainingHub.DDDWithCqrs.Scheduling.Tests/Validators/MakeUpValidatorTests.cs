using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Confirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetClasses;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Propose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Refuse;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// A message about a make-up names every identifier it needs. Whether a class can be made up is the
/// domain's to say (ADR 0043, ADR 0046, ADR 0200).
/// </summary>
public sealed class MakeUpValidatorTests
{
    private static readonly MakeUpClassRequest Class = new(Guid.NewGuid(), Guid.NewGuid());
    private static readonly MakeUpClassRequest Unnamed = new(Guid.Empty, Guid.Empty);

    /// <summary>A message that names everything it is about goes on, with or without a wish.</summary>
    [Fact]
    public void AMessage_NamingWhatItIsAbout_IsValid()
    {
        var id = Guid.NewGuid();
        new RequestMakeUpCommandValidator().Validate(new RequestMakeUpCommand(id, new MakeUpRequest(id, id, null))).IsValid.Should().BeTrue();
        new RequestMakeUpCommandValidator().Validate(new RequestMakeUpCommand(id, new MakeUpRequest(id, id, Class))).IsValid.Should().BeTrue();
        new ProposeMakeUpCommandValidator().Validate(new ProposeMakeUpCommand(id, Class)).IsValid.Should().BeTrue();
        new RefuseMakeUpCommandValidator().Validate(new RefuseMakeUpCommand(id)).IsValid.Should().BeTrue();
        new CancelMakeUpCommandValidator().Validate(new CancelMakeUpCommand(id)).IsValid.Should().BeTrue();
        new ConfirmMakeUpCommandValidator()
            .Validate(new ConfirmMakeUpCommand(id, new MakeUpConfirmationRequest(DateTimeOffset.UnixEpoch, "Onsite", null))).IsValid.Should().BeTrue();
        new GetMakeUpClassesByMissedOccurrenceQueryValidator()
            .Validate(new GetMakeUpClassesByMissedOccurrenceQuery(id, id, new PageRequest())).IsValid.Should().BeTrue();
    }

    /// <summary>Every empty identifier is refused.</summary>
    [Fact]
    public void AMessage_WithoutItsIdentifiers_IsRefused()
    {
        new RequestMakeUpCommandValidator().Validate(new RequestMakeUpCommand(Guid.Empty, new MakeUpRequest(Guid.Empty, Guid.Empty, Unnamed)))
            .Errors.Should().HaveCount(5);
        new ProposeMakeUpCommandValidator().Validate(new ProposeMakeUpCommand(Guid.Empty, Unnamed)).Errors.Should().HaveCount(3);
        new RefuseMakeUpCommandValidator().Validate(new RefuseMakeUpCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new CancelMakeUpCommandValidator().Validate(new CancelMakeUpCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new ConfirmMakeUpCommandValidator()
            .Validate(new ConfirmMakeUpCommand(Guid.Empty, new MakeUpConfirmationRequest(DateTimeOffset.UnixEpoch, "Onsite", null))).Errors.Should().ContainSingle();
        new GetMakeUpClassesByMissedOccurrenceQueryValidator()
            .Validate(new GetMakeUpClassesByMissedOccurrenceQuery(Guid.Empty, Guid.Empty, new PageRequest())).Errors.Should().HaveCount(2);
    }
}
