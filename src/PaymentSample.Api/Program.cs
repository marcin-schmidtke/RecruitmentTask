using PaymentSample.Api.OpenApi;
using PaymentSample.Api.Payments.Registration;
using PaymentSample.Api.Problems;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddApiProblemDetails();
builder.Services.AddSwaggerDocumentation();
builder.Services.AddPaymentSettlement();
builder.Services.AddPaymentInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseApiProblemDetails();
app.UseSwaggerDocumentation();
app.MapControllers();

app.Run();
