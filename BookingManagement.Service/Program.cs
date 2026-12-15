using System.Net.WebSockets;
using System.Text;
using BookingManagement.Service.Services;
using BookingManagement.Service.Soap;
using BookingManagement.Service.Tools;
using BookingManagement.Service.WebSockets;
using CoreWCF;
using CoreWCF.Channels;
using CoreWCF.Configuration;
using CoreWCF.Description;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Shared.Config;
using TicketCapacity.Grpc;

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

var jwtKey = builder.Configuration["Jwt:SigningKey"]
    ?? throw new InvalidOperationException("Jwt:SigningKey must be supplied via runtime config or environment variable.");
var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer must be supplied via runtime config or environment variable.");
var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience must be supplied via runtime config or environment variable.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(15)
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/ws/bookings"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var grpcUrl = builder.Configuration["Grpc:CapacityServiceUrl"] ?? "http://localhost:8081";
builder.Services.AddGrpcClient<CapacityService.CapacityServiceClient>(o =>
{
    o.Address = new Uri(grpcUrl);
});

builder.Services.AddSingleton<BookingNotificationHub>();
builder.Services.AddSingleton<BookingService>();
builder.Services.AddTransient<AvailabilitySoapService>();
builder.Services.AddTransient<IAvailabilitySoapService>(sp => sp.GetRequiredService<AvailabilitySoapService>());

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Booking Management API (SCM-4282)", Version = "v1" });
    c.SchemaFilter<BookingSchemaExamplesFilter>();
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddServiceModelServices();
builder.Services.AddServiceModelMetadata();
builder.Services.AddSingleton<IServiceBehavior, UseRequestHeadersForMetadataAddressBehavior>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
app.UseAuthorization();

app.UseWebSockets();

app.Map("/ws/bookings", async (HttpContext context, BookingNotificationHub hub) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    if (context.User?.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var clientId = hub.Register(socket);
    var buffer = new byte[4096];

    try
    {
        while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
        {
            var received = await socket.ReceiveAsync(buffer, context.RequestAborted);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", context.RequestAborted);
                break;
            }

            if (received.MessageType == WebSocketMessageType.Text)
            {
                var json = Encoding.UTF8.GetString(buffer, 0, received.Count);
                await hub.HandleMessageAsync(clientId, json, context.RequestAborted);
            }
        }
    }
    finally
    {
        hub.Unregister(clientId);
    }
});

app.MapControllers();

app.UseServiceModel(serviceBuilder =>
{
    serviceBuilder.AddService<AvailabilitySoapService>();
    serviceBuilder.AddServiceEndpoint<AvailabilitySoapService, IAvailabilitySoapService>(
        new BasicHttpBinding(BasicHttpSecurityMode.None),
        "/soap/availability.svc");

    var metadataBehavior = app.Services.GetRequiredService<ServiceMetadataBehavior>();
    metadataBehavior.HttpGetEnabled = true;
});

app.Run();
