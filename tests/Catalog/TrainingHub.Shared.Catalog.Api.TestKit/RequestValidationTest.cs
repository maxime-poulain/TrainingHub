using System.Net;
using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// What the API answers when the body itself is wrong, before any command or service sees it.
/// </summary>
/// <remarks>
/// The request contracts declare their constraints as data annotations, so <c>[ApiController]</c>
/// rejects a malformed body at model binding with a <c>ValidationProblemDetails</c> keyed by field
/// name. That shape is the point: a form on the other end can mark each offending input instead of
/// showing one message for the whole submission.
/// <para>
/// Both stacks carry the same assertions on purpose. The contracts are one set of types shared by
/// the two hosts, so a request rejected by one must be rejected identically by the other — and a
/// test in a single suite would not notice the day that stopped being true. It used to be
/// duplicated rather than shared: the two files were identical to the byte.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class RequestValidationTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    /// <summary>
    /// Every invalid field, is reported, not just the first.
    /// </summary>
    [Fact]
    public async Task EveryInvalidField_IsReported_NotJustTheFirst()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var entityTag = await client.GetETagAsync("/Trainer/me");

        var response = await client.PutWithIfMatchAsync("/Trainer/me", new EditTrainerHttpRequest
        {
            Firstname = "J",                    // shorter than the two characters a name needs
            Lastname = string.Empty,            // absent as far as [Required] is concerned
            ContactEmail = "someone@example.com"
        }, entityTag);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        // A caller filling a form deserves every invalid field at once rather than one round-trip
        // per mistake, and deserves to be told which ones.
        problem!.Errors.Should().ContainKeys(
            nameof(EditTrainerHttpRequest.Firstname),
            nameof(EditTrainerHttpRequest.Lastname));
    }

    /// <summary>
    /// A status a trainer cannot choose, is refused naming the field, on a creation and on an edition
    /// alike, and nothing is saved.
    /// </summary>
    /// <remarks>
    /// <c>Withheld</c> is the administration's to give (ADR 0052), and <c>Unpublished</c> is the word
    /// a draft had before ADR 0226, which an old client could still send.
    /// </remarks>
    /// <param name="status">The status sent.</param>
    [Theory]
    [InlineData("Withheld")]
    [InlineData("Unpublished")]
    [InlineData("Archived")]
    [InlineData("draft")]
    [InlineData("")]
    public async Task AStatusATrainerCannotChoose_IsRefused_NamingTheField(string status)
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var created = await client.PostAsJsonAsync("/Training", TrainingRequests.Valid("Kept as it was"));
        var trainingUrl = $"/Training/{await created.Content.ReadFromJsonAsync<Guid>()}";
        var entityTag = await client.GetETagAsync(trainingUrl);

        var creation = await client.PostAsJsonAsync(
            "/Training", new CreateTrainingHttpRequest { Title = "Never created", Status = status });
        var edition = await client.PutWithIfMatchAsync(
            trainingUrl, TrainingRequests.ValidEdition("Never renamed", status: status), entityTag);

        foreach (var response in new[] { creation, edition })
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
            problem!.Errors.Should().ContainKey(nameof(CreateTrainingHttpRequest.Status));
        }

        (await client.GetETagAsync(trainingUrl)).Should().Be(entityTag, "a refusal saves nothing");
        (await client.GetStringAsync("/Training/my-trainings")).Should().NotContain("Never created");
    }

    /// <summary>
    /// Valid body, reaches the application layer.
    /// </summary>
    [Fact]
    public async Task ValidBody_ReachesTheApplicationLayer()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var entityTag = await client.GetETagAsync("/Trainer/me");

        var response = await client.PutWithIfMatchAsync("/Trainer/me", new EditTrainerHttpRequest
        {
            Firstname = "Edited",
            Lastname = "Profile",
            ContactEmail = "edited.profile@example.com"
        }, entityTag);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
