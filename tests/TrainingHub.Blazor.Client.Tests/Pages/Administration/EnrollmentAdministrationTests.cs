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
                        InProgress = inProgress,
                        CanPay = true,
                        ExcludedAt = start.AddHours(1)
                    },
                    new DisciplineCaseHttpResponse
                    {
                        EnrollmentId = Guid.CreateVersion7(),
                        TrainingTitle = "Web APIs",
                        StartsAt = start.AddDays(1)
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

    /// <summary>
    /// ENR-52, ENR-105. The list tells two sessions of one training apart by their start, or says that
    /// new dates are pending, and never gives an end. Correcting an exclusion without a start does not
    /// invent one either.
    /// </summary>
    [Fact]
    public async Task TheList_NamesTheStartOrThePendingDates_AndNoEnd()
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
                        StartsAt = new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero)
                    },
                    new DisciplineCaseHttpResponse
                    {
                        EnrollmentId = Guid.CreateVersion7(),
                        TrainingTitle = "Web APIs",
                        StartsAt = null,
                        ExcludedAt = new DateTimeOffset(2027, 3, 17, 9, 30, 0, TimeSpan.Zero)
                    }
                ]
            });
        var page = Render<EnrollmentAdministration>();
        await page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[0].Instance.ValueChanged.InvokeAsync("Lovelace"));
        await page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[1].Instance.ValueChanged.InvokeAsync("Ada"));
        page.Find(".th-person-search").Click();
        page.Find(".th-person-select").Click();

        page.FindAll(".th-person-day").Select(row => row.QuerySelector(".mud-typography-body2")!.TextContent.Trim()).Should().Equal(
            "Session start: Monday, 15 March 2027 at 09:00 (Brussels time)", "New dates pending");

        var dialog = Render<MudDialogProvider>();
        page.Find(".th-correction-reason textarea").Input("Wrong participant");
        page.WaitForAssertion(() => page.Find(".th-exclusion-review").HasAttribute("disabled").Should().BeFalse());
        await page.InvokeAsync(() => page.Find(".th-exclusion-review").Click());
        // The visible text alone: the markup also carries random element references, and one may hold "0001".
        dialog.WaitForAssertion(() => dialog.Find(".mud-dialog").TextContent.Should()
            .Contain("Web APIs").And.Contain("new dates are pending").And.NotContain("0001"));
    }
}
