using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Infrastructure.Email;
using TrainingHub.Shared.Infrastructure.Extensions;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Email;

/// <summary>Logistics texts remain inside the delivery scope.</summary>
public sealed class SimulatedSmsSenderTests
{
    /// <summary>No external credentials, phone number or shared message store are necessary.</summary>
    [Fact]
    public async Task Delivery_StaysInItsOwnScope()
    {
        using var services = new ServiceCollection()
            .AddEmailDelivery(new ConfigurationBuilder().Build())
            .BuildServiceProvider();
        using var first = services.CreateScope();
        using var second = services.CreateScope();
        var sender = first.ServiceProvider.GetRequiredService<ISmsSender>();
        var recipient = Guid.CreateVersion7();

        await sender.SendAsync(recipient, "alert", CancellationToken.None);

        sender.Should().BeOfType<SimulatedSmsSender>().Which.Messages.Should().Equal([(recipient, "alert")]);
        second.ServiceProvider.GetRequiredService<ISmsSender>()
            .Should().BeOfType<SimulatedSmsSender>().Which.Messages.Should().BeEmpty();
    }

    /// <summary>Rejected and canceled attempts never create a delivery.</summary>
    [Fact]
    public async Task AnInvalidOrCanceledDelivery_LeavesNoText()
    {
        var sender = new SimulatedSmsSender();
        var invalid = () => sender.SendAsync(Guid.Empty, "alert", CancellationToken.None);
        var canceled = () => sender.SendAsync(Guid.CreateVersion7(), "alert", new CancellationToken(true));

        await invalid.Should().ThrowAsync<ArgumentException>();
        await canceled.Should().ThrowAsync<OperationCanceledException>();
        sender.Messages.Should().BeEmpty();
    }
}
