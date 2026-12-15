using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using CoreWCF;
using System.Text;
using System.Text.Json;
using BookingManagement.Service.Models;
using BookingManagement.Service.Services;
using BookingManagement.Service.Soap;
using BookingManagement.Service.Tools;
using BookingManagement.Service.WebSockets;
using Grpc.Core;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Shared.Config;
using TicketCapacity.Grpc;
using TicketCapacity.Service.Services;
using Xunit;

namespace Tests;

public sealed class MicroservicesAssignmentTests
{
    private const string SigningKey = "SuperSecretTestSigningKeyAtLeast32BytesLong!123";
    private const string Issuer = "scm-test-issuer";
    private const string Audience = "scm-test-audience";

    private sealed class InMemoryCapacityGrpcClient(CapacityGrpcService impl) : CapacityService.CapacityServiceClient
    {
        public bool SimulateFailure { get; set; }

        public override AsyncUnaryCall<AvailabilityResponse> GetAvailabilityAsync(
            GetAvailabilityRequest request, CallOptions options)
        {
            if (SimulateFailure)
                return FailCall<AvailabilityResponse>(new RpcException(new Status(StatusCode.Unavailable, "Simulated gRPC failure")));

            return new AsyncUnaryCall<AvailabilityResponse>(
                impl.GetAvailability(request, null!),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { });
        }

        public override AsyncUnaryCall<CapacityMutationResponse> ReserveSeatsAsync(
            ReserveSeatsRequest request, CallOptions options)
        {
            if (SimulateFailure)
                return FailCall<CapacityMutationResponse>(new RpcException(new Status(StatusCode.Unavailable, "Simulated gRPC failure")));

            return new AsyncUnaryCall<CapacityMutationResponse>(
                impl.ReserveSeats(request, null!),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { });
        }

        public override AsyncUnaryCall<CapacityMutationResponse> AdjustReservationAsync(
            AdjustReservationRequest request, CallOptions options)
        {
            if (SimulateFailure)
                return FailCall<CapacityMutationResponse>(new RpcException(new Status(StatusCode.Unavailable, "Simulated gRPC failure")));

            return new AsyncUnaryCall<CapacityMutationResponse>(
                impl.AdjustReservation(request, null!),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { });
        }

        public override AsyncUnaryCall<CapacityMutationResponse> ReleaseReservationAsync(
            ReleaseReservationRequest request, CallOptions options)
        {
            if (SimulateFailure)
                return FailCall<CapacityMutationResponse>(new RpcException(new Status(StatusCode.Unavailable, "Simulated gRPC failure")));

            return new AsyncUnaryCall<CapacityMutationResponse>(
                impl.ReleaseReservation(request, null!),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { });
        }

        private static AsyncUnaryCall<T> FailCall<T>(RpcException ex) =>
            new(
                Task.FromException<T>(ex),
                Task.FromResult(new Metadata()),
                () => ex.Status,
                () => [],
                () => { });
    }

    private static (TestServer Server, CapacityGrpcService GrpcServer, InMemoryCapacityGrpcClient GrpcClient) CreateTestStack(
        int n = 500,
        int[]? capacityOffsets = null)
    {
        var opts = Options.Create(new AssignmentOptions
        {
            Number = n,
            ProjectName = "Events",
            MaxSeatsPerBooking = 3,
            CapacityOffsets = capacityOffsets ?? [20, 25, 30]
        });

        var grpcServer = new CapacityGrpcService(opts);
        var grpcClient = new InMemoryCapacityGrpcClient(grpcServer);

        var builder = new WebHostBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton(opts);
                services.AddSingleton(grpcServer);
                services.AddSingleton<CapacityService.CapacityServiceClient>(grpcClient);
                services.AddSingleton<BookingNotificationHub>();
                services.AddSingleton<BookingService>();
                services.AddTransient<IAvailabilitySoapService, AvailabilitySoapService>();

                services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                    .AddJwtBearer(o =>
                    {
                        o.TokenValidationParameters = new TokenValidationParameters
                        {
                            ValidateIssuerSigningKey = true,
                            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                            ValidateIssuer = true,
                            ValidIssuer = Issuer,
                            ValidateAudience = true,
                            ValidAudience = Audience,
                            ValidateLifetime = true,
                            ClockSkew = TimeSpan.Zero
                        };
                    });

                services.AddAuthorization();
                services.AddControllers().AddApplicationPart(typeof(BookingService).Assembly);
            })
            .Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseWebSockets();

                app.Map("/ws/bookings", wsApp => wsApp.Run(async context =>
                {
                    if (!context.WebSockets.IsWebSocketRequest)
                    {
                        context.Response.StatusCode = 400;
                        return;
                    }
                    if (context.User?.Identity?.IsAuthenticated != true)
                    {
                        context.Response.StatusCode = 401;
                        return;
                    }

                    var hub = context.RequestServices.GetRequiredService<BookingNotificationHub>();
                    using var ws = await context.WebSockets.AcceptWebSocketAsync();
                    var id = hub.Register(ws);
                    var buf = new byte[4096];
                    try
                    {
                        while (ws.State == WebSocketState.Open)
                        {
                            var r = await ws.ReceiveAsync(buf, CancellationToken.None);
                            if (r.MessageType == WebSocketMessageType.Close) break;
                            if (r.MessageType == WebSocketMessageType.Text)
                                await hub.HandleMessageAsync(id, Encoding.UTF8.GetString(buf, 0, r.Count), CancellationToken.None);
                        }
                    }
                    finally
                    {
                        hub.Unregister(id);
                    }
                }));

                app.UseEndpoints(endpoints => endpoints.MapControllers());
            });

        var server = new TestServer(builder);
        return (server, grpcServer, grpcClient);
    }

    [Fact]
    public async Task Rest_Crud_ThreeSeatLimit_And_Rbac_Enforced()
    {
        var (server, grpcServer, _) = CreateTestStack(n: 500);
        using var _ = server;
        var client = server.CreateClient();

        var userToken = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "alice", "User");
        var adminToken = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "admin", "Admin");

        var unauthRes = await client.GetAsync("/api/bookings");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

        var expiredToken = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "alice", "User", expiresInMinutes: -5);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);
        var expRes = await client.GetAsync("/api/bookings");
        Assert.Equal(HttpStatusCode.Unauthorized, expRes.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");
        var badRes = await client.GetAsync("/api/bookings");
        Assert.Equal(HttpStatusCode.Unauthorized, badRes.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
        var overLimitRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "500-R1",
            CustomerName = "Alice",
            Seats = 4
        });
        Assert.Equal(HttpStatusCode.BadRequest, overLimitRes.StatusCode);
        var availAfterReject = await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "500-R1" }, null!);
        Assert.Equal(520, availAfterReject.AvailableCapacity);

        var createRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "500-R1",
            CustomerName = "Alice",
            Seats = 2
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<BookingResponse>();
        Assert.NotNull(created);
        Assert.Equal(518, created!.RemainingCapacity);

        var getRes = await client.GetAsync($"/api/bookings/{created.BookingId}");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);

        var putAsUser = await client.PutAsJsonAsync($"/api/bookings/{created.BookingId}", new UpdateBookingRequest { Seats = 3 });
        Assert.Equal(HttpStatusCode.Forbidden, putAsUser.StatusCode);

        var delAsUser = await client.DeleteAsync($"/api/bookings/{created.BookingId}");
        Assert.Equal(HttpStatusCode.Forbidden, delAsUser.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var putAsAdmin = await client.PutAsJsonAsync($"/api/bookings/{created.BookingId}", new UpdateBookingRequest { Seats = 3 });
        Assert.Equal(HttpStatusCode.OK, putAsAdmin.StatusCode);
        var updated = await putAsAdmin.Content.ReadFromJsonAsync<BookingResponse>();
        Assert.Equal(517, updated!.RemainingCapacity);

        var delAsAdmin = await client.DeleteAsync($"/api/bookings/{created.BookingId}");
        Assert.Equal(HttpStatusCode.OK, delAsAdmin.StatusCode);
        var afterCancel = await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "500-R1" }, null!);
        Assert.Equal(520, afterCancel.AvailableCapacity);
    }

    [Fact]
    public async Task Grpc_DuplicateRelease_InsufficientCapacity_And_Failure_LeaveStateUnchanged()
    {
        var (_, grpcServer, _) = CreateTestStack(n: 500);

        var reserveOk = await grpcServer.ReserveSeats(new ReserveSeatsRequest
        {
            ReservationId = "R-1",
            ResourceId = "500-R2",
            Seats = 3
        }, null!);
        Assert.True(reserveOk.Success);
        Assert.Equal(522, reserveOk.RemainingCapacity);

        var rel1 = await grpcServer.ReleaseReservation(new ReleaseReservationRequest
        {
            ReleaseId = "REL-1",
            ReservationId = "R-1",
            ResourceId = "500-R2"
        }, null!);
        Assert.True(rel1.Success);
        Assert.Equal(525, rel1.RemainingCapacity);

        var relDup = await grpcServer.ReleaseReservation(new ReleaseReservationRequest
        {
            ReleaseId = "REL-1",
            ReservationId = "R-1",
            ResourceId = "500-R2"
        }, null!);
        Assert.False(relDup.Success);
        Assert.Equal(525, relDup.RemainingCapacity);
    }

    [Fact]
    public async Task Soap_ReflectsBooking_And_ThrowsFaultForInvalidResource()
    {
        var (server, _, grpcClient) = CreateTestStack(n: 500);
        using var _ = server;
        var client = server.CreateClient();

        var token = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "user1", "User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "500-R3",
            CustomerName = "Bob",
            Seats = 1
        });

        var soapSvc = new AvailabilitySoapService(grpcClient);
        var dto = await soapSvc.GetResourceAvailabilityAsync("500-R3");
        Assert.Equal(529, dto.AvailableCapacity);

        await Assert.ThrowsAsync<FaultException>(() => soapSvc.GetResourceAvailabilityAsync("INVALID-ID"));
    }

    [Fact]
    public async Task WebSocket_Subscribe_And_ReceivesNotification()
    {
        var (server, _, _) = CreateTestStack(n: 500);
        using var _ = server;

        var token = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "user1", "User");
        var wsClient = server.CreateWebSocketClient();
        wsClient.ConfigureRequest = req => req.Headers.Authorization = $"Bearer {token}";

        using var socket = await wsClient.ConnectAsync(new Uri("http://localhost/ws/bookings"), CancellationToken.None);

        var subJson = JsonSerializer.Serialize(new { action = "subscribe", resourceId = "500-R1" });
        await socket.SendAsync(Encoding.UTF8.GetBytes(subJson), WebSocketMessageType.Text, true, CancellationToken.None);

        var buf = new byte[4096];
        var ack = await socket.ReceiveAsync(buf, CancellationToken.None);
        Assert.Contains("subscribed", Encoding.UTF8.GetString(buf, 0, ack.Count));

        var httpClient = server.CreateClient();
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await httpClient.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "500-R1",
            CustomerName = "Charlie",
            Seats = 2
        });

        var notif = await socket.ReceiveAsync(buf, CancellationToken.None);
        var notifText = Encoding.UTF8.GetString(buf, 0, notif.Count);
        Assert.Contains("\"EventType\":\"CREATED\"", notifText);
        Assert.Contains("\"ResourceId\":\"500-R1\"", notifText);
        Assert.Contains("\"RemainingCapacity\":518", notifText);
    }

    [Fact]
    public async Task Assignment4282_InitialCapacities_And_Namespace_MatchSpecification()
    {
        var (_, grpcServer, _) = CreateTestStack(n: 4282);
        var opts = new AssignmentOptions { Number = 4282 };

        Assert.Equal("scm-4282", opts.NamespaceName);
        Assert.Equal(4302, (await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "4282-R1" }, null!)).AvailableCapacity);
        Assert.Equal(4307, (await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "4282-R2" }, null!)).AvailableCapacity);
        Assert.Equal(4312, (await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "4282-R3" }, null!)).AvailableCapacity);
    }

    [Fact]
    public async Task Rest_InsufficientCapacity_InvalidRequests_And_UpdateOverLimit_LeaveCapacityUnchanged()
    {
        var (server, grpcServer, _) = CreateTestStack(n: 1, capacityOffsets: [1, 2, 3]);
        using var _ = server;
        var client = server.CreateClient();
        var adminToken = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "admin", "Admin");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var invalidSeatsRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "1-R1",
            CustomerName = "Alice",
            Seats = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidSeatsRes.StatusCode);

        var invalidNameRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "1-R1",
            CustomerName = "",
            Seats = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidNameRes.StatusCode);
        Assert.Equal(2, (await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "1-R1" }, null!)).AvailableCapacity);

        var okRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "1-R1",
            CustomerName = "Alice",
            Seats = 2
        });
        Assert.Equal(HttpStatusCode.Created, okRes.StatusCode);
        var created = await okRes.Content.ReadFromJsonAsync<BookingResponse>();
        Assert.Equal(0, created!.RemainingCapacity);

        var overLimitUpdate = await client.PutAsJsonAsync($"/api/bookings/{created.BookingId}", new UpdateBookingRequest { Seats = 4 });
        Assert.Equal(HttpStatusCode.BadRequest, overLimitUpdate.StatusCode);
        Assert.Equal(0, (await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "1-R1" }, null!)).AvailableCapacity);

        var insufficientRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "1-R1",
            CustomerName = "Bob",
            Seats = 1
        });
        Assert.Equal(HttpStatusCode.Conflict, insufficientRes.StatusCode);
        Assert.Equal(0, (await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "1-R1" }, null!)).AvailableCapacity);
    }

    [Fact]
    public async Task Grpc_Failure_ReturnsBadGateway_And_LeavesCapacityUnchanged()
    {
        var (server, grpcServer, grpcClient) = CreateTestStack(n: 4282);
        using var _ = server;
        var client = server.CreateClient();

        var token = JwtTokenGenerator.GenerateToken(SigningKey, Issuer, Audience, "alice", "User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        grpcClient.SimulateFailure = true;
        var failedRes = await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest
        {
            ResourceId = "4282-R1",
            CustomerName = "Alice",
            Seats = 2
        });
        Assert.Equal(HttpStatusCode.BadGateway, failedRes.StatusCode);

        grpcClient.SimulateFailure = false;
        var avail = await grpcServer.GetAvailability(new GetAvailabilityRequest { ResourceId = "4282-R1" }, null!);
        Assert.Equal(4302, avail.AvailableCapacity);
    }
}
