namespace PaymentSample.Api.Problems;

public static class ApiProblemDetailsExtensions
{
    /// <summary>
    /// Problem details (RFC 9457) for every error response.
    /// </summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails();

    /// <summary>
    /// An unhandled exception becomes a <c>500</c> problem without exception details; an error status without a body
    /// gets a problem body.
    /// </summary>
    public static WebApplication UseApiProblemDetails(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        return app;
    }
}
