using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace PaymentSample.Api.OpenApi;

/// <summary>
/// Adds the request body described by <see cref="RawRequestBodyAttribute"/> to the operation of its action.
/// </summary>
public sealed class RawBodySchemaTransformer : IOpenApiOperationTransformer
{
    public async Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var rawBody = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<RawRequestBodyAttribute>()
            .LastOrDefault();
        if (operation.RequestBody is not null || rawBody is null)
        {
            return;
        }

        var schema = await context.GetOrCreateSchemaAsync(rawBody.RequestType, cancellationToken: cancellationToken);
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                [rawBody.ContentType] = new() { Schema = schema },
            },
        };
    }
}
