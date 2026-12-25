using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Delete;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Give;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Controllers;

/// <summary>
/// What a member's answer to a survey answers over HTTP, read from the controller itself: each outcome of a message
/// leaves with the status the action promises (ENR-95, ENR-96, ENR-110 and ENR-112).
/// </summary>
public sealed class EnrollmentControllerFeedbackTests
{
    /// <summary>Each refusal the actions can meet, with the status their documentation promises.</summary>
    public static TheoryData<ErrorCode, int> Refusals => new()
    {
        { ErrorCodes.ConcurrencyConflict, StatusCodes.Status409Conflict },
        { FeedbackSurveyErrorCodes.Closed, StatusCodes.Status400BadRequest },
        { FeedbackSurveyErrorCodes.NotInvited, StatusCodes.Status400BadRequest },
        { FeedbackAnswerErrorCodes.InvalidRating, StatusCodes.Status400BadRequest },
        { FeedbackAnswerErrorCodes.CommentTooLong, StatusCodes.Status400BadRequest },
        { ErrorCodes.NotFound, StatusCodes.Status404NotFound }
    };

    /// <summary>AC-ENR-76 and AC-ENR-91. An answer that lost a race is a conflict, and an invalid one a bad request.</summary>
    /// <param name="code">Why the answer was refused.</param>
    /// <param name="status">The status the caller reads.</param>
    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task ARefusedAnswer_LeavesWithTheStatusTheActionPromises(ErrorCode code, int status)
        => (await GiveAsync(Result.Failure(code, "Refused."))).Should().Be(status);

    /// <summary>A recorded answer leaves without content: the author reads it back at the same address.</summary>
    [Fact]
    public async Task ARecordedAnswer_LeavesWithoutContent()
        => (await GiveAsync(Result.Success())).Should().Be(StatusCodes.Status204NoContent);

    /// <summary>A deletion answers that it was done, that there was nothing of the caller's, or that it lost a race.</summary>
    [Fact]
    public async Task ADeletion_LeavesWithTheStatusTheActionPromises()
    {
        (await DeleteAsync(Result.Success())).Should().Be(StatusCodes.Status204NoContent);
        (await DeleteAsync(Result.Failure(ErrorCodes.NotFound, "Refused."))).Should().Be(StatusCodes.Status404NotFound);
        (await DeleteAsync(Result.Failure(ErrorCodes.ConcurrencyConflict, "Refused."))).Should().Be(StatusCodes.Status409Conflict);
    }

    /// <summary>The author reads both reviews and whether they may change, and nothing where they gave no answer.</summary>
    [Fact]
    public async Task TheAuthorsAnswer_IsReadBack_AndAMissingOneIsNotFound()
    {
        var closesAt = new DateTimeOffset(2027, 3, 15, 9, 0, 0, TimeSpan.Zero);

        var found = await ReadAsync(new FeedbackAnswerDto(
            new SubjectReviewDto(5, "Attentive."), new SubjectReviewDto(3, null), closesAt, CanChange: true));
        var missing = await ReadAsync(null);

        found.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeEquivalentTo(new FeedbackAnswerHttpResponse
        {
            Trainer = new SubjectReviewHttpResponse { Stars = 5, Comment = "Attentive." },
            Training = new SubjectReviewHttpResponse { Stars = 3 },
            ClosesAt = closesAt,
            CanChange = true
        });
        StatusOf(missing).Should().Be(StatusCodes.Status404NotFound);
    }

    private static async Task<int?> GiveAsync(Result outcome)
    {
        var commands = new Mock<ICommandDispatcher>();
        commands.Setup(dispatcher => dispatcher.DispatchAsync(It.IsAny<GiveFeedbackCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);

        return StatusOf(await Sut(commands.Object, Mock.Of<IQueryDispatcher>()).GiveFeedbackAsync(
            Guid.CreateVersion7(), new GiveFeedbackHttpRequest
            {
                Trainer = new SubjectReviewHttpRequest { Stars = 5, Comment = "Attentive." },
                Training = new SubjectReviewHttpRequest { Stars = 3 }
            }));
    }

    private static async Task<int?> DeleteAsync(Result outcome)
    {
        var commands = new Mock<ICommandDispatcher>();
        commands.Setup(dispatcher => dispatcher.DispatchAsync(It.IsAny<DeleteFeedbackCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);

        return StatusOf(await Sut(commands.Object, Mock.Of<IQueryDispatcher>()).DeleteFeedbackAsync(Guid.CreateVersion7()));
    }

    private static async Task<ActionResult?> ReadAsync(FeedbackAnswerDto? answer)
    {
        var queries = new Mock<IQueryDispatcher>();
        queries.Setup(dispatcher => dispatcher.DispatchAsync(
                It.IsAny<GetFeedbackAnswerByEnrollmentIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);

        return (await Sut(Mock.Of<ICommandDispatcher>(), queries.Object).GetFeedbackAsync(Guid.CreateVersion7())).Result;
    }

    private static EnrollmentController Sut(ICommandDispatcher commands, IQueryDispatcher queries) => new(commands, queries)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() }
        }
    };

    private static int? StatusOf(ActionResult? answer)
        => answer.Should().BeAssignableTo<IStatusCodeActionResult>().Which.StatusCode;
}
