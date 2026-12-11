namespace PaymentSample.Api.OpenApi;

public static class SwaggerDocumentationExtensions
{
    private const string DocumentPath = "/swagger/v1/swagger.json";

    /// <summary>
    /// The OpenAPI document. Descriptions come from XML comments of the controllers.
    /// </summary>
    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options => options.AddOperationTransformer<RawBodySchemaTransformer>());

    /// <summary>
    /// Serves the OpenAPI document and Swagger UI under <c>/swagger</c> outside Production only; in Production both
    /// addresses give <c>404</c>, while the controllers work in every environment.
    /// </summary>
    public static WebApplication UseSwaggerDocumentation(this WebApplication app)
    {
        if (!app.Environment.IsProduction())
        {
            app.MapOpenApi("/swagger/{documentName}/swagger.json");
            app.UseSwaggerUI(options => options.SwaggerEndpoint(DocumentPath, "PaymentSample API v1"));
        }

        return app;
    }
}
