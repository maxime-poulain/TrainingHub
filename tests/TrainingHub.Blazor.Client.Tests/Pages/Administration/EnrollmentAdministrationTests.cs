using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Administration;

/// <summary>Administration reviews one participant and one session before acting.</summary>
public sealed class EnrollmentAdministrationTests : ComponentTest
{
    /// <summary>A correction needs an explanation even after the session ends.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Exclusion_ReviewsOnlyTheSelectedParticipantAndHidesUpcomingActions(bool inProgress)
    {
        var client = new Mock<IEnrollmentAdministrationClient>();
        Services.AddSingleton(client.Object);
        Services.AddSingleton(Mock.Of<ITrainingSessionClient>());
        var id = Guid.CreateVersion7();
        client.Setup(api => api.SearchParticipantsForExclusionAsync("Ada", "Lovelace", 1, 10))
            .ReturnsAsync(new PagedHttpResponseOfEnrolledParticipantHttpResponse
            {
                Page = 1,
                TotalPages = 1,
                Items = [new EnrolledParticipantHttpResponse { ParticipantId = id, Firstname = "Ada", Lastname = "Lovelace" }]
            });
        var start = new DateTimeOffset(2027, 3, 10, 8, 0, 0, TimeSpan.Zero);
        client.Setup(api => api.GetDisciplineCasesAsync(id, 1, 10))
            .ReturnsAsync(new PagedHttpResponseOfDisciplineCaseHttpResponse
            {
                Page = 1,
                TotalPages = 1,
                Items =
                [
                    new DisciplineCaseHttpResponse
                    {
                        EnrollmentId = Guid.CreateVersion7(),
                        TrainingTitle = "Software design",
                        StartsAt = start,
                        EndsAt = start.AddHours(3),
                        InProgress = inProgress,
                        CanPay = true,
                        ExcludedAt = start.AddHours(1)
                    },
                    new DisciplineCaseHttpResponse
                    {
                        EnrollmentId = Guid.CreateVersion7(),
                        TrainingTitle = "Web APIs",
                        StartsAt = start.AddDays(1),
                        EndsAt = start.AddDays(1).AddHours(3)
                    }
                ]
            });

        var page = Render<EnrollmentAdministration>();
        await page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[0].Instance.ValueChanged.InvokeAsync("Lovelace"));
        page.Find(".th-person-search").HasAttribute("disabled").Should().BeTrue();
        await page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[1].Instance.ValueChanged.InvokeAsync("Ada"));
        page.Find(".th-person-search").Click();
        page.Find(".th-person-select").Click();

        page.Markup.Should().Contain("Software design").And.Contain("Web APIs");
        page.FindAll(".th-exclusion-review").Should().ContainSingle().Which.TextContent.Should().Contain("Restore enrollment");
        page.Find(".th-exclusion-review").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-reconcile").TextContent.Should().Contain("payment");
        page.Find(".th-correction-reason textarea").Input("Wrong participant");
        page.WaitForAssertion(() => page.Find(".th-exclusion-review").HasAttribute("disabled").Should().BeFalse());
        client.Verify(api => api.ReinstateEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<DisciplineCorrectionHttpRequest>()), Times.Never);
    }
}
