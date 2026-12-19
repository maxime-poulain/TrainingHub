using System.Diagnostics;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Extensions;
using TrainingHub.Shared.Common;
using Xunit;

namespace TrainingHub.Shared.Api.Tests.Errors;

/// <summary>
/// Exercises the exception pipeline both hosts register, including the final 500 handler.
/// </summary>
public sealed class ConcurrencyConflictTests
{
    private static async Task<JsonElement> SendAsync(Exception failure, string? ifMatch, int expectedStatus)
    {
        using var diagnostics = new DiagnosticListener("TrainingHub.Tests");
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddMetrics()
            .AddSingleton(diagnostics)
            .AddApiProblemDetails()
            .BuildServiceProvider();
        var app = new ApplicationBuilder(services);
        app.UseApiExceptionHandling();
        app.Run(_ => Task.FromException(failure));

        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/Training";
        context.Request.Method = HttpMethods.Post;
        context.Request.Headers.IfMatch = ifMatch;
        context.Response.Body = body;

        await app.Build()(context);

        context.Response.StatusCode.Should().Be(expectedStatus);
        context.Response.ContentType.Should().StartWith("application/problem+json");
        var problem = JsonElement.Parse(body.ToArray());
        problem.GetProperty("status").GetInt32().Should().Be(expectedStatus);
        problem.GetProperty("instance").GetString().Should().Be("/Training");
        problem.GetRawText().Should().NotContain("private");
        return problem;
    }

    /// <summary>
    /// An action without a version precondition cannot fail one, even if a caller sends an unsolicited header.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("\"ignored\"")]
    public async Task CompetingSave_WithoutAPrecondition_AnswersConflict(string? ifMatch)
    {
        var conflict = new ConcurrencyConflictException("private details", new InvalidOperationException("private cause"));

        var problem = await SendAsync(conflict, ifMatch, StatusCodes.Status409Conflict);

        var error = problem.GetProperty("domainErrors").EnumerateArray().Single();
        error.GetProperty("errorCode").GetString().Should().Be("ConcurrencyConflict");
        error.GetProperty("errorMessage").GetString().Should().NotBeNullOrWhiteSpace()
            .And.Be(problem.GetProperty("detail").GetString());
    }

    /// <summary>
    /// A failure outside the optimistic concurrency contract still reaches the final handler.
    /// </summary>
    [Fact]
    public async Task UnexpectedFailure_StillAnswersInternalServerError()
    {
        var problem = await SendAsync(new InvalidOperationException("private details"), null,
            StatusCodes.Status500InternalServerError);

        problem.TryGetProperty("domainErrors", out _).Should().BeFalse();
    }
}
