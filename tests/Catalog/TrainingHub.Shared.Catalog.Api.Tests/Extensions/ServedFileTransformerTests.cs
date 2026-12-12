using TrainingHub.Shared.Catalog.Api.Extensions;
using AwesomeAssertions;
using Microsoft.OpenApi;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.Tests.Extensions;

/// <summary>
/// Behavior covered for the transformer that describes a served file inline.
/// </summary>
/// <remarks>
/// The response-side twin of the upload transformer's facts. What it protects is a document that
/// tells a generated client the truth about a portrait: a binary body, described inline, under no
/// name an ASP.NET Core class gave it (ADR 0104).
/// </remarks>
public sealed class ServedFileTransformerTests
{
    /// <summary>
    /// Transform, file result reference, is replaced by the binary schema it pointed at.
    /// </summary>
    [Fact]
    public async Task Transform_FileResultReference_IsReplacedByTheBinarySchema()
    {
        // Arrange
        var document = DocumentServingAPortrait();

        // Act
        await new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        var schema = document.Paths["/Trainer/{id}/photo"]
            .Operations![HttpMethod.Get]
            .Responses!["200"]
            .Content!["image/png"]
            .Schema;

        schema.Should().BeOfType<OpenApiSchema>();
        schema!.Type.Should().Be(JsonSchemaType.String);
        schema.Format.Should().Be("binary");
    }

    /// <summary>
    /// Transform, file result reference, takes the framework's type name out of the document.
    /// </summary>
    [Fact]
    public async Task Transform_FileResultReference_TakesTheTypeNameOutOfTheDocument()
    {
        // Arrange
        var document = DocumentServingAPortrait();

        // Act
        await new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        document.Components!.Schemas.Should().NotContainKey("FileContentResult");
    }

    /// <summary>
    /// Transform, document serving no file, changes nothing.
    /// </summary>
    [Fact]
    public async Task Transform_DocumentServingNoFile_ChangesNothing()
    {
        // Arrange
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["TrainerHttpResponse"] = new OpenApiSchema { Type = JsonSchemaType.Object }
                }
            }
        };

        // Act
        await new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        document.Components.Schemas.Should().HaveCount(1);
        document.Components.Schemas.Should().ContainKey("TrainerHttpResponse");
    }

    /// <summary>
    /// Transform, responses that are not the file, are left as they were.
    /// </summary>
    /// <remarks>
    /// The shapes a real document puts beside a portrait: a 304 with no body, a 404 whose body
    /// references another component, an inline schema, an operation that declares no responses and
    /// a path that declares no operations. Only the reference to the file schema is rewritten.
    /// </remarks>
    [Fact]
    public async Task Transform_ResponsesThatAreNotTheFile_AreLeftAsTheyWere()
    {
        // Arrange
        var document = DocumentServingAPortrait();
        var problem = new OpenApiSchemaReference("ProblemDetails", document);
        var inline = new OpenApiSchema { Type = JsonSchemaType.Object };
        var operation = document.Paths["/Trainer/{id}/photo"].Operations![HttpMethod.Get];

        document.Components!.Schemas!["ProblemDetails"] = new OpenApiSchema { Type = JsonSchemaType.Object };
        operation.Responses!["304"] = new OpenApiResponse();
        operation.Responses["404"] = new OpenApiResponse
        {
            Content = new Dictionary<string, IOpenApiMediaType>
            {
                ["application/problem+json"] = new OpenApiMediaType { Schema = problem }
            }
        };
        operation.Responses["400"] = new OpenApiResponse
        {
            Content = new Dictionary<string, IOpenApiMediaType>
            {
                ["application/json"] = new OpenApiMediaType { Schema = inline }
            }
        };
        document.Paths["/Trainer/{id}/photo"].Operations![HttpMethod.Head] = new OpenApiOperation { Responses = null };
        document.Paths["/Catalog"] = new OpenApiPathItem();

        // Act
        await new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        operation.Responses["200"].Content!["image/png"].Schema!.Format.Should().Be("binary");
        operation.Responses["304"].Content.Should().BeNull();
        operation.Responses["404"].Content!["application/problem+json"].Schema.Should().BeSameAs(problem);
        operation.Responses["400"].Content!["application/json"].Schema.Should().BeSameAs(inline);
        document.Components.Schemas.Should().ContainKey("ProblemDetails");
    }

    /// <summary>
    /// Transform, file component with no paths, drops the component.
    /// </summary>
    /// <remarks>
    /// A component nothing references is still a framework type named in the document.
    /// </remarks>
    [Fact]
    public async Task Transform_FileComponentWithNoPaths_DropsTheComponent()
    {
        // Arrange
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["FileContentResult"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" }
                }
            },
            Paths = null!
        };

        // Act
        await new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        document.Components.Schemas.Should().BeEmpty();
    }

    /// <summary>
    /// Transform, document with no components, changes nothing.
    /// </summary>
    [Fact]
    public async Task Transform_DocumentWithNoComponents_ChangesNothing()
    {
        // Arrange
        var document = new OpenApiDocument();

        // Act
        var act = () => new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        await act.Should().NotThrowAsync();
        document.Components.Should().BeNull();
    }

    /// <summary>
    /// Transform, components with no schemas, changes nothing.
    /// </summary>
    /// <remarks>
    /// A document whose components hold only a security scheme — the bearer transformer's, say —
    /// and no schema at all.
    /// </remarks>
    [Fact]
    public async Task Transform_ComponentsWithNoSchemas_ChangesNothing()
    {
        // Arrange
        var document = new OpenApiDocument { Components = new OpenApiComponents() };

        // Act
        await new ServedFileTransformer().TransformAsync(document, null!, CancellationToken.None);

        // Assert
        document.Components.Schemas.Should().BeNull();
    }

    private static OpenApiDocument DocumentServingAPortrait()
    {
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["FileContentResult"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" }
                }
            }
        };

        document.AddComponent("FileContentResult", document.Components.Schemas["FileContentResult"]);

        document.Paths = new OpenApiPaths
        {
            ["/Trainer/{id}/photo"] = new OpenApiPathItem
            {
                Operations = new Dictionary<HttpMethod, OpenApiOperation>
                {
                    [HttpMethod.Get] = new OpenApiOperation
                    {
                        Responses = new OpenApiResponses
                        {
                            ["200"] = new OpenApiResponse
                            {
                                Content = new Dictionary<string, IOpenApiMediaType>
                                {
                                    ["image/png"] = new OpenApiMediaType
                                    {
                                        Schema = new OpenApiSchemaReference("FileContentResult", document)
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };

        return document;
    }
}
