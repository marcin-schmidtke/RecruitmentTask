namespace PaymentSample.Api.OpenApi;

/// <summary>
/// Describes in the OpenAPI document the body of an action that reads the raw request body, e.g. to check a signature
/// of its exact bytes, and so has no body parameter. Documentation only: unlike <c>[Consumes]</c>, it adds no filter,
/// so a request with another content type still reaches the action.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RawRequestBodyAttribute(Type requestType, string contentType) : Attribute
{
    public Type RequestType { get; } = requestType;

    public string ContentType { get; } = contentType;
}
