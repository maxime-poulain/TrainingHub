using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Behavior covered for the value objects that say where a session is delivered:
/// <c>PostalAddress</c>, <c>VenueName</c>, <c>AccessInstructions</c>, <c>TrainingLocation</c> and
/// <c>RemoteAccess</c>.
/// </summary>
public sealed class PlaceTests
{
    /// <summary>
    /// Postal address, three written parts, is trimmed and kept.
    /// </summary>
    [Fact]
    public void PostalAddress_ThreeWrittenParts_IsTrimmedAndKept()
    {
        var address = PostalAddress.Create("  Rue de la Loi 16 ", " 1000 ", " Brussels ").ShouldBeSuccess();

        address.Street.Should().Be("Rue de la Loi 16");
        address.PostalCode.Should().Be("1000");
        address.City.Should().Be("Brussels");
    }

    /// <summary>
    /// Postal address, every part missing, reports each of them.
    /// </summary>
    [Fact]
    public void PostalAddress_EveryPartMissing_ReportsEachOfThem()
    {
        var errors = PostalAddress.Create(" ", null!, string.Empty).ShouldBeFailure();

        errors.Should().HaveCount(3)
            .And.OnlyContain(error => error.ErrorCode == TrainingSessionErrorCodes.InvalidAddress);
    }

    /// <summary>
    /// Postal address, a part too long, is refused.
    /// </summary>
    [Fact]
    public void PostalAddress_APartTooLong_IsRefused()
    {
        PostalAddress.Create("Rue de la Loi 16", new string('1', PostalAddress.PostalCodeMaximumLength + 1), "Brussels")
            .ShouldContainError(TrainingSessionErrorCodes.InvalidAddress);
    }

    /// <summary>
    /// Postal address, the same address in another case, is the same address.
    /// </summary>
    [Fact]
    public void PostalAddress_TheSameAddressInAnotherCase_IsTheSameAddress()
    {
        var written = PostalAddress.Create("Rue de la Loi 16", "1000", "Brussels").ShouldBeSuccess();
        var shouted = PostalAddress.Create("RUE DE LA LOI 16", "1000", "BRUSSELS").ShouldBeSuccess();

        shouted.Should().Be(written);
    }

    /// <summary>
    /// Venue name, blank or too long, is refused.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData(VenueName.MaximumLength + 1)]
    public void VenueName_BlankOrTooLong_IsRefused(object? input)
    {
        VenueName.Create(Text(input)).ShouldContainError(TrainingSessionErrorCodes.InvalidVenueName);
    }

    /// <summary>
    /// Access instructions, blank or too long, is refused.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData(AccessInstructions.MaximumLength + 1)]
    public void AccessInstructions_BlankOrTooLong_IsRefused(object? input)
    {
        AccessInstructions.Create(Text(input)).ShouldContainError(TrainingSessionErrorCodes.InvalidInstructions);
    }

    /// <summary>
    /// Training location, a name and instructions, carries them beside the address.
    /// </summary>
    [Fact]
    public void TrainingLocation_ANameAndInstructions_CarriesThemBesideTheAddress()
    {
        var address = PostalAddress.Create("Rue de la Loi 16", "1000", "Brussels").ShouldBeSuccess();
        var name = VenueName.Create(" Training Center ").ShouldBeSuccess();
        var instructions = AccessInstructions.Create("Second floor, room B.").ShouldBeSuccess();

        var location = TrainingLocation.Create(address, name, instructions).ShouldBeSuccess();

        location.Address.Should().Be(address);
        location.VenueName!.Value.Should().Be("Training Center");
        location.Instructions!.Value.Should().Be("Second floor, room B.");
        location.Should().NotBe(TrainingLocation.Create(address).ShouldBeSuccess());
    }

    /// <summary>
    /// Remote access, an absolute HTTPS address, returns success.
    /// </summary>
    [Fact]
    public void RemoteAccess_AnAbsoluteHttpsAddress_ReturnsSuccess()
    {
        var access = RemoteAccess.Create(" https://meet.example.com/room-1 ").ShouldBeSuccess();

        access.Url.Should().Be(new Uri("https://meet.example.com/room-1"));
        access.Instructions.Should().BeNull();
    }

    /// <summary>
    /// Remote access, anything but an absolute HTTPS address, is refused.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("meet.example.com/room-1")]
    [InlineData("/room-1")]
    [InlineData("http://meet.example.com/room-1")]
    [InlineData("ftp://meet.example.com/room-1")]
    public void RemoteAccess_AnythingButAnAbsoluteHttpsAddress_IsRefused(string? url)
    {
        RemoteAccess.Create(url!).ShouldContainError(TrainingSessionErrorCodes.InvalidRemoteAccessUrl);
    }

    /// <summary>
    /// Remote access, an address too long, is refused.
    /// </summary>
    [Fact]
    public void RemoteAccess_AnAddressTooLong_IsRefused()
    {
        var url = "https://meet.example.com/" + new string('a', RemoteAccess.UrlMaximumLength);

        RemoteAccess.Create(url).ShouldContainError(TrainingSessionErrorCodes.InvalidRemoteAccessUrl);
    }

    private static string Text(object? input)
        => input is int length ? new string('a', length) : (string)input!;
}
