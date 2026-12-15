using Grpc.Core;
using Microsoft.Extensions.Options;
using Shared.Config;
using TicketCapacity.Grpc;

namespace TicketCapacity.Service.Services;

public sealed class CapacityRecord
{
    public required string ResourceId { get; init; }
    public int TotalCapacity { get; set; }
    public int AvailableCapacity { get; set; }
}

public sealed class CapacityGrpcService(IOptions<AssignmentOptions> options) : CapacityService.CapacityServiceBase
{
    private readonly object _lock = new();
    private readonly int _maxSeats = options.Value.MaxSeatsPerBooking;
    private readonly Dictionary<string, CapacityRecord> _resources = InitializeResources(options.Value);
    private readonly Dictionary<string, int> _activeReservations = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _releasedKeys = new(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, CapacityRecord> InitializeResources(AssignmentOptions opts)
    {
        var map = new Dictionary<string, CapacityRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var seed in opts.GetInitialResources())
        {
            map[seed.ResourceId] = new CapacityRecord
            {
                ResourceId = seed.ResourceId,
                TotalCapacity = seed.InitialCapacity,
                AvailableCapacity = seed.InitialCapacity
            };
        }
        return map;
    }

    public void ResetToInitial(AssignmentOptions opts)
    {
        lock (_lock)
        {
            _resources.Clear();
            foreach (var r in InitializeResources(opts))
                _resources[r.Key] = r.Value;
            _activeReservations.Clear();
            _releasedKeys.Clear();
        }
    }

    public override Task<AvailabilityResponse> GetAvailability(GetAvailabilityRequest request, ServerCallContext context)
    {
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(request.ResourceId) || !_resources.TryGetValue(request.ResourceId, out var rec))
                throw new RpcException(new Status(StatusCode.NotFound, $"Unknown resource '{request.ResourceId}'."));

            return Task.FromResult(new AvailabilityResponse
            {
                ResourceId = rec.ResourceId,
                TotalCapacity = rec.TotalCapacity,
                AvailableCapacity = rec.AvailableCapacity
            });
        }
    }

    public override Task<CapacityMutationResponse> ReserveSeats(ReserveSeatsRequest request, ServerCallContext context)
    {
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(request.ReservationId) || request.Seats <= 0 || request.Seats > _maxSeats)
                return Task.FromResult(Fail(request.ResourceId, 0, "Invalid reservation ID or seat count (must be 1..3)."));

            if (!_resources.TryGetValue(request.ResourceId, out var rec))
                return Task.FromResult(Fail(request.ResourceId, 0, $"Resource '{request.ResourceId}' not found."));

            if (_activeReservations.ContainsKey(request.ReservationId))
                return Task.FromResult(Fail(request.ResourceId, rec.AvailableCapacity, "Duplicate reservation ID."));

            if (rec.AvailableCapacity < request.Seats)
                return Task.FromResult(Fail(request.ResourceId, rec.AvailableCapacity, "Insufficient available capacity."));

            rec.AvailableCapacity -= request.Seats;
            _activeReservations[request.ReservationId] = request.Seats;

            return Task.FromResult(new CapacityMutationResponse
            {
                Success = true,
                Message = "Reserved",
                ResourceId = rec.ResourceId,
                RemainingCapacity = rec.AvailableCapacity
            });
        }
    }

    public override Task<CapacityMutationResponse> AdjustReservation(AdjustReservationRequest request, ServerCallContext context)
    {
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(request.ReservationId) || request.NewSeats <= 0 || request.NewSeats > _maxSeats)
                return Task.FromResult(Fail(request.ResourceId, 0, "Invalid reservation ID or target seat count (must be 1..3)."));

            if (!_resources.TryGetValue(request.ResourceId, out var rec))
                return Task.FromResult(Fail(request.ResourceId, 0, $"Resource '{request.ResourceId}' not found."));

            if (!_activeReservations.TryGetValue(request.ReservationId, out var currentSeats))
                return Task.FromResult(Fail(request.ResourceId, rec.AvailableCapacity, "Active reservation not found."));

            int delta = request.NewSeats - currentSeats;
            if (delta > 0 && rec.AvailableCapacity < delta)
                return Task.FromResult(Fail(request.ResourceId, rec.AvailableCapacity, "Insufficient capacity for adjustment."));

            rec.AvailableCapacity -= delta;
            _activeReservations[request.ReservationId] = request.NewSeats;

            return Task.FromResult(new CapacityMutationResponse
            {
                Success = true,
                Message = "Adjusted",
                ResourceId = rec.ResourceId,
                RemainingCapacity = rec.AvailableCapacity
            });
        }
    }

    public override Task<CapacityMutationResponse> ReleaseReservation(ReleaseReservationRequest request, ServerCallContext context)
    {
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(request.ReservationId))
                return Task.FromResult(Fail(request.ResourceId, 0, "Reservation ID is required."));

            if (!_resources.TryGetValue(request.ResourceId, out var rec))
                return Task.FromResult(Fail(request.ResourceId, 0, $"Resource '{request.ResourceId}' not found."));

            string dedupKey = string.IsNullOrWhiteSpace(request.ReleaseId)
                ? $"rel:{request.ReservationId}"
                : request.ReleaseId;

            if (_releasedKeys.Contains(dedupKey) || !_activeReservations.TryGetValue(request.ReservationId, out var reservedSeats))
                return Task.FromResult(Fail(request.ResourceId, rec.AvailableCapacity, "Duplicate or non-existent release rejected."));

            int nextAvailable = rec.AvailableCapacity + reservedSeats;
            if (nextAvailable > rec.TotalCapacity)
                return Task.FromResult(Fail(request.ResourceId, rec.AvailableCapacity, "Capacity overflow prevented."));

            rec.AvailableCapacity = nextAvailable;
            _activeReservations.Remove(request.ReservationId);
            _releasedKeys.Add(dedupKey);

            return Task.FromResult(new CapacityMutationResponse
            {
                Success = true,
                Message = "Released",
                ResourceId = rec.ResourceId,
                RemainingCapacity = rec.AvailableCapacity
            });
        }
    }

    private static CapacityMutationResponse Fail(string resourceId, int remaining, string msg) =>
        new() { Success = false, Message = msg, ResourceId = resourceId ?? string.Empty, RemainingCapacity = remaining };
}
