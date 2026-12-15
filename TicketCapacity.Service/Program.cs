using Microsoft.Extensions.Options;
using Shared.Config;
using TicketCapacity.Service.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("../assignment-config.json", optional: true, reloadOnChange: false);
builder.Configuration.AddJsonFile("assignment-config.json", optional: true, reloadOnChange: false);

if (int.TryParse(Environment.GetEnvironmentVariable("ASSIGNMENT_NUMBER"), out var envN) && envN > 0)
{
    builder.Configuration["Assignment:Number"] = envN.ToString();
}

builder.Services.AddOptions<AssignmentOptions>()
    .Bind(builder.Configuration.GetSection(AssignmentOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton<CapacityGrpcService>();
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<CapacityGrpcService>();

app.MapPost("/internal/reset", (CapacityGrpcService grpcService, IOptions<AssignmentOptions> opts) =>
{
    grpcService.ResetToInitial(opts.Value);
    return Results.Ok(new
    {
        status = "reset",
        namespaceName = opts.Value.NamespaceName,
        resources = opts.Value.GetInitialResources()
    });
});

app.MapGet("/healthz", () => Results.Ok(new { service = "TicketCapacity.Service", status = "healthy" }));

app.Run();
