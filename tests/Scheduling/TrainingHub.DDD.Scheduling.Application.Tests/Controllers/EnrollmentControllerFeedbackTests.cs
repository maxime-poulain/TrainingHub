using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.DDD.Scheduling.Api.Controller;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Controllers;

/// <summary>
/// What a member's answer to a survey answers over HTTP, read from the controller itself: each outcome of the service
/// leaves with the status the action promises (ENR-95, ENR-96).
/// </summary>
public sealed class EnrollmentControllerFeedbackTests
{
    /// <summary>Each refusal the action can meet, with the status its documentation promises.</summary>
    public static TheoryData<ErrorCode, int> Refusals => new()
    {
        { FeedbackSurveyErrorCodes.AlreadyAnswered, StatusCodes.Status409Conflict },
        { ErrorCodes.ConcurrencyConflict, StatusCodes.Status409Conflict },
        { FeedbackSurveyErrorCodes.Closed, StatusCodes.Status400BadRequest },
        { FeedbackSurveyErrorCodes.NotInvited, StatusCodes.Status400BadRequest },
        { FeedbackSurveyErrorCodes.InvalidRating, StatusCodes.Status400BadRequest },
        { ErrorCodes.NotFound, StatusCodes.Status404NotFound }
    };

    /// <summary>AC-ENR-76. A second answer is a conflict, and so is one that lost a race.</summary>
    /// <param name="code">Why the answer was refused.</param>
    /// <param name="status">The status the caller reads.</param>
    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task ARefusedAnswer_LeavesWithTheStatusTheActionPromises(ErrorCode code, int status)
        => (await AnswerAsync(Result.Failure(code, "Refused."))).Should().Be(status);

    /// <summary>A counted answer has nothing to read back.</summary>
    [Fact]
    public async Task ACountedAnswer_LeavesWithoutContent()
        => (await AnswerAsync(Result.Success())).Should().Be(StatusCodes.Status204NoContent);

    private static async Task<int?> AnswerAsync(Result outcome)
    {
        var service = new Mock<IFeedbackApplicationService>();
        service.Setup(feedback => feedback.AnswerAsync(It.IsAny<Guid>(), It.IsAny<FeedbackRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);
        using var services = new ServiceCollection().BuildServiceProvider();
        var sut = new EnrollmentController(Mock.Of<IEnrollmentApplicationService>(), service.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };

        var answer = await sut.GiveFeedbackAsync(
            Guid.CreateVersion7(), new GiveFeedbackHttpRequest { Content = 5, Trainer = 4, Organization = 3, Recommendation = 5 });

        return answer.Should().BeAssignableTo<IStatusCodeActionResult>().Which.StatusCode;
    }
}
